using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

// Full bundled payloads in a message-only HWND: no desktop window or account data.
internal static class HiddenComponentSmoke
{
    internal static void RunHidden(string[] args)
    {
        var host = new NativeWindow();
        host.CreateHandle(new CreateParams { Caption = "JND component lifecycle smoke", Parent = new IntPtr(-3) });
        using var context = new ApplicationContext();
        EventHandler? start = null;
        start = async (_, _) =>
        {
            Application.Idle -= start;
            try { await Run(host.Handle, args).WaitAsync(TimeSpan.FromSeconds(90)); }
            catch (Exception ex) { Console.WriteLine("COMPONENT_SMOKE_FAILED " + ex); Environment.ExitCode = 1; }
            finally { context.ExitThread(); }
        };
        Application.Idle += start;
        try { Application.Run(context); }
        finally { host.DestroyHandle(); }
    }

    private static async Task Run(IntPtr handle, string[] args)
    {
        string root = Path.GetFullPath(args[0]);
        bool nested = args.Contains("--nested"), reproduce = args.Contains("--without-coordinator");
        var scenario = ChannelSmokeScenario.Resolve(args);
        string? runtime = args.FirstOrDefault(x => x.StartsWith("--runtime=", StringComparison.Ordinal))?[10..];
        if (runtime != null) runtime = Path.GetFullPath(runtime);
        string work = Path.Combine(Path.GetTempPath(), "jnd-hidden-components-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        HiddenSmokeData.Configure(work);
        var streams = new List<Stream>();
        // Inline the unchanged engine fixture so out-of-process iframe resource
        // interception does not determine whether the engine exists at all.
        string engine = File.ReadAllText(Path.Combine(root, "src-csharp/Jinnangdai.WebViewSmoke/Fixtures/LegacyMedia/engine-laya.core.min.js"));
        if (engine.Contains("</script", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe inline fixture delimiter.");
        CoreWebView2Controller? controller = null;
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(runtime, Path.Combine(work, "profile"),
                new CoreWebView2EnvironmentOptions("--disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling"));
            controller = await env.CreateCoreWebView2ControllerAsync(handle);
            controller.Bounds = new Rectangle(0, 0, 960, 540);
            controller.IsVisible = true;
            var core = controller.CoreWebView2;
            core.IsMuted = true;
            core.GetDevToolsProtocolEventReceiver("Network.loadingFailed").DevToolsProtocolEventReceived += (_, e) => Console.WriteLine("COMPONENT_NETWORK_FAILED " + e.ParameterObjectAsJson);
            await core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
            bool failed = false;
            var errors = new List<string>();
            core.ProcessFailed += (_, e) => { failed = true; Console.WriteLine("COMPONENT_PROCESS_FAILED " + e.ProcessFailedKind); };
            core.WebMessageReceived += (_, e) =>
            {
                using var message = JsonDocument.Parse(e.WebMessageAsJson);
                if (message.RootElement.TryGetProperty("type", out var type) && type.GetString() == "fixture-error")
                { errors.Add(e.WebMessageAsJson); Console.WriteLine("COMPONENT_ERROR " + e.WebMessageAsJson); }
            };
            var injector = new ScriptInjector(root, Path.Combine(work, "runtime"), Path.Combine(work, "plugins"));
            await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                window.addEventListener('error', e => chrome.webview.postMessage({type:'fixture-error',kind:'error',message:e.message,stack:e.error?.stack}));
                window.addEventListener('unhandledrejection', e => chrome.webview.postMessage({type:'fixture-error',kind:'rejection',message:String(e.reason),stack:e.reason?.stack}));
                """);
            string bootstrap = injector.BuildBootstrapScript(1, scenario.Id)
                .Replace("let automaticUpdatesEnabled = true", "let automaticUpdatesEnabled = false");
            if (reproduce) bootstrap = bootstrap.Replace(RuntimeFrameCoordinatorScript.Install, "");
            await core.AddScriptToExecuteOnDocumentCreatedAsync(bootstrap);
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += (_, e) =>
            {
                var uri = new Uri(e.Request.Uri);
                Stream? stream = null;
                string mime = "text/html; charset=utf-8";
                if (uri == scenario.Portal && nested)
                    stream = new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><meta charset='utf-8'><iframe src='https://web.sanguosha.com/fixture-middle.html' width='960' height='540'></iframe>"));
                else if (uri.AbsoluteUri == "https://web.sanguosha.com/fixture-middle.html")
                    stream = new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><meta charset='utf-8'><iframe src='" + scenario.Game.AbsoluteUri + "' width='960' height='540'></iframe>"));
                else if (uri == scenario.Game)
                {
                    stream = new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><html><head><meta charset='utf-8'></head><body><script>" + engine + "</script><script>Laya.init(960,540,Laya.WebGL);</script></body></html>"));
                }
                if (stream != null) streams.Add(stream);
                if (uri.AbsolutePath.EndsWith(".js", StringComparison.Ordinal) || uri.AbsolutePath.EndsWith(".html", StringComparison.Ordinal))
                    Console.WriteLine("COMPONENT_FIXTURE_REQUEST " + JsonSerializer.Serialize(new {uri.Host,uri.AbsolutePath,status=stream == null ? 403 : 200}));
                e.Response = env.CreateWebResourceResponse(stream, stream == null ? 403 : 200, stream == null ? "Blocked" : "OK", "Content-Type: " + mime);
            };
            var gameFrame = new TaskCompletionSource<CoreWebView2Frame>();
            void Attach(CoreWebView2Frame frame)
            {
                frame.FrameCreated += (_, e) => Attach(e.Frame);
                frame.DOMContentLoaded += async (_, _) =>
                {
                    try { if (await frame.ExecuteScriptAsync(GameDocumentScript.Ready) == "true") gameFrame.TrySetResult(frame); }
                    catch (Exception ex) { gameFrame.TrySetException(ex); }
                };
                frame.WebMessageReceived += (_, e) =>
                {
                    using var message = JsonDocument.Parse(e.WebMessageAsJson);
                    if (message.RootElement.TryGetProperty("type", out var type) && type.GetString() == "fixture-error")
                    { errors.Add(e.WebMessageAsJson); Console.WriteLine("COMPONENT_FRAME_ERROR " + e.WebMessageAsJson); }
                };
            }
            core.FrameCreated += (_, e) => Attach(e.Frame);
            var loaded = new TaskCompletionSource<bool>();
            core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
            CoreWebView2Frame? current = null;
            Task<string> Execute(string script) => current == null ? core.ExecuteScriptAsync(script) : current.ExecuteScriptAsync(script);
            string enhancement = injector.BuildGameEnhancementsScript(1, scenario.Id, []);
            async Task Load(bool reload)
            {
                loaded = new(); gameFrame = new(); current = null;
                if (reload) core.Reload(); else core.Navigate((nested ? scenario.Portal : scenario.Game).AbsoluteUri);
                if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new InvalidOperationException("Fixture navigation failed.");
                if (nested) current = await gameFrame.Task.WaitAsync(TimeSpan.FromSeconds(20));
                if (await Execute(GameDocumentScript.Ready) != "true") throw new InvalidOperationException("Game fixture is not ready.");
                if (await Execute("window.__JND_IS_GAME_DOCUMENT?.()") != "true") throw new InvalidOperationException("Bootstrap rejected the channel game route.");
                await Execute("window.__JND_REPORT_TOKEN='isolated-components';");
                string injection = await Execute(enhancement);
                Console.WriteLine("COMPONENT_INJECTION " + injection);
                if (!injection.Contains("\"ok\":true", StringComparison.Ordinal)) throw new InvalidOperationException("Payload injection failed.");
                await Task.Delay(1500);
            }
            const string inspect = """
                (()=>({runtime:window.__JND?.VERSION,initDot:typeof window.__JND?.initDot,mounted:window.__JND?.__dotMounted,
                    dot:!!document.getElementById('jnd-dot'),panel:!!document.getElementById('jnd-panel'),
                    display:document.getElementById('jnd-dot')&&getComputedStyle(document.getElementById('jnd-dot')).display,
                    panelOpen:document.getElementById('jnd-panel')?.classList.contains('open'),
                    panelDisplay:document.getElementById('jnd-panel')&&getComputedStyle(document.getElementById('jnd-panel')).display,
                    panelBounds:document.getElementById('jnd-panel')?.getBoundingClientRect().toJSON(),
                    plugins:window.__JND?.plugins?.list?.().map(x=>({id:x.id,state:x.state,error:x.error,installed:x.installed})),
                    stargazers:document.querySelectorAll('#jnd-stargazer').length}))()
                """;
            await Load(false);
            string initial = await Execute(inspect);
            Console.WriteLine("COMPONENT_INITIAL " + initial);
            using (var parsed = JsonDocument.Parse(initial))
            {
                bool visible = parsed.RootElement.GetProperty("panelDisplay").GetString() != "none";
                if (reproduce && nested && !visible) { Console.WriteLine("COMPONENT_REGRESSION_REPRODUCED parent-without-runtime"); return; }
                if (!visible) throw new InvalidOperationException("Runtime panel remained hidden in game document.");
            }
            if (nested && await core.ExecuteScriptAsync("!!window.__JND?.initDot") != "false") throw new InvalidOperationException("Channel shell started duplicate runtime.");
            await Execute("document.querySelector('#jnd-panel .jnd-panel-collapse').click()");
            if (await Execute("document.getElementById('jnd-panel').classList.contains('open')") != "true") throw new InvalidOperationException("Panel cannot open through its actual entry.");
            Console.WriteLine("COMPONENT_INSTALL " + await Execute("window.__JND.plugins.install('stargazer')"));
            await Load(true);
            for (int i = 0; i < 40 && await Execute("document.querySelectorAll('#jnd-stargazer').length") == "0"; i++) await Task.Delay(100);
            Console.WriteLine("COMPONENT_INSTALLED " + await Execute(inspect));
            if (await Execute("document.querySelectorAll('#jnd-stargazer').length") != "1") throw new InvalidOperationException("Stargazer launcher is missing or duplicated.");
            Console.WriteLine("COMPONENT_REINJECTION " + await Execute(enhancement));
            if (await Execute("document.querySelectorAll('#jnd-stargazer').length") != "1") throw new InvalidOperationException("Reinjection duplicated Stargazer.");
            Console.WriteLine("COMPONENT_FINAL " + await Execute(inspect));
            if (failed || errors.Count != 0) throw new InvalidOperationException("Unexpected native or script errors.");
            Console.WriteLine("COMPONENT_RESULT " + JsonSerializer.Serialize(new {ok=true,nested,channel=scenario.Id,portal=scenario.Portal.Host,game=scenario.Game.AbsoluteUri,runtime=env.BrowserVersionString,panelOpened=true,stargazerCount=1,reload=true,reinjection=true}));
        }
        finally
        {
            controller?.Close();
            foreach (var stream in streams) stream.Dispose();
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }
}
