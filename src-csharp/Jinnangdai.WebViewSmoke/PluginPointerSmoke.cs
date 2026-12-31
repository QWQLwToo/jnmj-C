using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

internal static class PluginPointerSmoke
{
    internal static async Task Run(CoreWebView2 core, string work, string scriptPath)
    {
        string source = await File.ReadAllTextAsync(scriptPath);
        string site = Path.Combine(work, "plugin-pointer");
        Directory.CreateDirectory(Path.Combine(site, "10", "pc"));
        string page = """
            <!doctype html><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline' 'unsafe-eval'; connect-src 'none';">
            <style>html,body{margin:0;width:100%;height:100%;overflow:hidden}body{transform:scale(1.25);transform-origin:0 0}</style>
            <script>window.fetch=()=>Promise.reject(new Error('fixture network disabled'));</script>
            <main style="position:fixed;left:20px;top:20px;width:160px;height:100px;background:#345"></main>
            """;
        await File.WriteAllTextAsync(Path.Combine(site, "10", "pc", "index.html"), page);
        core.SetVirtualHostNameToFolderMapping("web.sanguosha.com", site, CoreWebView2HostResourceAccessKind.Allow);
        var storage = new GmStorageHost(Path.Combine(work, "plugin-pointer-storage"));
        PluginMeta CreatePlugin() => new()
        {
            Id = "pointer-repro",
            Name = "landlord-true-score",
            Version = "1.1.40",
            RunAt = "document-idle",
            NoFrames = true,
            Match = new() { "https://web.sanguosha.com/10/pc/*" },
            Grants = new() { "GM_getValue", "GM_setValue" },
            Code = source
        };
        void HandleMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var message = doc.RootElement;
            if (message.GetProperty("type").GetString() != "jnd-custom" || message.GetProperty("action").GetString() != "set") return;
            storage.SetValue(1, "custom-pointer-repro", message.GetProperty("key").GetString()!, message.GetProperty("value").Clone());
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "jnd-custom-result",
                token = message.GetProperty("token").GetString(),
                requestId = message.GetProperty("requestId").GetInt32(),
                value = true
            }));
        }
        core.WebMessageReceived += HandleMessage;
        try
        {
            await Navigate(core);
            await core.ExecuteScriptAsync("window.GM_getValue=(key,fallback)=>fallback;window.GM_setValue=()=>{};");
            await core.ExecuteScriptAsync(source);
            await WaitForOverlay(core);
            var before = await Rect(core);
            string unadaptedHit = await core.ExecuteScriptAsync(
                "(()=>{const r=document.querySelector('#jnd-ddz-score-root').getBoundingClientRect();return document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)?.id||document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)?.tagName})()");
            await Drag(core, before, -40, 24);
            var directResult = await Rect(core);
            double directX = directResult.GetProperty("left").GetDouble() - before.GetProperty("left").GetDouble();
            double directY = directResult.GetProperty("top").GetDouble() - before.GetProperty("top").GetDouble();
            if (Math.Abs(directX + 40) < 5 && Math.Abs(directY - 24) < 5)
                throw new Exception($"Unadapted fixture did not reproduce transformed-host drift: dx={directX:F2}, dy={directY:F2}");
            Console.WriteLine($"PLUGIN_POINTER_REPRO body-transform hit={unadaptedHit} pill-unreachable drag-delta=({directX:F2},{directY:F2})");

            string injection = CustomPluginScript.Build(new[] { CreatePlugin() }, 1, storage);
            string registration = await core.AddScriptToExecuteOnDocumentCreatedAsync(injection);
            try
            {
                await Navigate(core);
                await WaitForOverlay(core);
                string isolated = await core.ExecuteScriptAsync(
                    "document.querySelector('#jnd-ddz-score-root')?.matches(':popover-open')===true");
                if (isolated != "true") throw new Exception("Custom plugin host did not elevate its transformed fixed overlay");
                await core.ExecuteScriptAsync("window.__lateFixed=document.createElement('div');Object.assign(window.__lateFixed.style,{position:'fixed',left:'20px',top:'30px',width:'16px',height:'16px'});document.body.append(window.__lateFixed)");
                for (int i = 0; i < 20 && await core.ExecuteScriptAsync("window.__lateFixed.matches(':popover-open')") != "true"; i++) await Task.Delay(10);
                string lateOverlay = await core.ExecuteScriptAsync(
                    "({open:window.__lateFixed.matches(':popover-open'),left:getComputedStyle(window.__lateFixed).left,top:getComputedStyle(window.__lateFixed).top,style:window.__lateFixed.style.cssText,rect:window.__lateFixed.getBoundingClientRect().toJSON()})");
                using var lateOverlayState = JsonDocument.Parse(lateOverlay);
                if (!lateOverlayState.RootElement.GetProperty("open").GetBoolean() ||
                    lateOverlayState.RootElement.GetProperty("left").GetString() != "20px" ||
                    lateOverlayState.RootElement.GetProperty("top").GetString() != "30px")
                    throw new Exception("Late fixed overlay did not preserve its top-left anchor: " + lateOverlay);
                await core.ExecuteScriptAsync("window.__lateFixed.hidePopover();window.__lateFixed.remove()");
                Console.WriteLine("PLUGIN_POINTER_OK asynchronous fixed overlay preserves top-left anchor");
                foreach (double deviceScale in new[] { 0.75, 1.0, 1.25, 1.5, 2.0 })
                {
                    await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",
                        JsonSerializer.Serialize(new { width = 1200, height = 800, deviceScaleFactor = deviceScale, mobile = false }));
                    await Task.Delay(80);
                    var start = await Rect(core);
                    string adaptedHit = await core.ExecuteScriptAsync(
                        "(()=>{const r=document.querySelector('#jnd-ddz-score-root').getBoundingClientRect();return document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)?.tagName})()");
                    await Drag(core, start, -30, -8);
                    var end = await Rect(core);
                    double movedX = end.GetProperty("left").GetDouble() - start.GetProperty("left").GetDouble();
                    double movedY = end.GetProperty("top").GetDouble() - start.GetProperty("top").GetDouble();
                    if (Math.Abs(movedX + 30) > 2 || Math.Abs(movedY + 8) > 2)
                        throw new Exception($"DPR {deviceScale} drag moved ({movedX:F2},{movedY:F2}) instead of (-30,-8)");
                    Console.WriteLine($"PLUGIN_POINTER_OK dpr={deviceScale:F2} hit={adaptedHit} dx={movedX:F2} dy={movedY:F2}");
                }
                await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setPageScaleFactor", "{\"pageScaleFactor\":1.25}");
                await Task.Delay(100);
                await core.ExecuteScriptAsync("window.__pillClickProbe=[];for(const name of ['pointerdown','pointerup','click'])addEventListener(name,e=>window.__pillClickProbe.push({name,x:e.clientX,y:e.clientY,target:e.target?.tagName}),true)");
                await Task.Delay(300);
                await ClickPill(core);
                string panelOpen = await core.ExecuteScriptAsync(
                    "document.querySelector('#jnd-ddz-score-root > div')?.style.display==='block'");
                if (panelOpen != "true") throw new Exception("Panel toggle did not receive the click after repeated drags: " +
                    await core.ExecuteScriptAsync("JSON.stringify({scale:visualViewport.scale,innerWidth,root:document.querySelector('#jnd-ddz-score-root').getBoundingClientRect().toJSON(),pill:document.querySelector('#jnd-ddz-score-root').children[1].getBoundingClientRect().toJSON(),display:document.querySelector('#jnd-ddz-score-root').children[0].style.display,probe:window.__pillClickProbe})"));
                var checkbox = await Evaluate(core,
                    "(()=>{const e=document.querySelector('[data-role=enabled]'),r=e.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2,checked:e.checked}})()");
                await Click(core, checkbox.GetProperty("x").GetDouble(), checkbox.GetProperty("y").GetDouble());
                string changed = await core.ExecuteScriptAsync(
                    "document.querySelector('[data-role=enabled]').checked!==" +
                    checkbox.GetProperty("checked").GetBoolean().ToString().ToLowerInvariant());
                if (changed != "true") throw new Exception("Checkbox interaction did not target the visible control after page zoom");
                Console.WriteLine("PLUGIN_POINTER_OK pageScale=1.25 panel-toggle checkbox-interaction");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setPageScaleFactor", "{\"pageScaleFactor\":1}");
            }
            finally { core.RemoveScriptToExecuteOnDocumentCreated(registration); }
        }
        finally { core.WebMessageReceived -= HandleMessage; }
    }

    private static async Task Navigate(CoreWebView2 core)
    {
        var complete = new TaskCompletionSource();
        void Done(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess) complete.TrySetResult();
            else complete.TrySetException(new Exception("Pointer fixture navigation failed: " + e.WebErrorStatus));
        }
        core.NavigationCompleted += Done;
        try
        {
            core.Navigate("https://web.sanguosha.com/10/pc/index.html");
            await complete.Task.WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally { core.NavigationCompleted -= Done; }
        await Task.Delay(100);
    }

    private static async Task WaitForOverlay(CoreWebView2 core)
    {
        for (int i = 0; i < 80; i++)
        {
            if (await core.ExecuteScriptAsync("!!document.getElementById('jnd-ddz-score-root')") == "true") return;
            await Task.Delay(50);
        }
        throw new Exception("Attached plugin did not create its overlay: " +
            await core.ExecuteScriptAsync("JSON.stringify({url:location.href,ready:document.readyState,custom:!!window.__JND_CUSTOM,loaded:!!window.__JND_LANDLORD_TRUE_SCORE_LOADED,errors:window.__JND_CUSTOM_STORAGE_ERRORS,children:[...document.body.children].map(e=>({id:e.id,position:getComputedStyle(e).position}))})"));
    }

    private static async Task<JsonElement> Rect(CoreWebView2 core) => await Evaluate(core,
        "(()=>{const r=document.querySelector('#jnd-ddz-score-root').getBoundingClientRect();return {left:r.left,top:r.top,width:r.width,height:r.height}})()");

    private static async Task<JsonElement> Evaluate(CoreWebView2 core, string source) =>
        JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(source));

    private static async Task Drag(CoreWebView2 core, JsonElement rect, double dx, double dy)
    {
        double x = rect.GetProperty("left").GetDouble() + rect.GetProperty("width").GetDouble() / 2;
        double y = rect.GetProperty("top").GetDouble() + 20;
        await Mouse(core, "mousePressed", x, y, 1);
        await Mouse(core, "mouseMoved", x + dx, y + dy, 1);
        await Mouse(core, "mouseReleased", x + dx, y + dy, 0);
        await Task.Delay(40);
    }

    private static async Task ClickPill(CoreWebView2 core)
    {
        var pill = await Evaluate(core,
            "(()=>{const r=document.querySelector('#jnd-ddz-score-root').children[1].getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
        await Click(core, pill.GetProperty("x").GetDouble(), pill.GetProperty("y").GetDouble());
    }

    private static async Task Click(CoreWebView2 core, double x, double y)
    {
        await Mouse(core, "mousePressed", x, y, 1);
        await Mouse(core, "mouseReleased", x, y, 0);
        await Task.Delay(80);
    }

    private static Task<string> Mouse(CoreWebView2 core, string type, double x, double y, int buttons) =>
        core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new
        {
            type,
            x,
            y,
            button = type == "mouseMoved" ? "none" : "left",
            buttons,
            clickCount = 1
        }));
}
