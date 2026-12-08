using System.Diagnostics;
using System.Text.Json;
using System.Windows.Forms;
using Jinnangdai.Core.Services;
using Jinnangdai.Common.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class MultiTabSmoke
{
    // Isolated synthetic load, never uses account directories or authenticates.
    internal static async Task Run(WebView2 first, string[] args)
    {
        int Number(string prefix, int fallback) => int.TryParse(args.FirstOrDefault(a => a.StartsWith(prefix))?[prefix.Length..], out int value) ? value : fallback;
        int count = Math.Clamp(Number("--tabs=", 4), 2, 8);
        int duration = Math.Clamp(Number("--duration-seconds=", 30), 10, 8 * 60 * 60);
        bool staggered = !args.Contains("--concurrent");
        var scheduler = new TabWorkScheduler();
        scheduler.SetEnabled(staggered);
        string work = Path.Combine(Path.GetTempPath(), "jnd-multitab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var views = new List<WebView2>();
        var environments = new List<CoreWebView2Environment>();
        var sharedEnvironment = args.Contains("--legacy-environments") ? null : CoreWebView2Environment.CreateAsync(null, Path.Combine(work, "profiles"),
            new CoreWebView2EnvironmentOptions(BrowserProfilePolicy.OnlineBrowserArguments + (args.Contains("--gpu-off") ? " --disable-gpu" : "")));
        var sampler = new PerformanceSampler();
        string site = Path.Combine(work, "site"); Directory.CreateDirectory(site);
        await File.WriteAllTextAsync(Path.Combine(site, "index.html"), Html);
        var pulses = new Dictionary<int, int>();
        int switches = 0, reopenings = 0;
        var failures = new List<string>();
        var samples = new List<object>();
        var watch = Stopwatch.StartNew();
        async Task Start(int slot)
        {
            using var lease = await scheduler.EnterAsync(() => slot == 0, default);
            var view = slot == 0 ? first : new WebView2 { Dock = DockStyle.Fill, Visible = false };
            if (slot != 0) first.Parent!.Controls.Add(view);
            views.Add(view);
            var env = sharedEnvironment != null ? await sharedEnvironment : await CoreWebView2Environment.CreateAsync(null, Path.Combine(work, "profile-" + slot),
                new CoreWebView2EnvironmentOptions(BrowserProfilePolicy.OnlineBrowserArguments + (args.Contains("--gpu-off") ? " --disable-gpu" : "")));
            if (!environments.Contains(env)) environments.Add(env);
            var controller = env.CreateCoreWebView2ControllerOptions(); controller.ProfileName = BrowserProfilePolicy.ProfileName(slot + 1);
            await view.EnsureCoreWebView2Async(env, controller);
            var core = view.CoreWebView2;
            core.ProcessFailed += (_, e) => failures.Add(e.ProcessFailedKind + ":" + e.ExitCode);
            var ready = new TaskCompletionSource<bool>();
            core.DOMContentLoaded += (_, _) => ready.TrySetResult(true);
            core.SetVirtualHostNameToFolderMapping("jnd.fixture", site, CoreWebView2HostResourceAccessKind.DenyCors);
            core.Navigate("https://jnd.fixture/index.html");
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(20));
            string saved = await core.ExecuteScriptAsync("localStorage.getItem('slot')");
            if (saved != "null" && saved != JsonSerializer.Serialize(slot.ToString())) throw new Exception("Profile localStorage leaked: " + slot);
            await core.ExecuteScriptAsync($"localStorage.setItem('slot','{slot}');document.cookie='slot={slot};path=/;secure';");
            pulses[slot] = 0;
        }
        try
        {
            await Task.WhenAll(Enumerable.Range(0, count).Select(Start));
            long startupMs = watch.ElapsedMilliseconds;
            Console.WriteLine("MULTITAB_READY " + JsonSerializer.Serialize(new { count, staggered, shared = sharedEnvironment != null, gpu = !args.Contains("--gpu-off"), startupMs, runtime = environments[0].BrowserVersionString }));
            var running = Stopwatch.StartNew();
            int ticks = 0;
            while (running.Elapsed.TotalSeconds < duration)
            {
                await Task.Delay(1000);
                ticks++;
                if (ticks == 5 && !args.Contains("--memory-off"))
                    foreach (var view in views.Skip(1)) view.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
                // Poll every account, including hidden tabs. The heartbeat must advance
                // throughout the run, rather than merely having fired during startup.
                if (ticks % 5 == 0)
                    for (int slot = 0; slot < views.Count; slot++)
                    {
                        var view = views[slot];
                        int pulse = int.Parse(await view.CoreWebView2.ExecuteScriptAsync("window.pulses"));
                        if (pulse <= pulses[slot]) throw new Exception($"Background heartbeat stopped: slot={slot}; seconds={running.Elapsed.TotalSeconds:0}; pulses={pulse}");
                        pulses[slot] = pulse;
                        string storage = await view.CoreWebView2.ExecuteScriptAsync("localStorage.getItem('slot')");
                        if (storage != JsonSerializer.Serialize(slot.ToString())) throw new Exception("Profile localStorage isolation failed: " + slot);
                        var cookies = await view.CoreWebView2.CookieManager.GetCookiesAsync("https://jnd.fixture/");
                        if (cookies.Single(c => c.Name == "slot").Value != slot.ToString()) throw new Exception("Profile cookie isolation failed: " + slot);
                    }
                if (ticks % 10 == 0)
                {
                    int active = switches++ % views.Count;
                    for (int slot = 0; slot < views.Count; slot++)
                    {
                        views[slot].Visible = slot == active;
                        views[slot].CoreWebView2.MemoryUsageTargetLevel = slot == active || args.Contains("--memory-off") ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
                    }
                }
                if (args.Contains("--reopen") && ticks % 30 == 0)
                {
                    int slot = views.Count - 1;
                    var closing = views[slot]; first.Parent!.Controls.Remove(closing); closing.Dispose(); views.RemoveAt(slot);
                    await Start(slot); reopenings++;
                    if (!args.Contains("--memory-off")) views[slot].CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
                }
                var ids = environments.SelectMany(e => e.GetProcessInfos()).Select(p => (int)p.ProcessId).Append(Environment.ProcessId).Distinct();
                samples.Add(sampler.Capture(ids, views.Count, startupMs));
                if (ticks % 60 == 0)
                {
                    var current = (PerformanceSample)samples[^1];
                    Console.WriteLine("MULTITAB_PROGRESS " + JsonSerializer.Serialize(new { seconds = (int)running.Elapsed.TotalSeconds, switches, reopenings, current.PrivateBytes, current.WorkingSet }));
                }
            }
            for (int i = 0; i < views.Count; i++)
            {
                int finalPulses = int.Parse(await views[i].CoreWebView2.ExecuteScriptAsync("window.pulses"));
                if (finalPulses < 2)
                {
                    await Task.Delay(1100);
                    if (int.Parse(await views[i].CoreWebView2.ExecuteScriptAsync("window.pulses")) <= finalPulses) throw new Exception("Background heartbeat stopped: slot " + i);
                }
                views[i].CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                if (views[i].CoreWebView2.MemoryUsageTargetLevel != CoreWebView2MemoryUsageTargetLevel.Normal) throw new Exception("Normal memory policy failed");
            }
            if (failures.Count > 0) throw new Exception(string.Join(",", failures));
            string report = Path.Combine(work, "measurements.json");
            await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { count, duration, staggered, shared = sharedEnvironment != null, gpu = !args.Contains("--gpu-off"), startupMs, switches, reopenings, failures, samples }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("MULTITAB_OK " + report);
        }
        finally { foreach (var view in views.Where(v => v != first)) { first.Parent?.Controls.Remove(view); view.Dispose(); } }
    }
    private const string Html = """
<!doctype html><canvas width="1100" height="650"></canvas><script>
window.pulses=0;setInterval(()=>pulses++,250);
const c=document.querySelector('canvas'),g=c.getContext('2d');
function draw(t){g.fillStyle='#172536';g.fillRect(0,0,c.width,c.height);
for(let i=0;i<120;i++){g.fillStyle=`hsl(${(i*7+t/20)%360} 50% 50%)`;g.fillRect((i*87+t/8)%1100,i*53%650,40,40);}requestAnimationFrame(draw);}requestAnimationFrame(draw);
</script>
""";
}
