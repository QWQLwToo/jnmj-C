using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Opt-in Windows smoke test. Uses a disposable browser profile; never reads the
// user's cookies and never confirms a login. Reports stages only, without QR/token data.
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("--background-media")) { BackgroundMediaSmoke.RunHidden(args); return; }
        if (args.Contains("--component-lifecycle")) { HiddenComponentSmoke.RunHidden(args); return; }
        // A nonzero opacity keeps Chromium animation frames/input processing active
        // for the viewport integration check without obscuring the user's desktop.
        using var form = new Form { Width = 1200, Height = 800, ShowInTaskbar = false, Opacity = args.Contains("--viewport") || args.Contains("--lobby-background") || args.Contains("--inputs") || args.Contains("--plugin-pointer") || args.Contains("--stability") ? 0.01 : 0 };
        var web = new WebView2 { Dock = DockStyle.Fill };
        form.Controls.Add(web);
        form.Shown += async (_, _) =>
        {
            int exitCode = 0;
            try { await Run(web, args); }
            catch (Exception ex) { Console.WriteLine("SMOKE_FAILED " + ex.Message); exitCode = 1; }
            finally { web.Dispose(); form.Close(); Environment.ExitCode = exitCode; }
        };
        Application.Run(form);
    }

    private static async Task Run(WebView2 web, string[] args)
    {
        if (args.Contains("--bridge-soak")) { await BridgeSoak.Run(web, args); return; }
        if (args.Contains("--stability")) { await MultiTabSmoke.Run(web, args); return; }
        string root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
        string work = Path.Combine(Path.GetTempPath(), "jnd-webview-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(work, "site", "yxxsgs", "pc"));
        var options = args.Contains("--viewport") || args.Contains("--lobby-background") || args.Contains("--inputs") || args.Contains("--plugin-pointer") ? new CoreWebView2EnvironmentOptions(
            "--disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling") : null;
        if (args.Contains("--stable-runtime")) { options ??= new CoreWebView2EnvironmentOptions(); options.ReleaseChannels = CoreWebView2ReleaseChannels.Stable; }
        var env = await CoreWebView2Environment.CreateAsync(Environment.GetEnvironmentVariable("JND_WEBVIEW_RUNTIME"), Path.Combine(work, "profile"), options);
        await web.EnsureCoreWebView2Async(env);
        var core = web.CoreWebView2;
        Console.WriteLine("WEBVIEW_RUNTIME " + env.BrowserVersionString);
        if (args.Contains("--lobby-background"))
        {
            await LobbyBackgroundSmoke.Run(core, work, args);
            return;
        }
        if (args.Contains("--inputs"))
        {
            await InputAlignmentSmoke.Run(core, root, work);
            return;
        }
        if (args.Contains("--plugin-pointer"))
        {
            int index = Array.IndexOf(args, "--plugin-pointer");
            if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("--plugin-pointer requires a userscript path");
            await PluginPointerSmoke.Run(core, work, Path.GetFullPath(args[index + 1]));
            return;
        }
        if (args.Contains("--custom"))
        {
            await CustomPluginSmoke.Run(core, work);
            return;
        }
        if (args.Contains("--components"))
        {
            await ComponentPersistenceSmoke.Run(core, root, work, args.Contains("--migrated"));
            return;
        }
        if (args.Contains("--viewport"))
        {
            await ViewportSmoke.Run(core, work);
            return;
        }
        var injector = new ScriptInjector(root, null, null, true);
        using var requests = new GmRequestHost();
        string registration = await core.AddScriptToExecuteOnDocumentCreatedAsync(injector.BuildBootstrapScript(1, "4399"));
        var nested = new TaskCompletionSource<string>();
        int frames = 0;
        void Attach(CoreWebView2Frame frame)
        {
            frames++;
            frame.FrameCreated += (_, e) => Attach(e.Frame);
            string url = "";
            frame.NavigationStarting += (_, e) => url = e.Uri;
            frame.DOMContentLoaded += async (_, e) =>
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !EntriesManager.MatchesAnyEntry(uri)) return;
                try
                {
                    string result = await frame.ExecuteScriptAsync(injector.BuildGameEnhancementsScript(1, "4399", Array.Empty<PluginMeta>()));
                    nested.TrySetResult(result);
                }
                catch (Exception ex) { nested.TrySetException(ex); }
            };
        }
        core.FrameCreated += (_, e) => Attach(e.Frame);
        string site = Path.Combine(work, "site");
        core.SetVirtualHostNameToFolderMapping("portal.test", site, CoreWebView2HostResourceAccessKind.Allow);
        core.SetVirtualHostNameToFolderMapping("middle.test", site, CoreWebView2HostResourceAccessKind.Allow);
        core.SetVirtualHostNameToFolderMapping("game.4399iw2.com", site, CoreWebView2HostResourceAccessKind.Allow);
        await File.WriteAllTextAsync(Path.Combine(site, "outer.html"), "<iframe src='https://middle.test/middle.html'></iframe>");
        await File.WriteAllTextAsync(Path.Combine(site, "middle.html"), "<iframe src='https://game.4399iw2.com/yxxsgs/pc/index.html'></iframe>");
        await File.WriteAllTextAsync(Path.Combine(site, "yxxsgs", "pc", "index.html"), "<!doctype html><html><head><meta http-equiv='Content-Security-Policy' content=\"script-src 'self'\"></head><body>game fixture</body></html>");
        core.Navigate("https://portal.test/outer.html");
        string nestedResult = await nested.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Console.WriteLine("NESTED_GAME " + JsonSerializer.Serialize(new { frames, result = nestedResult }));
        if (!nestedResult.Contains("\"ok\":true")) throw new Exception("嵌套游戏页组件注入失败");
        core.ClearVirtualHostNameToFolderMapping("game.4399iw2.com");
        core.RemoveScriptToExecuteOnDocumentCreated(registration);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(injector.BuildBootstrapScript(1, "guanfu"));

        var bridgeReady = new TaskCompletionSource<bool>();
        TaskCompletionSource<string>? qrState = null;
        TaskCompletionSource<string>? webUrlResult = null;
        int activeRequest = 0;
        core.WebMessageReceived += async (_, e) =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var msg = doc.RootElement;
                string type = msg.GetProperty("type").GetString() ?? "";
                if (type == "gm-xhr")
                {
                    string id = msg.GetProperty("reqId").GetString()!;
                    string result = await requests.ExecuteRequestAsync(id, msg.GetProperty("details").GetRawText());
                    if (msg.GetProperty("details").GetProperty("url").GetString()?.Contains("/ajaxHandler/jsRemoteLogin") == true)
                    {
                        using var transport = JsonDocument.Parse(result);
                        if (transport.RootElement.TryGetProperty("responseText", out var text))
                        {
                            using var body = JsonDocument.Parse(text.GetString() ?? "{}");
                            if (body.RootElement.TryGetProperty("errorCode", out var code)) Console.WriteLine("HUAWEI_CAS_CODE " + code.ToString());
                        }
                    }
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-gm-xhr-response", reqId = id, payload = JsonSerializer.Deserialize<object>(result) }));
                }
                else if (type == "gm-xhr-abort") requests.AbortRequest(msg.GetProperty("reqId").GetString()!);
                else if (type == "jnd-login-bridge-ready") bridgeReady.TrySetResult(true);
                else if (type == "jnd-login-web-url-result")
                {
                    if (msg.TryGetProperty("url", out var webUrl) && webUrl.ValueKind == JsonValueKind.String) webUrlResult?.TrySetResult(webUrl.GetString()!);
                    else webUrlResult?.TrySetException(new Exception("Official authorization URL unavailable"));
                }
                else if (type == "jnd-login-state" && msg.GetProperty("requestId").GetInt32() == activeRequest)
                {
                    var state = msg.GetProperty("state");
                    string stage = state.TryGetProperty("stage", out var s) ? s.GetString() ?? "" : "";
                    bool hasQr = state.TryGetProperty("qr", out var qr) && !string.IsNullOrEmpty(qr.GetString());
                    string errorCode = state.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code) ? code.GetString() ?? "" : "";
                    if (hasQr || errorCode.Length > 0 || stage == "error") qrState?.TrySetResult(JsonSerializer.Serialize(new { stage, hasQr, errorCode }));
                }
            }
            catch (Exception ex) { Console.WriteLine("MESSAGE_ERROR " + ex.GetType().Name); }
        };
        await Navigate(core, "https://my.4399.com/yxsgs/", "4399_PORTAL");
        await Navigate(core, "https://web.sanguosha.com/login/x/index", "OFFICIAL_LOGIN");
        core.PostWebMessageAsJson("{\"type\":\"jnd-login-bridge-ping\",\"generation\":1}");
        await bridgeReady.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var failures = new List<string>();
        int cycles = int.TryParse(args.FirstOrDefault(a => a.StartsWith("--cycles="))?[9..], out int requestedCycles) ? Math.Clamp(requestedCycles, 1, 3) : 1;
        for (int cycle = 0; cycle < cycles; cycle++)
        foreach (var provider in EntriesManager.Providers)
        {
            if (args.Contains("--web-only")) break;
            if (args.Length > 1 && !args.Skip(1).Contains(provider.Id)) continue;
            activeRequest++;
            qrState = new TaskCompletionSource<string>();
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-start", provider = provider.Id, requestId = activeRequest }));
            try
            {
                string result = await qrState.Task.WaitAsync(TimeSpan.FromSeconds(25));
                Console.WriteLine("QR " + provider.Id + " " + result);
                using var state = JsonDocument.Parse(result);
                if (!state.RootElement.GetProperty("hasQr").GetBoolean() || state.RootElement.GetProperty("errorCode").GetString() != "") failures.Add("QR " + provider.Id);
            }
            catch (TimeoutException) { Console.WriteLine("QR " + provider.Id + " TIMEOUT"); failures.Add("QR timeout " + provider.Id); }
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-cancel", requestId = activeRequest }));
            await Task.Delay(800);
        }
        if (args.Contains("--web-logins") || args.Contains("--web-only"))
        {
            foreach (var provider in EntriesManager.WebProviders)
            {
                if (args.Skip(1).Any(a => !a.StartsWith("--")) && !args.Skip(1).Contains(provider.Id)) continue;
                webUrlResult = new TaskCompletionSource<string>();
                core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-web-url", provider = provider.Id, requestId = ++activeRequest }));
                try
                {
                    string url = await webUrlResult.Task.WaitAsync(TimeSpan.FromSeconds(25));
                    using var auth = new WebView2 { Dock = DockStyle.Fill, Visible = false };
                    web.Parent!.Controls.Add(auth);
                    var authOptions = env.CreateCoreWebView2ControllerOptions();
                    authOptions.ProfileName = "Authorization-" + provider.Id; authOptions.IsInPrivateModeEnabled = true;
                    await auth.EnsureCoreWebView2Async(env, authOptions);
                    var authCore = auth.CoreWebView2;
                    var loaded = new TaskCompletionSource<bool>();
                    authCore.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
                    authCore.NewWindowRequested += (_, e) => { e.Handled = true; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && uri.Scheme == "https" && GmRequestHost.HostAllowed(uri.Host)) authCore.Navigate(e.Uri); };
                    authCore.Navigate(url);
                    bool success = await loaded.Task.WaitAsync(TimeSpan.FromSeconds(25));
                    await Task.Delay(6000);
                    string health = await authCore.ExecuteScriptAsync("({busy:document.body.innerText.includes('系统繁忙'),inputs:document.querySelectorAll('input').length,hasBody:document.body.innerText.trim().length>0,host:location.hostname})");
                    Console.WriteLine("WEB " + provider.Id + " " + JsonSerializer.Serialize(new { success, health = JsonSerializer.Deserialize<object>(health) }));
                    using var checkedHealth = JsonDocument.Parse(health);
                    if (!success || !checkedHealth.RootElement.GetProperty("hasBody").GetBoolean() || checkedHealth.RootElement.GetProperty("busy").GetBoolean()) failures.Add("WEB " + provider.Id);
                    web.Parent.Controls.Remove(auth);
                }
                catch (Exception ex) { Console.WriteLine("WEB " + provider.Id + " FAILED " + ex.GetType().Name); failures.Add("WEB " + provider.Id); }
            }
        }
        Console.WriteLine("PROFILE " + work);
        if (failures.Count > 0) throw new Exception("Channel checks failed: " + string.Join(", ", failures));
        Console.WriteLine("CHANNEL_MATRIX_PASSED");
    }

    private static async Task Navigate(CoreWebView2 core, string url, string label)
    {
        var completion = new TaskCompletionSource<string>();
        void Complete(object? sender, CoreWebView2NavigationCompletedEventArgs e) => completion.TrySetResult(JsonSerializer.Serialize(new { e.IsSuccess, error = e.WebErrorStatus.ToString() }));
        core.NavigationCompleted += Complete;
        try
        {
            core.Navigate(url);
            Console.WriteLine(label + " " + await completion.Task.WaitAsync(TimeSpan.FromSeconds(35)));
        }
        finally { core.NavigationCompleted -= Complete; }
    }
}

