using System.IO.Compression;
using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Caching;
using Microsoft.Web.WebView2.Core;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Storage;

internal static class LobbyBackgroundSmoke
{
    internal static async Task Run(CoreWebView2 core, string work, string[] args)
    {
        string site = Path.Combine(work, "lobby"); Directory.CreateDirectory(site);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var zip = new ZipArchive(new MemoryStream(await http.GetByteArrayAsync("https://web.sanguosha.com/10/pc/libs/min/laya.sgs")));
        using (var reader = new StreamReader(zip.GetEntry("laya.core.min.js")!.Open()))
            await File.WriteAllTextAsync(Path.Combine(site, "laya.js"), await reader.ReadToEndAsync());
        using (var reader = new StreamReader(zip.GetEntry("laya.ui.min.js")!.Open()))
            await File.WriteAllTextAsync(Path.Combine(site, "laya-ui.js"), await reader.ReadToEndAsync());
        using (var bitmap = new System.Drawing.Bitmap(1600, 900))
        {
            using var drawing = System.Drawing.Graphics.FromImage(bitmap);
            drawing.Clear(System.Drawing.Color.DarkSlateBlue);
            drawing.FillRectangle(System.Drawing.Brushes.Teal, 200, 100, 1200, 700);
            bitmap.Save(Path.Combine(site, "background.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        await File.WriteAllTextAsync(Path.Combine(site, "index.html"), Fixture);
        core.SetVirtualHostNameToFolderMapping("lobby-fixture.invalid", site, CoreWebView2HostResourceAccessKind.Allow);
        var loaded = new TaskCompletionSource<bool>();
        void Completed(object? sender, CoreWebView2NavigationCompletedEventArgs args) => loaded.TrySetResult(args.IsSuccess);
        core.NavigationCompleted += Completed;
        try { core.Navigate("https://lobby-fixture.invalid/index.html" + (args.Contains("--webgl1") ? "?webgl1" : "")); if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new Exception("Lobby fixture navigation failed"); }
        finally { core.NavigationCompleted -= Completed; }
        string renderer = await core.ExecuteScriptAsync("Laya.LayaGL.instance.getParameter(Laya.LayaGL.instance.VERSION)");
        if (args.Contains("--webgl1") && !renderer.Contains("WebGL 1.0")) throw new Exception("WebGL1 mode was not applied: " + renderer);
        Console.WriteLine("LOBBY_RENDERER " + renderer);
        await core.ExecuteScriptAsync(LobbyBackgroundBridgeScript.Install);
        long revision = 0;
        string lastState = "";
        var recorded = new TaskCompletionSource<string>();
        void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            using var message = JsonDocument.Parse(args.WebMessageAsJson);
            var value = message.RootElement;
            if (value.TryGetProperty("type", out var type) && type.GetString() == "fixture-video") recorded.TrySetResult(value.GetProperty("data").GetString()!);
            else if (type.GetString() == "jnd-lobby-background-state") lastState = value.GetProperty("state").GetString() ?? "";
        }
        core.WebMessageReceived += Receive;
        void Send(bool enabled = true, string kind = "image", string url = "background.png", bool visible = true) => core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "jnd-lobby-background-config", documentToken = new string('a', 32), revision = ++revision, enabled, visible,
            asset = new { id = url, kind, width = 1600, height = 900, contentType = kind == "video" ? "video/mp4" : "image/png",
                url = "https://lobby-fixture.invalid/" + url, poster = "https://lobby-fixture.invalid/background.png" }
        }));
        async Task<JsonElement> Evaluate(string script) => JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(script));
        async Task Wait(string script)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!(await Evaluate(script)).GetBoolean())
            {
                if (watch.Elapsed.TotalSeconds > 8) throw new Exception("Lobby engine assertion timed out: " + script + " " + await core.ExecuteScriptAsync("({errors:fixture.errors,state:__JND_LOBBY_BACKGROUND.getDiagnostics()})"));
                await Task.Delay(50);
            }
        }
        foreach (string scene in new[] { "ModeScene", "YJModeScene", "HallScene" })
        {
            await core.ExecuteScriptAsync("fixture.scene.SceneName=" + JsonSerializer.Serialize(scene)); Send();
            await Wait("!!fixture.layer() && !fixture.base.visible");
            if (!(await Evaluate("!window.__JND && fixture.layer().mouseEnabled === false && fixture.layer().mouseThrough === true")).GetBoolean()) throw new Exception("Lobby background requires plugin or intercepts mouse");
            int clicks = (await Evaluate("fixture.clicks")).GetInt32();
            var point = await Evaluate("fixture.buttonPoint()");
            foreach (string type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type,
                    x = point.GetProperty("x").GetDouble(), y = point.GetProperty("y").GetDouble(), button = type == "mouseMoved" ? "none" : "left", buttons = type == "mousePressed" ? 1 : 0, clickCount = 1 }));
            await Wait("fixture.clicks === " + (clicks + 1));
            await core.ExecuteScriptAsync("fixture.scene.size(1200,1000);dispatchEvent(new Event('resize'))");
            await Wait("fixture.layer().width === 1200 && fixture.layer().height === 1000");
            await core.ExecuteScriptAsync("fixture.startTransitions()");
            await Wait("fixture.transitionDone");
            var frames = await Evaluate("({drawn:fixture.auditFrames,original:fixture.originalFrames,missing:fixture.missingFrames})");
            if (frames.GetProperty("drawn").GetInt32() < 70 || frames.GetProperty("original").GetInt32() != 0 || frames.GetProperty("missing").GetInt32() != 0)
                throw new Exception("Lobby transition exposed original/empty frames: " + frames);
            Console.WriteLine("LOBBY_FIRST_FRAME_OK " + scene + " " + frames + "; hidden/return/animate/callLater-reset/scene-destroy-recreate; texture retained");
            Send(url: "missing.png"); await Task.Delay(400);
            if (!(await Evaluate("!!fixture.layer() && !fixture.base.visible")).GetBoolean()) throw new Exception("Missing image replaced the existing layer");
            await core.ExecuteScriptAsync("fixture.scene.SceneName='TableGameScene'"); await Wait("!fixture.layer() && fixture.base.visible");
            await core.ExecuteScriptAsync("fixture.scene.size(1600,900)");
            Console.WriteLine("LOBBY_ENGINE_OK " + scene + " image/mouse/resize/failure/scene-exit; no plugins");
        }
        await core.ExecuteScriptAsync("fixture.recordVideo()");
        byte[] video = Convert.FromBase64String(await recorded.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        if (video.Length < 128) throw new Exception("Video fixture contains no encoded frames");
        await File.WriteAllBytesAsync(Path.Combine(site, "recorded.webm"), video);
        await core.ExecuteScriptAsync("fixture.scene.SceneName='ModeScene'");
        var mediaStore = new BackgroundMediaStore(Path.Combine(work, "imported-media"));
        var responses = new List<BackgroundMediaResponse>();
        string document = new string('a', 32);
        int mediaRequests = 0, rangeRequests = 0;
        core.AddWebResourceRequestedFilter("https://" + BackgroundMediaStore.Host + "/*", CoreWebView2WebResourceContext.All);
        void MediaRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            mediaRequests++;
            string? range = e.Request.Headers.Contains("Range") ? e.Request.Headers.GetHeader("Range") : null;
            if (range != null) rangeRequests++;
            string? origin = e.Request.Headers.Contains("Origin") ? e.Request.Headers.GetHeader("Origin") : null;
            var response = BackgroundMediaResponse.Open(mediaStore, e.Request.Uri, e.Request.Method, range, key => key == document, origin);
            responses.Add(response);
            e.Response = core.Environment.CreateWebResourceResponse(response.Content, response.Status, response.Reason, response.Headers);
        }
        core.WebResourceRequested += MediaRequested;
        var composition = new MediaComposition();
        composition.Clips.Add(await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(Path.Combine(site, "recorded.webm"))));
        var mp4 = await (await StorageFolder.GetFolderFromPathAsync(site)).CreateFileAsync("recorded.mp4", CreationCollisionOption.ReplaceExisting);
        var encoding = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        var result = await composition.RenderToFileAsync(mp4, MediaTrimmingPreference.Precise, encoding);
        composition.Clips.Clear();
        if (result != Windows.Media.Transcoding.TranscodeFailureReason.None) throw new Exception("MP4 fixture encoding failed: " + result);
        foreach (string fileName in new[] { "recorded.webm", "recorded.mp4" })
        {
            using var imported = await mediaStore.ImportAsync(Path.Combine(site, fileName), (_, staging, _) =>
            {
                File.Copy(Path.Combine(site, "background.png"), Path.Combine(staging, "poster.png"));
                return Task.FromResult(new BackgroundMediaInfo("video", fileName.EndsWith(".mp4") ? "video/mp4" : "video/webm", 854, 480, 2));
            });
            void Play(bool visible = true) => core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-lobby-background-config", documentToken = document,
                revision = ++revision, enabled = true, visible, asset = new { id = imported.Asset.Id, kind = "video", width = 854, height = 480,
                    contentType = imported.Asset.Media.ContentType, url = $"https://{BackgroundMediaStore.Host}/{document}/{imported.Asset.Id}/media", poster = "https://lobby-fixture.invalid/background.png" } }));
            lastState = ""; Play();
            var playing = System.Diagnostics.Stopwatch.StartNew();
            while (lastState != "大厅动态背景")
            {
                if (playing.Elapsed.TotalSeconds > 12) throw new Exception("Real lobby video did not present a texture: " + fileName + " " + lastState + " " + await core.ExecuteScriptAsync("({errors:fixture.errors,state:__JND_LOBBY_BACKGROUND.getDiagnostics()})"));
                await Task.Delay(50);
            }
            await Wait("fixture.layer().numChildren === 2 && !fixture.layer().getChildAt(0).visible");
            var colors = new HashSet<int>();
            for (int i = 0; i < 8; i++)
            {
                using var stream = new MemoryStream(); await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
                stream.Position = 0; using var bitmap = new System.Drawing.Bitmap(stream);
                var pixel = bitmap.GetPixel(bitmap.Width / 5, bitmap.Height / 5);
                if (pixel.R + pixel.G + pixel.B < 80 || pixel.B > Math.Max(pixel.R, pixel.G) + 15)
                {
                    await File.WriteAllBytesAsync(Path.Combine(work, "video-failed.png"), stream.ToArray());
                    throw new Exception("Video rendered black or retained the poster: " + fileName + " " + pixel + " " + await core.ExecuteScriptAsync("(()=>{const s=fixture.layer().getChildAt(1),v=s.videoElement,c=document.createElement('canvas');c.width=v.videoWidth;c.height=v.videoHeight;const x=c.getContext('2d');x.drawImage(v,0,0);return{video:[v.videoWidth,v.videoHeight,v.width,v.height,v.currentTime,v.readyState,v.paused],raw:[...x.getImageData(c.width/5,c.height/5,1,1).data],glError:Laya.LayaGL.instance.getError(),sprite:[s.width,s.height,s.visible],errors:fixture.errors};})()"));
                }
                colors.Add(pixel.ToArgb());
                if (i == 4) await File.WriteAllBytesAsync(Path.Combine(work, "lobby-video-" + fileName + ".png"), stream.ToArray());
                await Task.Delay(110);
            }
            if (colors.Count < 2) throw new Exception("Video frames did not change: " + fileName);
            Play(false); await Wait("fixture.layer().getChildAt(1).videoElement.paused");
            Play(); await Wait("!fixture.layer().getChildAt(1).videoElement.paused");
            Console.WriteLine("LOBBY_VIDEO_PIXELS_OK " + fileName + " distinct=" + colors.Count + "; nonblack/moving; authorized C# media/range/CORS; pause/resume; screenshot=" + Path.Combine(work, "lobby-video-" + fileName + ".png"));
        }
        Console.WriteLine("LOBBY_MEDIA_REQUESTS " + mediaRequests + "; ranged=" + rangeRequests);
        await core.ExecuteScriptAsync("fixture.scene.SceneName='ModeScene'"); Send(kind: "video", url: "missing.mp4");
        await Wait("!!fixture.layer() && fixture.layer().numChildren === 1");
        await Task.Delay(500);
        if (!(await Evaluate("fixture.layer().getChildAt(0).visible")).GetBoolean()) throw new Exception("Video failure did not retain poster");
        using (var file = File.Create(Path.Combine(work, "lobby-background.png"))) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
        Console.WriteLine("LOBBY_SCREENSHOT " + Path.Combine(work, "lobby-background.png"));
        Send(false); await Wait("!fixture.layer() && fixture.base.visible");
        await core.ExecuteScriptAsync("__JND_LOBBY_BACKGROUND.dispose()");
        core.WebResourceRequested -= MediaRequested;
        foreach (var response in responses) response.Dispose();
        core.WebMessageReceived -= Receive;
        Console.WriteLine("LOBBY_BACKGROUND_PASSED real Laya image/click/resize/first-visible-frame transitions/video fallback/dispose; no authenticated game");
    }

    private const string Fixture = """
        <!doctype html><html><head><meta charset="utf-8"><style>html,body{margin:0;overflow:hidden;width:100%;height:100%;background:#222}</style></head>
        <body><script src="/laya.js"></script><script src="/laya-ui.js"></script><script>
        window.__JND_REPORT_TOKEN='a'.repeat(32);
        if(location.search.includes('webgl1'))Config.useWebGL2=false;
        Laya.init(1600,900);Laya.stage.scaleMode='showall';
        let scene,base,button;
        window.fixture={get scene(){return scene},get base(){return base},get button(){return button},clicks:0,errors:[],layer:()=>scene.getChildByName('jnd-host-lobby-background')};
        fixture.newScene=(name='ModeScene')=>{
            scene=new Laya.Sprite();scene.size(1600,900);scene.SceneName=name;scene.initialized=true;Laya.stage.addChild(scene);
            base=new Laya.Sprite();base.size(1600,900);base.graphics.drawRect(0,0,1600,900,'#555555');scene.addChild(base);scene.modeSceneAnimateView=base;
            button=new Laya.Sprite();button.size(260,100);button.pos(670,400);button.graphics.drawRect(0,0,260,100,'#ffe284');button.mouseEnabled=true;scene.addChild(button);scene.topBar=button;
            button.on('click',button,()=>fixture.clicks++);
            const render=scene.render,original=base.render;
            scene.render=function(...args){if(fixture.watch){fixture.auditFrames++;const layer=fixture.layer();if(!layer||!layer.getChildAt(0).source||base.visible)fixture.missingFrames++;}return render.apply(this,args);};
            base.render=function(...args){if(fixture.watch)fixture.originalFrames++;return original.apply(this,args);};
        };fixture.newScene();
        fixture.startTransitions=()=>{
            fixture.watch=true;fixture.transitionDone=false;fixture.auditFrames=fixture.originalFrames=fixture.missingFrames=0;let step=0;
            const name=scene.SceneName;
            const update=()=>{
                if(step===120){Laya.timer.clear(fixture,update);fixture.watch=false;fixture.transitionDone=true;return;}
                const current=step++;
                Laya.timer.callLater(fixture,()=>{
                    if(current===60){scene.destroy(true);fixture.newScene(name);}
                    scene.visible=current%4!==0;scene.inOutStatus=current%4===1?1:0;
                    scene.isInAnimateIn=current%4===1;scene.isInAnimateOut=current%4===0;
                    base.visible=true;scene.size(current%2?1200:1300,1000);
                });
            };Laya.timer.frameLoop(1,fixture,update);
        };
        addEventListener('error',e=>fixture.errors.push(String(e.error?.stack||e.message)));
        fixture.buttonPoint=()=>{const p=button.localToGlobal(new Laya.Point(130,50));Laya.stage.transform.transformPoint(p);const c=document.querySelector('#layaCanvas'),r=c.getBoundingClientRect();return{x:r.left+p.x/c.width*r.width,y:r.top+p.y/c.height*r.height};};
        fixture.recordVideo=()=>{
            const canvas=document.createElement('canvas');canvas.width=854;canvas.height=480;const context=canvas.getContext('2d');
            const stream=canvas.captureStream(0),track=stream.getVideoTracks()[0],recorder=new MediaRecorder(stream,{mimeType:'video/webm;codecs=vp8'}),chunks=[];
            let frame=0,interval=null;
            recorder.ondataavailable=e=>chunks.push(e.data);recorder.onstop=()=>{clearInterval(interval);stream.getTracks().forEach(t=>t.stop());const reader=new FileReader();reader.onload=()=>chrome.webview.postMessage({type:'fixture-video',data:reader.result.split(',')[1]});reader.readAsDataURL(new Blob(chunks,{type:'video/webm'}));};
            const draw=()=>{context.fillStyle=frame%8<4?'#845454':'#546854';context.fillRect(0,0,854,480);context.fillStyle='#ff5555';context.fillRect(frame*17%600,50,200,380);track.requestFrame();if(++frame===36){clearInterval(interval);setTimeout(()=>recorder.stop(),100);}};
            recorder.start();interval=setInterval(draw,40);draw();
        };
        </script></body></html>
        """;
}
