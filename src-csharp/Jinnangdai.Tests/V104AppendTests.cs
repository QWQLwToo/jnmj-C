using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Models;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V104AppendTests
{
    [Fact]
    public async Task AccountBridgeAndLockedHelperHandleLateSettingsAndDistinctSettlementWindows()
    {
        var payload = Jinnangdai.Common.Security.PayloadArchiveHelper.ReadPayload(
            Jinnangdai.Common.Security.ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory, "Payload"),
            entry: "daxiaochao.user.js");
        string code = payload["daxiaochao.user.js"];
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
        string adapted = AccountPreferenceScript.AdaptSmall(code, "1.21.0", hash);
        Assert.Same(code, AccountPreferenceScript.AdaptSmall(code, "1.22.0", hash));
        Assert.Same(code, AccountPreferenceScript.AdaptSmall(code, "1.21.0", "unknown"));
        Assert.Contains("__dxcOnce('reward:'", adapted);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add("""
            const vm = require("node:vm"), assert = require("node:assert/strict");
            const { bridge, code } = JSON.parse(require("fs").readFileSync(0, "utf8"));
            new vm.Script(bridge + "\n" + code);
            const part = (a,b) => code.slice(code.indexOf(a),code.indexOf(b,code.indexOf(a)));
            const storage = new Map([["AUTO_RECEIVE_SWITCH","true"],["jnd:settings",'{"voicePhrases":false,"authToken":"secret"}'],
                ["jnd:plugins:v1",'{"installed":{"one":true},"pinned":{"one":false}}'],["auth","secret"]]);
            const messages = [], handlers = {}, timers = new Map(), sent = [];
            let popup, next = 0;
            const localStorage = { getItem:k=>storage.get(k)??null, setItem:(k,v)=>storage.set(k,v) };
            const ctx = { localStorage, __JND_REPORT_TOKEN:"doc", __JND:{saveSettings(value){
                localStorage.setItem("jnd:settings", JSON.stringify(value)); return true;
            }}, chrome:{webview:{postMessage:m=>messages.push(m),addEventListener:(k,f)=>handlers[k]=f}},
                addEventListener:(k,f)=>handlers[k]=f, queueMicrotask:f=>f(), setTimeout:f=>{timers.set(++next,f);return next;},
                clearTimeout:id=>timers.delete(id), setInterval:f=>{timers.set(++next,f);return next;},
                clearInterval:id=>timers.delete(id), document:{getElementById:()=>null}, console,
                qe:{find:()=>popup}, sent };
            ctx.window = ctx;
            const script = bridge + "\n" + `
                const vt={userID:"123"}, d=()=>null, Al=uid=>vt.userID=uid, Xe=()=>{};
                const wt=[["autoReceiveSwitch","AUTO_RECEIVE_SWITCH",false],["skipJieSuanSwitch","SKIP_JIESUAN_SWITCH",false]];
                const el=wt.map(i=>i[1]), xt={autoReceiveSwitch:true,skipJieSuanSwitch:false}, St=xt;
                const le=()=>{sent.push("list");return true}, ce=()=>{sent.push("reward");return true};
                const we=0, be=0, xe=()=>0, Se=()=>0;
            ` + part("let Ie=0,De=null", "function ze(") + part("function je(", "function Be(") +
                part("function et(", "const tt=") + part("function ll(", "const gl=[") +
                "\n__jndPrefs.start();window.claim=()=>{De.signListKnown=true;De.signList=[{signInDay:1,signInStautsType:2}];Le()};";
            vm.runInNewContext(script,ctx);
            const deliver = data=>handlers.message({data:{documentToken:"doc",uid:"123",...data}});
            deliver({type:"jnd-preferences-bind",import:true});
            assert.equal(messages[0].values["dxc/AUTO_RECEIVE_SWITCH"],true);
            assert.equal(messages[0].values["pin/one"],false);
            assert(!JSON.stringify(messages).includes("secret"));
            const state = {type:"jnd-preferences-state",revision:1,requestId:1,claim:true,
                values:{"dxc/AUTO_RECEIVE_SWITCH":true,"dxc/SKIP_JIESUAN_SWITCH":true,"jnd/voicePhrases":true}};
            deliver(state);
            assert.equal(JSON.parse(storage.get("jnd:settings")).voicePhrases,true);
            ctx.claim();
            const tick = ()=>[...timers.values()].forEach(f=>f());
            tick(); ctx.claim(); tick();
            assert.deepEqual(sent,["reward"]);
            let count=0;
            const create=()=>({onShowContinue(){},showMvpPlayer(){},showRank(){},showJieSuan(){},onBack(){count++}});
            popup=create(); tick(); tick(); popup=create(); tick();
            assert.equal(count,2);
            deliver({...state,revision:2,values:{"dxc/AUTO_RECEIVE_SWITCH":false,"dxc/SKIP_JIESUAN_SWITCH":false}});
            deliver(state);
            popup=create(); tick();
            assert.equal(count,2);
            ctx.__JND.saveSettings({voicePhrases:false});
            assert.equal(messages.at(-1).values["jnd/voicePhrases"],false);
            deliver({type:"jnd-preferences-stop"});
            deliver({type:"jnd-preferences-bind",uid:"456",import:false});
            assert.equal(Object.keys(messages.at(-1).values).length,0);
            deliver({...state,revision:3});
            deliver({type:"jnd-preferences-state",uid:"456",revision:0,requestId:messages.at(-1).requestId,claim:true,values:{}});
            assert.equal(JSON.parse(storage.get("jnd:settings")).voicePhrases,undefined);
            assert.equal(JSON.parse(storage.get("AUTO_RECEIVE_SWITCH")),false);
            assert.equal(storage.get("auth"),"secret");
            """);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { bridge = AccountPreferenceScript.Install, code = adapted }));
        process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(process.ExitCode == 0, await errors);
    }

    [Fact]
    public void BundledSmallHelperIs121AndMatchesSourceAndLockedDigest()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "csharp-components.lock.json"))) root = root.Parent;
        Assert.NotNull(root);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "csharp-components.lock.json")));
        var component = manifest.RootElement.GetProperty("components").EnumerateArray().Single(c => c.GetProperty("component").GetString() == "daxiaochao");
        byte[] source = File.ReadAllBytes(Path.Combine(root.FullName, component.GetProperty("file").GetString()!));
        Assert.Equal("1.21.0", component.GetProperty("version").GetString());
        Assert.Equal(component.GetProperty("bytes").GetInt32(), source.Length);
        Assert.Equal(component.GetProperty("sha256").GetString(), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source)).ToLowerInvariant());
        string cache = Path.Combine(Path.GetTempPath(), "jnd-no-cache-" + Guid.NewGuid().ToString("N"));
        var injector = new ScriptInjector(AppContext.BaseDirectory, Path.Combine(cache, "runtime"), Path.Combine(cache, "plugins"), false);
        Assert.Equal("1.21.0", injector.BundledDaxiaochaoVersion);
        var snapshot = injector.CaptureComponents();
        Assert.Equal("1.21.0", snapshot.DaxiaochaoVersion);
        Assert.Equal(System.Text.Encoding.UTF8.GetString(source), snapshot.DaxiaochaoCode);
        Assert.Equal(component.GetProperty("sha256").GetString(), snapshot.DaxiaochaoHash);
    }

    [Fact]
    public void ProductionAndBUseDesignShellAndHistoricalARemainsAvailable()
    {
        Assert.True(new ClientLaunchContext().DesignShell);
        Assert.True(new ClientLaunchContext { TrialFlavor = "B" }.DesignShell);
        Assert.False(new ClientLaunchContext { TrialFlavor = "A" }.DesignShell);
    }

    [Theory]
    [InlineData("{}", GameViewportMode.SmartMatch)]
    [InlineData("{\"GameViewportMode\":99}", GameViewportMode.SmartMatch)]
    [InlineData("{\"GameViewportMode\":0}", GameViewportMode.Disabled)]
    [InlineData("{\"ExperimentalGameViewportFit\":false}", GameViewportMode.Disabled)]
    public void MissingModeUsesSmartMatchWhileExplicitPreferenceIsPreserved(string json, GameViewportMode mode)
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-append-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { string path = Path.Combine(root, "settings.json"); File.WriteAllText(path, json); Assert.Equal(mode, new SettingsService(path).Current.GameViewportMode); }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void FailedLobbySaveRollsBackAndRetryNotifiesTheLivePageExactlyOnce()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-append-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "settings.json"), battle = new string('a', 32), lobby = new string('b', 32);
        try
        {
            var settings = new SettingsService(path);
            Assert.True(settings.SetBattleBackground(true, battle));
            int notifications = 0; var phases = new List<string>();
            settings.LobbyBackgroundChanged += value => { notifications++; Assert.Equal(lobby, value.AssetId); };
            settings.PersistenceChanged += value => phases.Add(value.Phase);
            File.Move(path, path + ".old"); Directory.CreateDirectory(path);
            Assert.False(settings.SetLobbyBackground(true, lobby));
            Assert.False(settings.Current.LobbyBackground.Enabled); Assert.Equal(0, notifications);
            Assert.Contains(lobby, settings.BackgroundAssetsToRetain);
            Assert.Equal(new[] { "saving", "failed" }, phases);
            Assert.Contains("LobbyBackground", settings.Persistence.ChangedFields);
            Directory.Delete(path); Assert.True(settings.Save());
            Assert.Equal(1, notifications); Assert.Equal("saved", settings.Persistence.Phase); Assert.NotNull(settings.Persistence.SavedAt);
            var loaded = new SettingsService(path);
            Assert.Equal(lobby, loaded.Current.LobbyBackground.AssetId); Assert.Equal(battle, loaded.Current.BattleBackground.AssetId);
            Assert.True(settings.Save()); Assert.Equal(1, notifications);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void JournalIsBoundedAndRuntimeReportsAreIsolatedByPurpose()
    {
        var journal = new StatusJournal(2);
        journal.Add("save", "first"); journal.Add("save", "second"); journal.Add("runtime", "third", true);
        Assert.Equal(new[] { "second", "third" }, journal.Events.Select(e => e.Message));
        Assert.True(journal.Events[1].Error); Assert.Equal(3, journal.Revision);
        journal.Clear(); Assert.Empty(journal.Events); Assert.Equal(4, journal.Revision);
        var store = new BackgroundMediaStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        for (int i = 0; i < 300; i++) { store.Report(i.ToString(), "page", "battle", ""); store.Report(i.ToString(), "page", "lobby", "", "lobby"); }
        Assert.Equal(256, store.Reports.Count(r => r.Purpose == "battle"));
        Assert.Equal(256, store.Reports.Count(r => r.Purpose == "lobby"));
        store.Forget("0"); Assert.Equal(510, store.Reports.Length);
    }

    [Theory]
    [InlineData("scene")]
    [InlineData("stale")]
    [InlineData("failure")]
    [InlineData("video")]
    [InlineData("video-failure")]
    [InlineData("video-stale")]
    [InlineData("isolation")]
    [InlineData("transition")]
    [InlineData("stage-pending")]
    [InlineData("rebuild")]
    [InlineData("render-chain")]
    [InlineData("probe-cycle")]
    [InlineData("parent-cycle")]
    [InlineData("video-scene")]
    [InlineData("video-frame")]
    [InlineData("video-no-frame")]
    [InlineData("video-texture-failure")]
    public async Task LobbyBackgroundWorksWithoutPluginsAndReleasesEveryOwnedResource(string mode)
    {
        using var fixture = GetType().Assembly.GetManifestResourceStream("Jinnangdai.Tests.Fixtures.lobby-background.cjs")!;
        using var reader = new StreamReader(fixture);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
        start.ArgumentList.Add("--unhandled-rejections=strict"); start.ArgumentList.Add("-e"); start.ArgumentList.Add(await reader.ReadToEndAsync());
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script = LobbyBackgroundBridgeScript.Install, mode })); process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }
}