// Opt-in integration check against the game's actual Laya engine, in an isolated
// local fixture/profile. No login, game traffic, or user cookies are required.
internal static class ViewportSmoke
{
    internal static async Task Run(CoreWebView2 core, string work)
    {
        string site = Path.Combine(work, "viewport");
        Directory.CreateDirectory(site);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        byte[] archive = await http.GetByteArrayAsync("https://web.sanguosha.com/10/pc/libs/min/laya.sgs");
        using (var zip = new ZipArchive(new MemoryStream(archive)))
        {
            var entry = zip.GetEntry("laya.core.min.js") ?? throw new Exception("Laya core missing from game engine archive");
            using var reader = new StreamReader(entry.Open());
            await File.WriteAllTextAsync(Path.Combine(site, "laya.js"), await reader.ReadToEndAsync());
        }
        string payload = Path.Combine(work, "fixture-host", "payload");
        Directory.CreateDirectory(payload);
        await File.WriteAllTextAsync(Path.Combine(payload, "jinnangdai.runtime.js"), "window.__viewportSmoke = true;");
        await File.WriteAllTextAsync(Path.Combine(payload, "daxiaochao.user.js"), "// Deliberately no small-note plugin: content fitting must be independent.");
        var injector = new ScriptInjector(Path.GetDirectoryName(payload)!, Path.Combine(work, "runtime-cache"), Path.Combine(work, "builtin-plugins"));
        string install = injector.BuildGameEnhancementsScript(1, "4399", Array.Empty<PluginMeta>(), GameViewportMode.Manual);
        foreach (string host in new[] { "web.sanguosha.com", "game.4399iw2.com" })
        {
            core.SetVirtualHostNameToFolderMapping(host, site, CoreWebView2HostResourceAccessKind.Allow);
            string directory = host == "web.sanguosha.com" ? "10/pc" : "yxxsgs/pc";
            string target = Path.Combine(site, directory);
            Directory.CreateDirectory(target);
            await File.WriteAllTextAsync(Path.Combine(target, "index.html"), Fixture);
            var loaded = new TaskCompletionSource<bool>();
            void Completed(object? sender, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
            core.NavigationCompleted += Completed;
            try
            {
                core.Navigate($"https://{host}/{directory}/index.html");
                if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new Exception("Fixture navigation failed");
            }
            finally { core.NavigationCompleted -= Completed; }
            await Task.Delay(400);
            string init = await core.ExecuteScriptAsync("JSON.stringify({ready:!!window.fixture, error:window.fixtureError})");
            Console.WriteLine("VIEWPORT_ENGINE " + host + " " + init);
            if (!(await Evaluate(core, "!!window.fixture")).GetBoolean()) throw new Exception("Laya fixture failed to initialize");
            await core.ExecuteScriptAsync(injector.BuildBootstrapScript(1, host == "web.sanguosha.com" ? "guanfu" : "4399"));
            await core.ExecuteScriptAsync("fixture.originalStyle=fixture.snapshotStyle()");
            string installed = await core.ExecuteScriptAsync(install);
            if (!installed.Contains("\"ok\":true")) throw new Exception("Viewport injection failed: " + installed);
            await Task.Delay(400);
            await core.ExecuteScriptAsync(injector.BuildGameViewportHandlesScript(false));
            await Task.Delay(100);
            if ((await Evaluate(core, "!!document.querySelector('#jnd-game-viewport-handles')")).GetBoolean()) throw new Exception("Explicitly hidden manual handles were still visible");
            await core.ExecuteScriptAsync(injector.BuildGameViewportHandlesScript(true));
            await Task.Delay(100);
            foreach (double scale in new[] { 0.5, 1.0, 1.5 })
            {
                await core.ExecuteScriptAsync(injector.BuildGameViewportFitScaleScript(scale));
                await Task.Delay(100);
                var state = await Evaluate(core, "window.viewportState()");
                if (state.ValueKind == JsonValueKind.Null)
                    throw new Exception("Viewport measurement failed: " + await core.ExecuteScriptAsync("(()=>{try{return viewportState()}catch(e){const c=document.querySelector('#layaCanvas'),v=window.__JND_GAME_VIEWPORT_FIT_CONTROLLER;return {error:String(e.stack),errors:window.fixtureErrors,mode:v?.mode,scheduled:v?.scheduled,renderScheduled:v?.renderScheduled,state:!!v?.state,content:v?.contentRect,parent:c.parentElement.outerHTML.slice(0,200),parentRect:c.parentElement.getBoundingClientRect().toJSON(),dock:document.querySelector('#dock')?.getBoundingClientRect().toJSON(),canvas:c?.outerHTML.slice(0,1500)}}})()"));
                Console.WriteLine("VIEWPORT_FIT " + host + " " + state.GetRawText());
                if (state.GetProperty("edgeError").GetDouble() > 2) throw new Exception("Handles do not follow game content");
                if (scale == 1 && state.GetProperty("fitGap").GetDouble() > 2) throw new Exception("Game content is not maximized");
                if (state.GetProperty("overlayRight").GetDouble() > state.GetProperty("dockLeft").GetDouble() + 1) throw new Exception("Handles cover sidebar");
                var point = state.GetProperty("button");
                int clicks = (await Evaluate(core, "window.fixture.clicks")).GetInt32();
                await Mouse(core, "mouseMoved", point);
                await Mouse(core, "mousePressed", point);
                await Mouse(core, "mouseReleased", point);
                await Task.Delay(150);
                if ((await Evaluate(core, "window.fixture.clicks")).GetInt32() != clicks + 1) throw new Exception("Laya button hit testing is offset");
            }
            await core.ExecuteScriptAsync(injector.BuildGameViewportFitScaleScript(0.5));
            await Task.Delay(100);
            var handle = await Evaluate(core, "(()=>{const r=document.querySelector('#jnd-game-viewport-handles').lastElementChild.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            await Mouse(core, "mouseMoved", handle);
            await Mouse(core, "mousePressed", handle);
            var end = JsonSerializer.SerializeToElement(new { x = handle.GetProperty("x").GetDouble() + 50, y = handle.GetProperty("y").GetDouble() + 28 });
            await Mouse(core, "mouseMoved", end, buttons: 1);
            await Task.Delay(100);
            await Mouse(core, "mouseReleased", end);
            if ((await Evaluate(core, "window.__JND_GAME_VIEWPORT_FIT_CONTROLLER.scale")).GetDouble() <= 0.5) throw new Exception("Native pointer resize failed");
            await core.ExecuteScriptAsync("fixture.game.scale(0.75,0.75);fixture.game.pos(400,362.5)");
            await Task.Delay(450);
            if ((await Evaluate(core, "viewportState().edgeError")).GetDouble() > 2) throw new Exception("Scene change did not update handles");
            await core.ExecuteScriptAsync(injector.BuildGameViewportFitScaleScript(1));
            await Task.Delay(100);
            string screenshot = Path.Combine(work, host + "-viewport.png");
            using (var file = File.Create(screenshot)) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
            Console.WriteLine("VIEWPORT_SCREENSHOT " + screenshot);
            await RepeatedResize(core, injector, host);
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.Manual, 0.75, true, 1));
            await Task.Delay(100);
            var switchingHandle = await Evaluate(core, "(()=>{const r=document.querySelector('#jnd-game-viewport-handles').lastElementChild.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            await Mouse(core, "mousePressed", switchingHandle);
            if (!(await Evaluate(core, "!!window.__JND_GAME_VIEWPORT_FIT_CONTROLLER.drag")).GetBoolean())
                throw new Exception("Expected active manual drag before switching mode");
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.SmartMatch, 0.75, true, 2));
            await Mouse(core, "mouseReleased", switchingHandle);
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.Manual, 1.25, true, 1));
            if (!(await Evaluate(core, "(()=>{const v=window.__JND_GAME_VIEWPORT_FIT_CONTROLLER;return v.mode==='SmartMatch' && !v.drag && !v.overlay && v.scale===0.75})()")).GetBoolean())
                throw new Exception("Mode switch left a drag or overlay, or accepted an older revision");
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.Manual, 0.75, true, 3));
            await Task.Delay(100);
            if (!(await Evaluate(core, "!!document.querySelector('#jnd-game-viewport-handles')")).GetBoolean())
                throw new Exception("Returning to manual mode did not restore the saved handle preference");
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.Disabled, 0.75, true, 4));
            await Task.Delay(100);
            if ((await Evaluate(core, "!!document.querySelector('#jnd-game-viewport-handles')")).GetBoolean()) throw new Exception("Disabling viewport left handles behind");
            if (!(await Evaluate(core, "fixture.originalStyle === fixture.snapshotStyle()")).GetBoolean())
                throw new Exception("Disabling viewport did not restore canvas styles: " + await core.ExecuteScriptAsync("({before:fixture.originalStyle,after:fixture.snapshotStyle()})"));
            Console.WriteLine("VIEWPORT_PASSED " + host);
        }
    }

    private static async Task RepeatedResize(CoreWebView2 core, ScriptInjector injector, string host)
    {
        foreach (string mode in new[] { "noscale", "showall" })
        {
            await core.ExecuteScriptAsync("Laya.stage.scaleMode='" + mode + "'");
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.SmartMatch));
            foreach (double dpr in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                async Task Resize(int width, int height)
                {
                    var previous = await Evaluate(core, "__JND_GAME_VIEWPORT_FIT_CONTROLLER.getDiagnostics()");
                    int fits = previous.GetProperty("fitCount").GetInt32();
                    bool changedSize = previous.GetProperty("viewport").GetProperty("width").GetInt32() != width || previous.GetProperty("viewport").GetProperty("height").GetInt32() != height;
                    await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", JsonSerializer.Serialize(new { width, height, deviceScaleFactor = dpr, mobile = false }));
                    await Task.Delay(45);
                    var calculated = await Evaluate(core, "__JND_GAME_VIEWPORT_FIT_CONTROLLER.getDiagnostics()");
                    if (changedSize && calculated.GetProperty("fitCount").GetInt32() <= fits ||
                        calculated.GetProperty("viewport").GetProperty("width").GetInt32() != width ||
                        calculated.GetProperty("viewport").GetProperty("height").GetInt32() != height)
                        throw new Exception("SmartMatch did not recalculate after resize: " + calculated.GetRawText());
                    if (mode == "showall")
                    {
                        var settle = System.Diagnostics.Stopwatch.StartNew();
                        while (true)
                        {
                            var quality = await Evaluate(core, "__JND_GAME_VIEWPORT_FIT_CONTROLLER.getDiagnostics()");
                            if (quality.GetProperty("canvasWidth").GetInt32() == (int)Math.Round(width * dpr, MidpointRounding.AwayFromZero) && quality.GetProperty("canvasHeight").GetInt32() == (int)Math.Round(height * dpr, MidpointRounding.AwayFromZero)) break;
                            if (settle.ElapsedMilliseconds > 430) throw new Exception("Retinal buffer did not settle after DPI/size change: " + JsonSerializer.Serialize(new { width, height, dpr, quality }) + " " + await core.ExecuteScriptAsync("(()=>{const c=__JND_GAME_VIEWPORT_FIT_CONTROLLER;return {signature:c.qualitySignature,scheduled:c.scheduled,animation:c.animation,paused:c.paused,width:innerWidth,height:innerHeight,mode:Laya.stage.scaleMode,render:c.renderScheduled}})()"));
                            await Task.Delay(20);
                        }
                    }
                }
                await Resize(1200, 800);
                var before = await Evaluate(core, "__JND_GAME_VIEWPORT_FIT_CONTROLLER.getDiagnostics()");
                await core.ExecuteScriptAsync("document.querySelector('#layaContainer').style.width='320px';document.querySelector('#layaContainer').style.height='240px'");
                double slowest = 0;
                for (int i = 0; i < 75; i++)
                {
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    await Resize(640 + (i * 37 % 800), 480 + (i * 53 % 420));
                    var state = await Evaluate(core, "__JND_GAME_VIEWPORT_FIT_CONTROLLER.getDiagnostics()");
                    if (state.GetProperty("contentRect").ValueKind == JsonValueKind.Null) throw new Exception("Resize lost game geometry");
                    slowest = Math.Max(slowest, elapsed.Elapsed.TotalMilliseconds);
                    if (elapsed.Elapsed.TotalMilliseconds > 500) throw new Exception("Resize failed to settle in 500 ms");
                }
                await Resize(1200, 800);
                var after = await Evaluate(core, "__JND_GAME_VIEWPORT_FIT_CONTROLLER.getDiagnostics()");
                if (before.GetProperty("canvasWidth").GetInt32() != after.GetProperty("canvasWidth").GetInt32() || before.GetProperty("canvasHeight").GetInt32() != after.GetProperty("canvasHeight").GetInt32()) throw new Exception("Repeated resize changed backing resolution at same dimensions: " + JsonSerializer.Serialize(new { mode, dpr, before, after }));
                foreach (string property in new[] { "left", "top", "width", "height" })
                    if (Math.Abs(before.GetProperty("contentRect").GetProperty(property).GetDouble() - after.GetProperty("contentRect").GetProperty(property).GetDouble()) > 2)
                        throw new Exception("Repeated resize accumulated geometry drift");
                int clicks = (await Evaluate(core, "fixture.clicks")).GetInt32();
                var point = await Evaluate(core, "fixture.buttonPoint()");
                await Mouse(core, "mouseMoved", point); await Mouse(core, "mousePressed", point); await Mouse(core, "mouseReleased", point);
                await Task.Delay(80);
                if ((await Evaluate(core, "fixture.clicks")).GetInt32() != clicks + 1) throw new Exception("Repeated resize changed input mapping");
                Console.WriteLine("VIEWPORT_RESIZE_OK " + JsonSerializer.Serialize(new { host, mode, dpr, cycles = 75, slowestMs = Math.Round(slowest, 1), before, after }));
            }
        }
        await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
        await core.ExecuteScriptAsync("Laya.stage.scaleMode='noscale'");
        await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.Manual, handlesVisible: true));
        await Task.Delay(150);
    }

    private static async Task<JsonElement> Evaluate(CoreWebView2 core, string script)
    {
        string result = await core.ExecuteScriptAsync(script);
        return JsonSerializer.Deserialize<JsonElement>(result);
    }

    private static Task<string> Mouse(CoreWebView2 core, string type, JsonElement point, int buttons = 0) =>
        core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new
        {
            type, x = point.GetProperty("x").GetDouble(), y = point.GetProperty("y").GetDouble(),
            button = type == "mouseMoved" ? "none" : "left", buttons = type == "mousePressed" ? 1 : buttons, clickCount = 1
        }));

    private const string Fixture = """
        <!doctype html><html><head><meta charset="utf-8"><style>
        html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#242424}
        #dock{position:fixed;right:0;top:0;bottom:0;width:240px;background:#34302a;color:#ffe284;z-index:100000}
        </style></head><body><aside id="dock">小抄区域 / viewport integration fixture</aside>
        <script src="/laya.js"></script><script>
        window.fixtureErrors=[];window.addEventListener('error',e=>fixtureErrors.push(String(e.error?.stack||e.message)));
        try {
            Laya.init(2000,1400); Laya.stage.scaleMode='noscale'; Laya.stage.size(2000,1400);
            Laya.stage.bgColor='#242424';
            const root=new Laya.Sprite();root.size(2000,1400);Laya.stage.addChild(root);
            const game=new Laya.Sprite();game.size(1600,900);game.pos(200,250);root.addChild(game);
            game.graphics.drawRect(0,0,1600,900,'#42655a');
            const button=new Laya.Sprite();button.size(240,120);button.pos(680,390);game.addChild(button);
            button.graphics.drawRect(0,0,240,120,'#ffe284');button.mouseEnabled=true;
            window.fixture={game,button,clicks:0};button.on('click',button,()=>fixture.clicks++);
            fixture.snapshotStyle=()=>{const s=document.querySelector('#layaCanvas').style;return JSON.stringify(Array.from(s).sort().map(k=>[k,s.getPropertyValue(k),s.getPropertyPriority(k)]));};
            fixture.originalStyle=fixture.snapshotStyle();
            fixture.buttonPoint=()=>{
                const c=document.querySelector('#layaCanvas'),r=c.getBoundingClientRect(),p=button.localToGlobal(new Laya.Point(120,60),true);
                Laya.stage.transform.transformPoint(p);
                return {x:r.left+p.x/c.width*r.width,y:r.top+p.y/c.height*r.height};
            };
            window.viewportState=()=>{
                const c=document.querySelector('#layaCanvas').getBoundingClientRect(),s=Laya.stage;
                const p=game.localToGlobal(new Laya.Point(0,0),true),q=game.localToGlobal(new Laya.Point(1600,900),true);
                const l=c.left+p.x/s.width*c.width,t=c.top+p.y/s.height*c.height,w=(q.x-p.x)/s.width*c.width,h=(q.y-p.y)/s.height*c.height;
                const o=document.querySelector('#jnd-game-viewport-handles').getBoundingClientRect();
                const d=document.querySelector('#dock').getBoundingClientRect(),r=Math.min(innerWidth,d.left),b=innerHeight;
                const bp=button.localToGlobal(new Laya.Point(120,60),true);
                return {content:{left:l,top:t,width:w,height:h},overlayRight:o.right,dockLeft:d.left,
                    edgeError:Math.max(Math.abs(o.left-Math.max(0,l)),Math.abs(o.top-Math.max(0,t)),Math.abs(o.right-Math.min(r,l+w)),Math.abs(o.bottom-Math.min(b,t+h))),
                    fitGap:Math.min(Math.abs(w-r),Math.abs(h-b)),button:{x:c.left+bp.x/s.width*c.width,y:c.top+bp.y/s.height*c.height}};
            };
        } catch(error) {window.fixtureError=String(error.stack||error);}
        </script></body></html>
        """;
}
