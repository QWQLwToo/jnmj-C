using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

internal static class CustomPluginSmoke
{
    internal static async Task Run(CoreWebView2 core, string work)
    {
        string site = Path.Combine(work, "custom"); Directory.CreateDirectory(Path.Combine(site, "x", "pc"));
        await File.WriteAllTextAsync(Path.Combine(site, "x", "pc", "index.html"), "<!doctype html><html><body><main>fixture</main><iframe src='/login.html'></iframe></body></html>");
        await File.WriteAllTextAsync(Path.Combine(site, "login.html"), "<!doctype html><html><body>login fixture</body></html>");
        core.SetVirtualHostNameToFolderMapping("web.sanguosha.com", site, CoreWebView2HostResourceAccessKind.Allow);
        var storage = new GmStorageHost(Path.Combine(work, "custom-storage"));
        var plugin = new PluginMeta { Id = "sample", Version = "1.0.0", RunAt = "document-start", NoFrames = true,
            Match = new() { "https://*.sanguosha.com/*" }, Grants = new() { "GM_getValue", "GM_setValue", "GM_registerMenuCommand", "GM_addStyle" },
            Code = "window.earlyState=document.readyState;document.addEventListener('DOMContentLoaded',()=>{const ui=document.createElement('div');ui.id='plugin-ui';ui.textContent=GM_getValue('label','initial');document.body.appendChild(ui);GM_addStyle('#plugin-ui{color:rgb(255,0,0)}');GM_registerMenuCommand('change',()=>{ui.textContent='menu works';GM_setValue('label','persisted')});});" };
        string failed = await core.AddScriptToExecuteOnDocumentCreatedAsync("throw new Error('independent built-in failure fixture');");
        string scriptId = "";
        void Message(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson); var m = doc.RootElement;
            if (m.GetProperty("type").GetString() != "jnd-custom") return;
            string action = m.GetProperty("action").GetString()!;
            if (action == "set")
            {
                storage.SetValue(1, "custom-sample", m.GetProperty("key").GetString()!, m.GetProperty("value").Clone());
                core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-custom-result", token = m.GetProperty("token").GetString(), requestId = m.GetProperty("requestId").GetInt32(), value = true }));
            }
        }
        core.WebMessageReceived += Message;
        async Task Load()
        {
            if (scriptId.Length > 0) core.RemoveScriptToExecuteOnDocumentCreated(scriptId);
            scriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(CustomPluginScript.Build(new[] { plugin }, 1, storage));
            var completion = new TaskCompletionSource();
            void Done(object? sender, CoreWebView2NavigationCompletedEventArgs e) { if (e.IsSuccess) completion.TrySetResult(); else completion.TrySetException(new Exception(e.WebErrorStatus.ToString())); }
            core.NavigationCompleted += Done;
            try { core.Navigate("https://web.sanguosha.com/x/pc/index.html"); await completion.Task.WaitAsync(TimeSpan.FromSeconds(20)); }
            finally { core.NavigationCompleted -= Done; }
            for (int i = 0; i < 50; i++) { if (await core.ExecuteScriptAsync("!!document.getElementById('plugin-ui')") == "true") return; await Task.Delay(50); }
            throw new Exception("Custom plugin UI not injected");
        }
        try
        {
            await Load();
            if (await core.ExecuteScriptAsync("window.earlyState") != "\"loading\"") throw new Exception("document-start ran late");
            if (await core.ExecuteScriptAsync("getComputedStyle(document.getElementById('plugin-ui')).color") != "\"rgb(255, 0, 0)\"") throw new Exception("GM_addStyle failed");
            if (await core.ExecuteScriptAsync("!!document.querySelector('iframe').contentDocument.getElementById('plugin-ui')") != "false") throw new Exception("noframes ignored");
            string token = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("window.__JND_CUSTOM.token"))!;
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-custom-result", token, id = "sample", command = "change" }));
            for (int i = 0; i < 50 && storage.GetAll(1, "custom-sample").Count == 0; i++) await Task.Delay(50);
            if (storage.GetAll(1, "custom-sample").Count == 0) throw new Exception("Menu storage did not persist");
            await Load();
            if (await core.ExecuteScriptAsync("document.getElementById('plugin-ui').textContent") != "\"persisted\"") throw new Exception("Storage lost on reload");
            if (storage.GetAll(2, "custom-sample").Count != 0) throw new Exception("Storage leaked between accounts");
            Console.WriteLine("CUSTOM_PLUGIN_OK document-start UI style noframes menu persistence isolation independent-failure");
        }
        finally { core.WebMessageReceived -= Message; core.RemoveScriptToExecuteOnDocumentCreated(failed); if (scriptId.Length > 0) core.RemoveScriptToExecuteOnDocumentCreated(scriptId); }
    }
}
