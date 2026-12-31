using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

// A message-only HWND never appears, activates, or changes the user's desktop.
// All browser data and fixture assets belong to this disposable smoke session.
internal static class BackgroundMediaSmoke
{
    internal static void RunHidden(string[] args)
    {
        var host = new NativeWindow();
        host.CreateHandle(new CreateParams { Caption = "JND background media smoke", Parent = new IntPtr(-3) });
        using var context = new ApplicationContext();
        EventHandler? start = null;
        start = async (_, _) =>
        {
            Application.Idle -= start;
            try { await Run(host.Handle, args).WaitAsync(TimeSpan.FromSeconds(90)); }
            catch (Exception ex) { Console.WriteLine("BACKGROUND_SMOKE_FAILED " + ex); Environment.ExitCode = 1; }
            finally { context.ExitThread(); }
        };
        Application.Idle += start;
        try { Application.Run(context); }
        finally { host.DestroyHandle(); }
    }

    private static async Task Run(IntPtr handle, string[] args)
    {
        string root = Path.GetFullPath(args[0]);
        bool nested = args.Contains("--nested");
        var scenario = ChannelSmokeScenario.Resolve(args);
        bool virtualMedia = !args.Contains("--legacy-resource-transport");
        string? runtime = args.FirstOrDefault(x => x.StartsWith("--runtime=", StringComparison.Ordinal))?[10..];
        if (runtime != null) runtime = Path.GetFullPath(runtime);
        string fixtures = Path.Combine(root, "src-csharp/Jinnangdai.WebViewSmoke/Fixtures/LegacyMedia");
        string fixture = args.FirstOrDefault(x => x.StartsWith("--fixture=", StringComparison.Ordinal))?[10..]
            ?? Path.Combine(fixtures, "media-integration.html");
        bool useV30 = !args.Contains("--legacy-background-contract") && !args.Any(x => x.StartsWith("--fixture=", StringComparison.Ordinal));
        string work = Path.Combine(Path.GetTempPath(), "jnd-hidden-background-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        HiddenSmokeData.Configure(work);
        var streams = new List<Stream>();
        var imports = new List<BackgroundMediaImport>();
        using var responses = new ResponseStreamRegistry();
        var media = new BackgroundMediaStore(Path.Combine(work, "media"));
        string source = Path.Combine(work, "probe.png");
        using (var png = new Bitmap(64, 36))
        {
            using (var g = Graphics.FromImage(png)) g.Clear(Color.Lime);
            png.Save(source, System.Drawing.Imaging.ImageFormat.Png);
        }
        using var imported = await media.ImportAsync(source, (input, staging, _) =>
        {
            File.Copy(input, Path.Combine(staging, "display.png"));
            File.Copy(input, Path.Combine(staging, "poster.png"));
            return Task.FromResult(new BackgroundMediaInfo("image", "image/png", 64, 36));
        });
        await using var publisher = new BackgroundMediaPublisher(media);
        var publications = new List<BackgroundMediaPublication>();
        BackgroundMediaPublication? publication = null;
        var asset = imported.Asset;
        long revision = 1;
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
            if (virtualMedia)
            {
                publication = await publisher.PublishAsync(new string('a',32), asset.Id);
                publications.Add(publication);
                core.SetVirtualHostNameToFolderMapping(publisher.Host,publisher.Folder,CoreWebView2HostResourceAccessKind.Allow);
            }
            core.GetDevToolsProtocolEventReceiver("Network.loadingFailed").DevToolsProtocolEventReceived += (_, e) => Console.WriteLine("BACKGROUND_NETWORK_FAILED " + e.ParameterObjectAsJson);
            core.GetDevToolsProtocolEventReceiver("Log.entryAdded").DevToolsProtocolEventReceived += (_, e) => Console.WriteLine("BACKGROUND_BROWSER_LOG " + e.ParameterObjectAsJson);
            await core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
            await core.CallDevToolsProtocolMethodAsync("Log.enable", "{}");
            core.GetDevToolsProtocolEventReceiver("Network.responseReceived").DevToolsProtocolEventReceived += (_, e) =>
            {
                using var info = JsonDocument.Parse(e.ParameterObjectAsJson);
                var response = info.RootElement.GetProperty("response");
                if (Uri.TryCreate(response.GetProperty("url").GetString(), UriKind.Absolute, out var uri) && uri.Host == publisher.Host)
                    Console.WriteLine("BACKGROUND_NATIVE_RESPONSE " + JsonSerializer.Serialize(new {uri.AbsolutePath,status=response.GetProperty("status").GetDouble()}));
            };
            core.GetDevToolsProtocolEventReceiver("Target.attachedToTarget").DevToolsProtocolEventReceived += async (_, e) =>
            {
                try
                {
                    using var info = JsonDocument.Parse(e.ParameterObjectAsJson);
                    string session = info.RootElement.GetProperty("sessionId").GetString()!;
                    await core.CallDevToolsProtocolMethodForSessionAsync(session, "Network.enable", "{}");
                    await core.CallDevToolsProtocolMethodForSessionAsync(session, "Log.enable", "{}");
                    await core.CallDevToolsProtocolMethodForSessionAsync(session, "Target.setAutoAttach", "{\"autoAttach\":true,\"waitForDebuggerOnStart\":false,\"flatten\":true}");
                }
                catch (Exception ex) { Console.WriteLine("BACKGROUND_TRACE_FAILED " + ex.Message); }
            };
            await core.CallDevToolsProtocolMethodAsync("Target.setAutoAttach", "{\"autoAttach\":true,\"waitForDebuggerOnStart\":false,\"flatten\":true}");
            var injector = new ScriptInjector(root, Path.Combine(work, "runtime"), Path.Combine(work, "plugins"));
            string? enhancements = null;
            if (useV30)
            {
                var snapshot = injector.CaptureComponents();
                using var releaseLock = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "csharp-components.lock.json")));
                var lockedRuntime = releaseLock.RootElement.GetProperty("components").EnumerateArray()
                    .Single(entry => entry.GetProperty("component").GetString() == "jinnangdai");
                if (snapshot.RuntimeVersion != lockedRuntime.GetProperty("version").GetString() ||
                    !snapshot.RuntimeHash.Equals(lockedRuntime.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Background smoke requires the locked bundled runtime.");
                string bridge = BackgroundBridgeScript.Install;
                enhancements = injector.BuildGameEnhancementsScript(1, scenario.Id, [], snapshot: snapshot)
                    .Replace(bridge, "window.__SMOKE_ATTACH_ROOM();\n" + bridge, StringComparison.Ordinal);
                await core.AddScriptToExecuteOnDocumentCreatedAsync("window.__SMOKE_V30_MEDIA=true;");
            }
            await core.AddScriptToExecuteOnDocumentCreatedAsync(injector.BuildBootstrapScript(1, scenario.Id)
                .Replace("let automaticUpdatesEnabled = true", "let automaticUpdatesEnabled = false"));
            CoreWebView2Frame? target = null;
            void Post(string json) { if (target == null) core.PostWebMessageAsJson(json); else target.PostWebMessageAsJson(json); }
            await core.AddScriptToExecuteOnDocumentCreatedAsync("window.__SMOKE_ASSET_ID=" + JsonSerializer.Serialize(imported.Asset.Id) + ";");
            var result = new TaskCompletionSource<string>();
            core.ProcessFailed += (_, e) => result.TrySetException(new InvalidOperationException("Unexpected native failure: " + e.ProcessFailedKind));
            void SendConfiguration() => Post(JsonSerializer.Serialize(new {
                type = "jnd-background-config", documentToken = new string('a', 32), revision,
                enabled = true, visible = true,
                choice = new { kind = "custom", staticItemId = 0, useDynamic = true, formIndex = 0 },
                asset = new { id = asset.Id, kind = asset.Media.Kind, contentType = asset.Media.ContentType, width = asset.Media.Width, height = asset.Media.Height,
                    url = virtualMedia ? publication!.MediaUrl : $"https://{BackgroundMediaStore.Host}/{new string('a',32)}/{asset.Id}/media",
                    poster = virtualMedia ? publication!.PosterUrl : $"https://{BackgroundMediaStore.Host}/{new string('a',32)}/{asset.Id}/poster" }
            }));
            async Task Receive(string json)
            {
                try
                {
                using var message = JsonDocument.Parse(json);
                if (message.RootElement.TryGetProperty("ok", out _)) result.TrySetResult(json);
                else if (message.RootElement.TryGetProperty("type", out var type) && type.GetString() == "fixture-config")
                    SendConfiguration();
                else if (type.GetString() == "fixture-video")
                {
                    byte[] video = Convert.FromBase64String(message.RootElement.GetProperty("base64").GetString()!);
                    if (video.Length > 500_000) throw new InvalidDataException("Synthetic video exceeds fixture budget.");
                    string videoSource = Path.Combine(work, "probe.webm");
                    await File.WriteAllBytesAsync(videoSource, video);
                    var videoImport = await media.ImportAsync(videoSource, (input, staging, _) => {
                        File.Copy(source, Path.Combine(staging, "poster.png"));
                        return Task.FromResult(new BackgroundMediaInfo("video", "video/webm", 64, 36, 2));
                    });
                    imports.Add(videoImport); asset = videoImport.Asset; revision++;
                    if (virtualMedia)
                    {
                        publication = await publisher.PublishAsync(new string('a',32), asset.Id);
                        publications.Add(publication);
                    }
                    SendConfiguration();
                }
                else if (type.GetString() == "fixture-capture")
                {
                    string label = message.RootElement.GetProperty("label").GetString() == "video" ? "video" : "image";
                    string capture = Path.Combine(work, $"media-{scenario.Id}-{(nested ? "nested" : "top")}-{(runtime == null ? "current" : "stable")}-{label}-hidden.png");
                    await using (var output = File.Create(capture)) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    using var bitmap = new Bitmap(capture);
                    var pixel = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2);
                    Console.WriteLine("BACKGROUND_CAPTURE " + JsonSerializer.Serialize(new { label, pixel.R, pixel.G, pixel.B }));
                    Post(JsonSerializer.Serialize(new { type="fixture-captured", label, r=pixel.R,g=pixel.G,b=pixel.B }));
                }
                else Console.WriteLine("BACKGROUND_STATE " + json);
                }
                catch (Exception ex) { result.TrySetException(ex); }
            }
            core.WebMessageReceived += async (_, e) => await Receive(e.WebMessageAsJson);
            void Attach(CoreWebView2Frame frame)
            {
                frame.FrameCreated += (_, e) => Attach(e.Frame);
                frame.WebMessageReceived += async (_, message) =>
                {
                    if (!Uri.TryCreate(message.Source, UriKind.Absolute, out var sourceUri) || sourceUri != scenario.Game) return;
                    target = frame;
                    await Receive(message.WebMessageAsJson);
                };
            }
            core.FrameCreated += (_, e) => Attach(e.Frame);
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += (_, e) =>
            {
                var uri = new Uri(e.Request.Uri);
                if (uri.Host == publisher.Host) return;
                Stream? stream = null;
                int status = 200;
                string headers = "Content-Type: text/html";
                if (uri == scenario.Portal && nested)
                    stream = new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><style>html,body{margin:0}iframe{border:0}</style><iframe src='https://web.sanguosha.com/fixture-middle.html' width='960' height='540'></iframe>"));
                else if (uri.AbsoluteUri == "https://web.sanguosha.com/fixture-middle.html")
                    stream = new MemoryStream(Encoding.UTF8.GetBytes("<!doctype html><style>html,body{margin:0}iframe{border:0}</style><iframe src='" + scenario.Game.AbsoluteUri + "' width='960' height='540'></iframe>"));
                else if (uri == scenario.Game)
                {
                        string html = File.ReadAllText(fixture);
                        html = System.Text.RegularExpressions.Regex.Replace(html, "<script src=\"/([^\"]+)\"></script>", match =>
                        {
                            string name = match.Groups[1].Value;
                            string code = name switch
                            {
                                "engine-scene.js" when useV30 => "",
                                "background.js" when useV30 => enhancements!,
                                "background.js" => BackgroundBridgeScript.Install,
                                _ => File.ReadAllText(Path.Combine(fixtures, Path.GetFileName(name)))
                            };
                            return "<script>" + code.Replace("</script", "<\\/script", StringComparison.OrdinalIgnoreCase) + "</script>";
                        });
                        html = html.Replace("Laya.init(960,540,Laya.WebGL);", "Laya.init(960,540,Laya.WebGL);if(!window.__JND_IS_GAME_DOCUMENT?.())throw Error('Bootstrap rejected channel game route');");
                        if (args.Contains("--trace-images")) html = html.Replace("const states=[],responses=[];", """
                            const states=[],responses=[];
                            const trace=x=>chrome.webview.postMessage({type:'fixture-trace',...x});
                            const skin=Object.getOwnPropertyDescriptor(Laya.Image.prototype,'skin');
                            Object.defineProperty(Laya.Image.prototype,'skin',{...skin,set(value){
                                trace({skin:value,formatted:Laya.URL.formatURL(value)});
                                try{skin.set.call(this,value);}catch(e){trace({error:e.message,stack:e.stack});throw e;}
                            }});
                            const src=Object.getOwnPropertyDescriptor(HTMLImageElement.prototype,'src');
                            Object.defineProperty(HTMLImageElement.prototype,'src',{...src,set(value){trace({src:value});src.set.call(this,value);}});
                            Laya.loader.on('error',null,e=>trace({loaderError:String(e)}));
                            """);
                        stream = new MemoryStream(Encoding.UTF8.GetBytes(html));
                }
                else if (uri.Host == BackgroundMediaStore.Host)
                {
                    string? origin = null, range = null;
                    try { origin = e.Request.Headers.GetHeader("Origin"); } catch { }
                    try { range = e.Request.Headers.GetHeader("Range"); } catch { }
                    var response = BackgroundMediaResponse.Open(media, e.Request.Uri, e.Request.Method, range,
                        token => token == new string('a', 32) && BackgroundMediaAccess.AllowsOrigin(scenario.Game.AbsoluteUri, origin), origin);
                    stream = response.Content == null ? null : responses.Track(response.Content);
                    status = response.Status; headers = response.Headers;
                    Console.WriteLine("BACKGROUND_REQUEST " + JsonSerializer.Serialize(new { path = uri.AbsolutePath, origin, context = e.ResourceContext.ToString(), status }));
                }
                else status = 403; // No production account, game or external network.
                if (stream != null) streams.Add(stream);
                e.Response = env.CreateWebResourceResponse(stream, status, status == 200 ? "OK" : "Denied", headers);
            };
            core.Navigate((nested ? scenario.Portal : scenario.Game).AbsoluteUri);
            string value = await result.Task.WaitAsync(TimeSpan.FromSeconds(60));
            Console.WriteLine("BACKGROUND_RESULT " + value);
            using var parsed = JsonDocument.Parse(value);
            if (!parsed.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) throw new InvalidOperationException(value);
            Console.WriteLine("BACKGROUND_RUNTIME " + env.BrowserVersionString);
            Console.WriteLine("BACKGROUND_CHANNEL " + JsonSerializer.Serialize(new {channel=scenario.Id,portal=scenario.Portal.Host,game=scenario.Game.AbsoluteUri,nested}));
        }
        finally
        {
            controller?.Close();
            foreach (var stream in streams) stream.Dispose();
            responses.Clear();
            foreach (var lease in imports) lease.Dispose();
            imported.Dispose();
            foreach (var lease in publications) lease.Dispose();
            await publisher.DisposeAsync();
            // Chromium can hold profile handles briefly after controller close.
            // Keep the isolated directory on a cleanup race instead of touching user data.
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }
}
