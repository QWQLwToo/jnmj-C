using System.Text.Json;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

internal static class ComponentPersistenceSmoke
{
    // Full upstream payloads, real Chromium storage and reloads, disposable profiles.
    // No account sign-in, no real game state and no user browser data.
    internal static async Task Run(CoreWebView2 core, string root, string work)
    {
        string site = Path.Combine(work, "components");
        Directory.CreateDirectory(Path.Combine(site, "10", "pc"));
        await File.WriteAllTextAsync(Path.Combine(site, "10", "pc", "index.html"), "<!doctype html><html><body>component contract fixture</body></html>");
        core.SetVirtualHostNameToFolderMapping("web.sanguosha.com", site, CoreWebView2HostResourceAccessKind.Allow);
        var injector = new ScriptInjector(root, Path.Combine(work, "runtime-cache"), Path.Combine(work, "plugins"));
        var market = new MarketplaceInstallStore(Path.Combine(work, "market.json"));
        var completed = new TaskCompletionSource<string>();
        void Message(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var message = doc.RootElement;
                if (message.GetProperty("type").GetString() != "jnd-market") return;
                string? operation = message.GetProperty("operation").GetString();
                if (operation == "catalog")
                    market.UpdateCatalog(message.GetProperty("version").GetString()!, message.GetProperty("plugins").EnumerateArray()
                        .ToDictionary(p => p.GetProperty("id").GetString()!, p => p.GetProperty("name").GetString()!));
                else if (operation is "install" or "uninstall")
                {
                    string id = message.GetProperty("id").GetString()!;
                    market.SetInstalled(id, operation == "install");
                    completed.TrySetResult(id);
                }
            }
            catch (Exception ex) { completed.TrySetException(ex); }
        }
        core.WebMessageReceived += Message;
        // Avoid upstream self-update traffic during the fixture. The production bridge
        // still uses the unchanged update sources and the user's saved policy.
        string bootstrap = injector.BuildBootstrapScript(1, "guanfu").Replace("let automaticUpdatesEnabled = true", "let automaticUpdatesEnabled = false");
        await core.AddScriptToExecuteOnDocumentCreatedAsync(bootstrap);
        async Task Load()
        {
            var loaded = new TaskCompletionSource<bool>();
            void OnLoaded(object? sender, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
            core.NavigationCompleted += OnLoaded;
            try { core.Navigate("https://web.sanguosha.com/10/pc/index.html"); if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new Exception("Component fixture failed to load"); }
            finally { core.NavigationCompleted -= OnLoaded; }
            await core.ExecuteScriptAsync("window.__JND_REPORT_TOKEN='fixture-document'; localStorage.setItem('fixture-account','isolated');");
            await core.ExecuteScriptAsync(MarketplaceBridgeScript.Hydrate(market.Read()));
            string result = await core.ExecuteScriptAsync(injector.BuildGameEnhancementsScript(1, "guanfu", []));
            if (!result.Contains("\"ok\":true")) throw new Exception("Full payload injection failed: " + result);
            for (int i = 0; i < 40; i++)
            {
                if (await core.ExecuteScriptAsync("!!window.__JND_MARKET_BRIDGE && !!window.__JND?.plugins?.list()?.length") == "true") return;
                await Task.Delay(100);
            }
            throw new Exception("Marketplace contract not ready in full runtime");
        }
        try
        {
            await Load();
            string id = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("window.__JND.plugins.list().find(p=>!p.defaultInstalled)?.id || window.__JND.plugins.list()[0].id"))!;
            string quotedId = JsonSerializer.Serialize(id);
            await core.ExecuteScriptAsync($"window.__JND.plugins.install({quotedId})");
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (!market.Read().Plugins[id].Installed) throw new Exception("Install not persisted");
            await Load();
            if (await core.ExecuteScriptAsync($"window.__JND.plugins.get({quotedId}).installed") != "true") throw new Exception("Install lost after reload");
            completed = new();
            await core.ExecuteScriptAsync($"window.__JND.plugins.uninstall({quotedId})");
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Load();
            if (await core.ExecuteScriptAsync($"window.__JND.plugins.get({quotedId}).installed") != "false") throw new Exception("Uninstall not applied on reload");
            if (await core.ExecuteScriptAsync("localStorage.getItem('fixture-account')") != "\"isolated\"") throw new Exception("Account preference changed");
            Console.WriteLine("COMPONENT_PERSISTENCE_OK " + JsonSerializer.Serialize(new { runtime = injector.BundledRuntimeVersion, small = injector.BundledDaxiaochaoVersion, plugins = market.Read().Plugins.Count }));
        }
        finally { core.WebMessageReceived -= Message; }
    }
}
