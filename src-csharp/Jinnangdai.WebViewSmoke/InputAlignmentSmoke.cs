using System.IO.Compression;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

// Real game engine and native Chromium focus/text events, with disposable profiles.
// Hostnames are mapped to local fixtures; this never signs into a player account.
internal static class InputAlignmentSmoke
{
    internal static async Task Run(CoreWebView2 core, string root, string work)
    {
        string site = Path.Combine(work, "inputs");
        Directory.CreateDirectory(site);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var zip = new ZipArchive(new MemoryStream(await http.GetByteArrayAsync("https://web.sanguosha.com/10/pc/libs/min/laya.sgs")));
        using (var reader = new StreamReader(zip.GetEntry("laya.core.min.js")!.Open()))
            await File.WriteAllTextAsync(Path.Combine(site, "laya.js"), await reader.ReadToEndAsync());
        string payload = Path.Combine(work, "input-host", "payload");
        Directory.CreateDirectory(payload);
        await File.WriteAllTextAsync(Path.Combine(payload, "jinnangdai.runtime.js"), "window.__inputSmoke=true;");
        await File.WriteAllTextAsync(Path.Combine(payload, "daxiaochao.user.js"), "// Isolated host fallback test.");
        foreach (bool runtime in new[] { true, false })
        foreach (string host in new[] { "web.sanguosha.com", "game.4399iw2.com" })
        {
            var injector = new ScriptInjector(runtime ? root : Path.GetDirectoryName(payload)!,
                Path.Combine(work, "runtime-cache"), Path.Combine(work, "plugins"));
            core.SetVirtualHostNameToFolderMapping(host, site, CoreWebView2HostResourceAccessKind.Allow);
            string directory = host == "web.sanguosha.com" ? "10/pc" : "yxxsgs/pc";
            Directory.CreateDirectory(Path.Combine(site, directory));
            await File.WriteAllTextAsync(Path.Combine(site, directory, "index.html"), Fixture);
            var loaded = new TaskCompletionSource<bool>();
            void Complete(object? s, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
            core.NavigationCompleted += Complete;
            try
            {
                core.Navigate($"https://{host}/{directory}/index.html");
                if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new Exception("Input fixture navigation failed");
            }
            finally { core.NavigationCompleted -= Complete; }
            await Task.Delay(200);
            if (await core.ExecuteScriptAsync("!!window.fixture") != "true") throw new Exception("Input fixture failed: " + await core.ExecuteScriptAsync("window.fixtureError"));
            // Binding must migrate a pre-existing Laya frame callback as well.
            await core.ExecuteScriptAsync("fixture.fields[0].focus=true");
            await core.ExecuteScriptAsync(injector.BuildBootstrapScript(1, "guanfu").Replace("let automaticUpdatesEnabled = true", "let automaticUpdatesEnabled = false"));
            string result = await core.ExecuteScriptAsync(injector.BuildGameEnhancementsScript(1, "guanfu", [], GameViewportMode.Manual));
            if (!result.Contains("\"ok\":true")) throw new Exception("Input enhancement failed: " + result);
            await Task.Delay(1100);
            Console.WriteLine("INPUT_OWNER " + host + " runtime=" + runtime + " " + await core.ExecuteScriptAsync("window.__JND?.getOfficialCanvasInputDiagnostics?.()"));
            foreach (double scale in new[] { 0.25, 0.5, 1.0, 1.5 })
            {
                await core.ExecuteScriptAsync(injector.BuildGameViewportFitScaleScript(scale));
                await Task.Delay(200);
                for (int index = 0; index < 3; index++)
                {
                    await core.ExecuteScriptAsync($"fixture.fields.forEach(f=>f.focus=false);fixture.fields[{index}].text='';");
                    if ((await Evaluate(core, "fixture.loops()")).GetInt32() != 0) throw new Exception("Blur left an editor frame callback alive");
                    var point = await Evaluate(core, $"fixture.center({index})");
                    foreach (string type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
                        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new
                        { type, x = point.GetProperty("x").GetDouble(), y = point.GetProperty("y").GetDouble(),
                            button = type == "mouseMoved" ? "none" : "left", buttons = type == "mousePressed" ? 1 : 0, clickCount = 1 }));
                    await Task.Delay(80);
                    var state = await Evaluate(core, $"fixture.measure({index})");
                    Console.WriteLine($"INPUT_FOCUS {host} runtime={runtime} scale={scale} field={index} {state.GetRawText()}");
                    if (!state.GetProperty("focused").GetBoolean() || state.GetProperty("edgeError").GetDouble() > 2)
                        throw new Exception("Focused input differs from its painted bounds");
                    await core.CallDevToolsProtocolMethodAsync("Input.insertText", "{\"text\":\"对齐Ab12\"}");
                    if (await core.ExecuteScriptAsync($"fixture.fields[{index}].text==='对齐Ab12'") != "true") throw new Exception("Native text entry lost");
                    // A layout/scene change while editing must keep the same focused element/value.
                    await core.ExecuteScriptAsync("fixture.game.x+=13;fixture.game.y+=7;window.dispatchEvent(new Event('resize'));");
                    await Task.Delay(300);
                    state = await Evaluate(core, $"fixture.measure({index})");
                    if (!state.GetProperty("focused").GetBoolean() || state.GetProperty("edgeError").GetDouble() > 2 ||
                        await core.ExecuteScriptAsync($"fixture.fields[{index}].text==='对齐Ab12'") != "true") throw new Exception("Focused input shifted after scene change");
                }
            }
            await core.ExecuteScriptAsync("fixture.fields.forEach(f=>f.focus=false)");
            await core.ExecuteScriptAsync(injector.BuildGameViewportModeScript(GameViewportMode.Disabled));
            await Task.Delay(200);
            await core.ExecuteScriptAsync("fixture.fields[0].focus=true");
            if ((await Evaluate(core, "fixture.measure(0).edgeError")).GetDouble() > 2) throw new Exception("Disabled-fit input alignment failed");
            await core.ExecuteScriptAsync("dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true}));fixture.game.x+=40;");
            await Task.Delay(250);
            if ((await Evaluate(core, "fixture.measure(0).edgeError")).GetDouble() > 2 || (await Evaluate(core, "fixture.loops()")).GetInt32() != 1)
                throw new Exception("Page restore lost focused editor alignment or duplicated its frame loop");
            await core.ExecuteScriptAsync("document.querySelector('#layaContainer').style.left='17px';document.querySelector('#layaContainer').style.top='23px';");
            await Task.Delay(150);
            if ((await Evaluate(core, "fixture.measure(0).edgeError")).GetDouble() > 2) throw new Exception("Input container offset applied twice");
            await core.ExecuteScriptAsync("fixture.oldCanvas=document.querySelector('#layaCanvas');const replacement=fixture.oldCanvas.cloneNode();replacement.style.left='31px';fixture.oldCanvas.replaceWith(replacement);");
            await Task.Delay(150);
            if ((await Evaluate(core, "fixture.measure(0).edgeError")).GetDouble() > 2) throw new Exception("Focused editor retained replaced canvas bounds");
            await core.ExecuteScriptAsync("document.querySelector('#layaCanvas').replaceWith(fixture.oldCanvas);fixture.fields.forEach(f=>f.focus=false)");
            if ((await Evaluate(core, "fixture.loops()")).GetInt32() != 0) throw new Exception("Restored editor frame callback leaked after blur");
            if (await core.ExecuteScriptAsync("fixture.htmlStyle===document.querySelector('#plain').getAttribute('style')") != "true") throw new Exception("Ordinary HTML input modified");
            Console.WriteLine($"INPUT_ALIGNMENT_OK {host} runtime={runtime}");
        }
        Console.WriteLine("INPUT_PROFILE " + work);
    }

