using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.WinForms;

internal static class BridgeSoak
{
    internal static async Task Run(WebView2 view, string[] args)
    {
        int seconds = int.TryParse(args.FirstOrDefault(a => a.StartsWith("--duration-seconds="))?.Split('=')[1], out var number) ? Math.Clamp(number, 10, 28800) : 28800;
        string work = Path.Combine(Path.GetTempPath(), "jnd-bridge-soak-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
        var environment = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, Path.Combine(work, "profile"),
            new Microsoft.Web.WebView2.Core.CoreWebView2EnvironmentOptions("--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows"));
        await view.EnsureCoreWebView2Async(environment);
        var core = view.CoreWebView2;
        using var requests = new GmRequestHost(new HttpClient(new FixtureTransport()));
        var injector = new ScriptInjector(args[0], null, null, true);
        long completed = 0, outstanding = 0, failures = 0;
        core.WebMessageReceived += async (_, e) =>
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var message = doc.RootElement;
            string type = message.GetProperty("type").GetString()!;
            if (type == "gm-xhr")
            {
                string id = message.GetProperty("reqId").GetString()!;
                Interlocked.Increment(ref outstanding);
                try
                {
                    string response = await requests.ExecuteRequestAsync(id, message.GetProperty("details").GetRawText());
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-gm-xhr-response", reqId = id, payload = JsonSerializer.Deserialize<object>(response) }));
                    Interlocked.Increment(ref completed);
                }
                catch { Interlocked.Increment(ref failures); }
                finally { Interlocked.Decrement(ref outstanding); }
            }
            else if (type == "gm-xhr-abort") requests.AbortRequest(message.GetProperty("reqId").GetString()!);
        };
        core.ProcessFailed += (_, _) => failures++;
        string script = injector.BuildBootstrapScript(1, "guanfu");
        // Exercise actual GM message routing, while the deterministic transport
        // keeps long runs independent of official servers and user credentials.
        await File.WriteAllTextAsync(Path.Combine(work, "index.html"), "<!doctype html><title>isolated bridge soak</title>");
        core.SetVirtualHostNameToFolderMapping("web.sanguosha.com", work, Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.DenyCors);
        core.Navigate("https://web.sanguosha.com/index.html");
        await Task.Delay(500);
        await core.ExecuteScriptAsync(script);
        await core.ExecuteScriptAsync("""
            window.soak={load:0,timeout:0,abort:0,error:0,pulses:0};
            window.soakTick=()=>{
                soak.pulses++;
                for(const path of ['ok','deadline','cancel']){
                    const request=GM_xmlhttpRequest({url:'https://web.sanguosha.com/'+path,timeout:path==='deadline'?10:1000,
                        onload:()=>soak.load++,ontimeout:()=>soak.timeout++,onabort:()=>soak.abort++,onerror:()=>soak.error++});
                    if(path==='cancel')request.abort();
                }
            };
            """);
        var watch = Stopwatch.StartNew();
        long baselineBytes = Process.GetCurrentProcess().PrivateMemorySize64;
        Console.WriteLine("BRIDGE_SOAK_STARTED " + JsonSerializer.Serialize(new { seconds, utc = DateTimeOffset.UtcNow, runtime = environment.BrowserVersionString, work }));
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            await core.ExecuteScriptAsync("soakTick()");
            await Task.Delay(1000);
            if (watch.Elapsed.TotalSeconds % 60 < 1)
            {
                string state = await core.ExecuteScriptAsync("soak");
                using var snapshot = JsonDocument.Parse(state);
                if (failures != 0 || snapshot.RootElement.GetProperty("error").GetInt32() != 0 || outstanding > 3) throw new Exception("Bridge soak detected a failed request or growing backlog");
                long bytes = Process.GetCurrentProcess().PrivateMemorySize64;
                Console.WriteLine("BRIDGE_SOAK_SAMPLE " + JsonSerializer.Serialize(new { elapsedSeconds = Math.Round(watch.Elapsed.TotalSeconds), completed, outstanding, failures, privateBytes = bytes, state = JsonSerializer.Deserialize<object>(state) }));
                if (bytes - baselineBytes > 256L * 1024 * 1024) throw new Exception("Bridge host memory grew beyond 256 MiB");
            }
        }
        var result = JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync("soak"));
        if (result.GetProperty("load").GetInt32() < seconds / 2 || result.GetProperty("timeout").GetInt32() < seconds / 2 || result.GetProperty("abort").GetInt32() < seconds / 2 || failures != 0)
            throw new Exception("Bridge callbacks stopped advancing: " + JsonSerializer.Serialize(new { completed, outstanding, failures, result }));
        Console.WriteLine("BRIDGE_SOAK_PASSED " + JsonSerializer.Serialize(new { elapsedSeconds = watch.Elapsed.TotalSeconds, completed, outstanding, failures, result }));
    }

    private sealed class FixtureTransport : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            await Task.Delay(request.RequestUri!.AbsolutePath == "/ok" ? 1 : 500, token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("fixture") };
        }
    }
}
