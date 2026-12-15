using System.Text.Json;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Microsoft.Web.WebView2.Core;

internal static class ComponentPersistenceSmoke
{
    // Full upstream payloads, real Chromium storage and reloads, disposable profiles.
    // No account sign-in, no real game state and no user browser data.
    internal static async Task Run(CoreWebView2 core, string root, string work, bool migrated)
    {
        HiddenSmokeData.Configure(work);
        string site = Path.Combine(work, "components");
        Directory.CreateDirectory(Path.Combine(site, "10", "pc"));
        string engine = Path.Combine(root, "src-csharp/Jinnangdai.WebViewSmoke/Fixtures/LegacyMedia");
        foreach (string file in new[] { "engine-laya.core.min.js", "engine-laya.ui.min.js" })
            File.Copy(Path.Combine(engine, file), Path.Combine(site, file));
        await File.WriteAllTextAsync(Path.Combine(site, "10", "pc", "index.html"), """
            <!doctype html><meta charset="utf-8"><body><script src="/engine-laya.core.min.js"></script><script src="/engine-laya.ui.min.js"></script><script>Laya.init(960,540,Laya.WebGL);</script></body>
            """);
        core.SetVirtualHostNameToFolderMapping("web.sanguosha.com", site, CoreWebView2HostResourceAccessKind.Allow);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (new Uri(e.Request.Uri) is { Scheme: "https", Host: "web.sanguosha.com" }) return;
            e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Fixture only", "");
        };
        var injector = new ScriptInjector(root, Path.Combine(work, "runtime-cache"), Path.Combine(work, "plugins"));
        var market = new MarketplaceInstallStore(Path.Combine(work, "market.json"));
        const string profile = "slot_1:https://web.sanguosha.com";
        const string backgroundId = "background";
        var completed = new TaskCompletionSource<(string Id, bool Enabled)>();
        var catalog = new TaskCompletionSource<bool>();
        string token = "";
        int mutations = 0;
        void Message(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var message = doc.RootElement;
                if (!message.TryGetProperty("type", out var type) || type.GetString() != "jnd-market" ||
                    message.GetProperty("documentToken").GetString() != token) return;
                string? operation = message.GetProperty("operation").GetString();
                if (operation == "catalog")
                {
                    market.UpdateCatalog(message.GetProperty("version").GetString()!, message.GetProperty("plugins").EnumerateArray()
                        .ToDictionary(p => p.GetProperty("id").GetString()!, p => new MarketplaceCatalogEntry(
                            p.GetProperty("name").GetString()!, Installed: p.GetProperty("installed").GetBoolean())));
                    if (market.Read().Plugins.ContainsKey(backgroundId)) catalog.TrySetResult(true);
                }
                else if (operation is "install" or "uninstall")
                {
                    string id = message.GetProperty("id").GetString()!;
                    bool enabled = operation == "install";
                    if (!market.Read().Plugins.ContainsKey(id)) throw new InvalidOperationException("Unknown host identifier: " + id);
                    market.SetInstalled(id, enabled);
                    mutations++;
                    core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-market-result", documentToken = token,
                        requestId = message.GetProperty("requestId").GetInt32() }));
                    completed.TrySetResult((id, enabled));
                }
            }
            catch (Exception ex) { completed.TrySetException(ex); catalog.TrySetException(ex); }
        }
        core.WebMessageReceived += Message;
        // Avoid upstream self-update traffic during the fixture. The production bridge
        // still uses the unchanged update sources and the user's saved policy.
        string bootstrap = injector.BuildBootstrapScript(1, "guanfu").Replace("let automaticUpdatesEnabled = true", "let automaticUpdatesEnabled = false");
        await core.AddScriptToExecuteOnDocumentCreatedAsync(bootstrap);
        var snapshot = injector.CaptureComponents();
        if (snapshot.RuntimeVersion != "1.8.1" ||
            !snapshot.RuntimeHash.Equals("46d40a0e8852cd2c9586886de7e6808612a6db931ee11393a0c00c845ab30a9a", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Smoke requires the locked 1.8.1 upstream payload.");
        string bundle = injector.BuildGameEnhancementsScript(1, "guanfu", [], snapshot: snapshot);
        async Task Load(bool seed = false, bool clearOriginState = false)
        {
            catalog = new();
            token = Guid.NewGuid().ToString("N");
            var loaded = new TaskCompletionSource<bool>();
            void OnLoaded(object? sender, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
            core.NavigationCompleted += OnLoaded;
            try { core.Navigate("https://web.sanguosha.com/10/pc/index.html"); if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new Exception("Component fixture failed to load"); }
            finally { core.NavigationCompleted -= OnLoaded; }
            if (clearOriginState) await core.ExecuteScriptAsync("localStorage.removeItem('jnd:plugins:v1')");
            if (seed) await core.ExecuteScriptAsync("""
                localStorage.setItem('jnd:plugins:v1',JSON.stringify({installed:{background:false,stargazer:true},pinned:{stargazer:false},purge:{}}));
                """);
            await core.ExecuteScriptAsync("window.__JND_REPORT_TOKEN=" + JsonSerializer.Serialize(token) + "; localStorage.setItem('fixture-account','isolated');");
            using var legacy = JsonDocument.Parse(await core.ExecuteScriptAsync(MarketplaceBridgeScript.ReadLegacy));
            var flags = legacy.RootElement.GetProperty("installed").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetBoolean());
            var state = market.Migrate(profile, flags);
            await core.ExecuteScriptAsync(MarketplaceBridgeScript.Hydrate(state, snapshot.RuntimeVersion));
            string result = await core.ExecuteScriptAsync(bundle);
            if (!result.Contains("\"ok\":true")) throw new Exception("Full payload injection failed: " + result);
            await catalog.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (await core.ExecuteScriptAsync("!!window.__JND_MARKET_BRIDGE && __JND.plugins.API_VERSION === 1 && !!__JND.plugins.get('background-ol')") != "true")
                throw new Exception("Marketplace contract not ready in full runtime");
        }
        async Task AssertBackground(bool enabled, string stage)
        {
            string value = await core.ExecuteScriptAsync("""
                (()=>{const p=__JND.plugins.get('background-ol'); return {installed:p.installed,state:p.state,pendingReload:p.pendingReload};})()
                """);
            using var doc = JsonDocument.Parse(value);
            var state = doc.RootElement;
            if (state.GetProperty("installed").GetBoolean() != enabled || state.GetProperty("pendingReload").GetBoolean() ||
                state.GetProperty("state").GetString() != (enabled ? "running" : "not-installed") || market.Read().Plugins[backgroundId].Installed != enabled)
                throw new Exception($"Background state differs from the host at {stage}: {value}");
            Console.WriteLine("COMPONENT_BACKGROUND " + stage + " " + value);
        }
        async Task SetFromRuntime(bool enabled)
        {
            completed = new();
            string method = enabled ? "install" : "uninstall";
            if (await core.ExecuteScriptAsync($"__JND.plugins.{method}('background-ol').ok && __JND.plugins.get('background-ol').pendingReload") != "true")
                throw new Exception("Runtime did not enter pending-reload state.");
            if (await completed.Task.WaitAsync(TimeSpan.FromSeconds(10)) != (backgroundId, enabled) ||
                market.Read().Plugins[backgroundId].Installed != enabled)
                throw new Exception("Runtime change was not persisted by the host.");
        }
        try
        {
            if (migrated) await File.WriteAllTextAsync(Path.Combine(work, "market.json"), JsonSerializer.Serialize(
                new MarketplaceSnapshot(1, new() { ["stargazer"] = new("stargazer", true, false, 1) }, [profile], "1.7.3")));
            await Load(seed: migrated);
            await AssertBackground(!migrated, "initial");
            if (migrated && (await core.ExecuteScriptAsync("__JND.plugins.get('stargazer').pinned === false && JSON.parse(localStorage.getItem('jnd:plugins:v1')).installed['background-ol'] === false") != "true" ||
                !market.Read().Plugins[backgroundId].Explicit)) throw new Exception("Legacy disabled background or profile pin was lost.");
            if (!migrated) await SetFromRuntime(false);
            await Load(clearOriginState: true);
            await AssertBackground(false, "disabled-reload");
            await SetFromRuntime(true);
            await Load(clearOriginState: true);
            await AssertBackground(true, "enabled-reload");
            await AssertSelector(core, token);
            int beforeSync = mutations;
            market.SetInstalled(backgroundId, false);
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-market-sync", documentToken = token,
                flags = MarketplaceBridgeScript.InstallationFlags(market.Read()) }));
            for (int i = 0; i < 40 && await core.ExecuteScriptAsync("__JND.plugins.get('background-ol').installed") != "false"; i++) await Task.Delay(100);
            if (await core.ExecuteScriptAsync("!__JND.plugins.get('background-ol').installed && __JND.plugins.get('background-ol').pendingReload && __JND_MARKET_BRIDGE.pending.size === 0") != "true" || mutations != beforeSync)
                throw new Exception("Native synchronization failed or echoed the action back to the host.");
            await Load();
            await AssertBackground(false, "host-sync-reload");
            if (await core.ExecuteScriptAsync("localStorage.getItem('fixture-account')") != "\"isolated\"") throw new Exception("Account preference changed");
            Console.WriteLine("COMPONENT_PERSISTENCE_OK " + JsonSerializer.Serialize(new { migrated, runtime = snapshot.RuntimeVersion, small = snapshot.DaxiaochaoVersion, plugins = market.Read().Plugins.Count, mutations }));
        }
        finally { core.WebMessageReceived -= Message; }
    }

    private static async Task AssertSelector(CoreWebView2 core, string token)
    {
        var selected = new TaskCompletionSource<bool>();
        void OnSelection(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var value = message.RootElement;
            if (value.TryGetProperty("type", out var kind) && kind.GetString() == "jnd-background-select" &&
                value.GetProperty("documentToken").GetString() == token)
                selected.TrySetResult(value.GetProperty("choice").GetProperty("kind").GetString() == "custom");
        }
        core.WebMessageReceived += OnSelection;
        try
        {
            await VerifyProjection(core, token, selected.Task);
        }
        finally { core.WebMessageReceived -= OnSelection; }
    }

    private static async Task VerifyProjection(CoreWebView2 core, string token, Task<bool> selected)
    {
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-background-config", documentToken = token,
            revision = 1, enabled = true, visible = true, asset = new { id = "selector-fixture", kind = "image", width = 1, height = 1,
                poster = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAACklEQVR4nGNgAAAAAgABSK+kcQAAAABJRU5ErkJggg==" } }));
        for (int i = 0; i < 40 && await core.ExecuteScriptAsync("window.__JND_HOST_BACKGROUND?.hasItem?.() === true") != "true"; i++) await Task.Delay(100);
        const string projection = """
            (()=>{try {const h=window.__JND_HOST_BACKGROUND, view=h.architecture.team('selectorView');
                const first={ID:11,Name:'first'}, second={ID:22,Name:'second'};
                const panel=new Laya.Sprite(), renderer=new Laya.Sprite();
                panel.size(1100,444); panel.DataProvider=[first,second];
                panel.SetSelected=function(i){this.index=i;}; panel.GetSelectedData=function(){return this.DataProvider[this.index];};
                renderer.updateRenderer=()=>{}; renderer.image=new Laya.Image(); panel.addChild(renderer);
                const win=new Laya.Sprite();
                Object.assign(win,{panel,selectItemData:first,checkBox:{},setDynamicBtn:{},lockBtn:{},tipsTxt:{},
                    updateView(){},onItemClick(){},onDynamicClick(){},onCheckBoxClick(){}});
                win.addChild(panel); Laya.stage.addChild(win);
                h.state.officialItems=[first,second]; h.state.windowLease={win,providerWriteInProgress:false};
                function project(){const result=view.applyProjection(win); return {result,lastResult:h.state.projectionStats.lastResult,ids:panel.DataProvider.map(p=>p.ID)};}
                try {const initial=project(), repeat=project(); h.state.officialItems=[second,first];const reordered=project();
                    h.state.searchUi.query='no matching background';const searched=project();
                    const item=panel.DataProvider[1]; if(item) renderer.updateRenderer(item);
                    view.handleSelectorItemClick(win,()=>{},1,item,{});
                    const picked=win.selectItemData===item;
                    return {initial,repeat,reordered,searched,picked,available:h.hasItem(),rendered:renderer.battleBgVO===item,revision:h.architecture.contract.MODULE_REVISION};}
                catch(error){return {error:String(error),stack:error.stack};}
                finally {h.state.searchUi.query='';h.state.windowLease=null;}
            } catch(error) {return {error:String(error),stack:error.stack,engine:typeof Laya,stage:!!window.Laya?.stage};}})()
            """;
        string value = await core.ExecuteScriptAsync(projection);
        Console.WriteLine("COMPONENT_SELECTOR " + value);
        using var doc = JsonDocument.Parse(value);
        foreach (string moment in new[] { "initial", "repeat", "reordered", "searched" })
        {
            if (!doc.RootElement.TryGetProperty(moment, out var state)) throw new Exception("Native v30 projection failed: " + value);
            var ids = state.GetProperty("ids").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (!state.GetProperty("result").GetBoolean() || ids.Length < 2 || ids[1] != int.MinValue || ids.Count(id => id == int.MinValue) != 1)
                throw new Exception("The local item is not uniquely at position two: " + value);
        }
        if (!doc.RootElement.GetProperty("rendered").GetBoolean()) throw new Exception("v30 renderer did not receive the host item: " + value);
        if (!doc.RootElement.GetProperty("picked").GetBoolean() || !await selected.WaitAsync(TimeSpan.FromSeconds(5)))
            throw new Exception("Native selector click did not send the local choice to the host.");
    }
}