    private static async Task<JsonElement> Evaluate(CoreWebView2 core, string code) => JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code));

    private const string Fixture = """
        <!doctype html><html><head><meta charset="utf-8"><style>
        html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#242424}
        #dock{position:fixed;right:0;top:0;bottom:0;width:240px;background:#34302a;z-index:100000}
        #plain{position:fixed;right:10px;top:10px;width:160px;z-index:100001}
        </style></head><body><aside id="dock"></aside><input id="plain" style="color:navy" value="ordinary HTML">
        <script src="/laya.js"></script><script>
        try {
            Laya.init(2000,1400);Laya.stage.scaleMode='noscale';Laya.stage.size(2000,1400);
            const root=new Laya.Sprite();root.size(2000,1400);Laya.stage.addChild(root);
            const game=new Laya.Sprite();game.size(1600,900);game.pos(200,250);root.addChild(game);
            game.graphics.drawRect(0,0,1600,900,'#42655a');
            const fields=[];
            for(let i=0;i<3;i++) {
                const field=new Laya.Input();field.size(440,100);field.pos(500,200+i*180);
                field.multiline=i===2;field.type=i===1?'password':'text';field.fontSize=32;
                field.padding=[6,8,10,12];field.color='#fff';field.bgColor='#203b32';
                field.text='click here';field.scale(0.85,0.9);game.addChild(field);fields.push(field);
            }
            const pixel=(field,x,y)=>{
                const p=field.localToGlobal(new Laya.Point(x,y),true);Laya.stage.transform.transformPoint(p);
                const c=document.querySelector('#layaCanvas'),r=c.getBoundingClientRect();
                return {x:r.left+p.x*r.width/c.width,y:r.top+p.y*r.height/c.height};
            };
            window.fixture={fields,game,htmlStyle:document.querySelector('#plain').getAttribute('style'),
                loops:()=>Laya.systemTimer._handlers.filter(h=>fields.includes(h.caller)&&h.method).length,
                center:i=>pixel(fields[i],100,40),
                measure(i){const f=fields[i],p=f.padding,a=pixel(f,p[3],p[0]),b=pixel(f,f.width-p[1],f.height-p[2]),r=f.nativeInput.getBoundingClientRect();
                    return {focused:f.focus&&document.activeElement===f.nativeInput,
                        edgeError:Math.max(Math.abs(r.left-a.x),Math.abs(r.top-a.y),Math.abs(r.right-b.x),Math.abs(r.bottom-b.y)),
                        expected:{left:a.x,top:a.y,right:b.x,bottom:b.y},actual:r.toJSON()};}
            };
        } catch(error){window.fixtureError=String(error.stack||error);}
        </script></body></html>
        """;
}
