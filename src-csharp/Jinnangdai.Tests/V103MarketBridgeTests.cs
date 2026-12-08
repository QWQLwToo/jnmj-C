using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V103MarketBridgeTests
{
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "csharp-components.lock.json"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Component release lock missing");
    }

    [Fact]
    public void BundledComponentsMatchReleaseLockAndVersionHeaders()
    {
        string root = Root();
        using var locked = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "csharp-components.lock.json")));
        foreach (var component in locked.RootElement.GetProperty("components").EnumerateArray())
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, component.GetProperty("file").GetString()!));
            Assert.Equal(component.GetProperty("bytes").GetInt32(), bytes.Length);
            Assert.Equal(component.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
            string version = component.GetProperty("version").GetString()!;
            Assert.Matches(component.GetProperty("component").GetString() == "jinnangdai"
                ? @"jinnangdai-runtime-version:\s*" + Regex.Escape(version)
                : @"@version\s+" + Regex.Escape(version), Encoding.UTF8.GetString(bytes));
        }
    }

    [Theory]
    [InlineData("https://web.sanguosha.com", true)]
    [InlineData("https://game.4399iw2.com", false)]
    public async Task LogoutRemovesOnlyConfirmedAuthenticationKeys(string origin, bool official)
    {
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add("""
        const vm=require('node:vm'),assert=require('node:assert/strict');let input='';process.stdin.on('data',s=>input+=s);process.stdin.on('end',()=>{try{
            const d=JSON.parse(input), local=new Map([['$SGS_LOGIN_TOKEN','token'],['SGS_USERINFO_KEY','user'],['SGS_TICKET_FIRSTGET_TIME','1'],['jnd:plugins:v1','installed'],['skin','chosen']]), session=new Map([['wegame.qq.tab.v1','session'],['unrelated','retained']]);
            const result=vm.runInNewContext(d.script,{location:{origin:d.origin},localStorage:{getItem:k=>local.get(k),removeItem:k=>local.delete(k)},sessionStorage:{removeItem:k=>session.delete(k)}});
            assert.equal(local.has('$SGS_LOGIN_TOKEN'),!d.official);assert.equal(local.has('SGS_USERINFO_KEY'),!d.official);
            assert.equal(local.get('jnd:plugins:v1'),'installed');assert.equal(local.get('skin'),'chosen');
            assert.equal(session.has('wegame.qq.tab.v1'),false);assert.equal(session.get('unrelated'),'retained');
        }catch(e){console.error(e);process.exitCode=1}});
        """);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { origin, official, script = AuthenticationCleanupPolicy.PrepareLogoutScript }));
        process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(process.ExitCode == 0, await errors);
    }

    [Theory]
    [InlineData(".4399.com", "Pauth", true)]
    [InlineData(".4399.com", "Puser", true)]
    [InlineData("cas.dobest.cn", "CASTGC", true)]
    [InlineData(".4399.com", "skin", false)]
    [InlineData("evil4399.com", "Pauth", false)]
    [InlineData("qq.com", "unrelated", false)]
    public void LogoutCookieScopeKeepsUnrelatedPreferences(string domain, string name, bool expected)
        => Assert.Equal(expected, AuthenticationCleanupPolicy.IsAuthenticationCookie(domain, name));

    [Fact]
    public async Task DiagnosticsSubscribeToSceneTransitionsWithoutAccountPayloadsAndReleaseOnExit()
    {
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add("""
        const vm=require('node:vm'),assert=require('node:assert/strict');let source='';process.stdin.on('data',s=>source+=s);process.stdin.on('end',()=>{try{
            const events={}, messages=[];let scene, released=false;
            const c={__JND_REPORT_TOKEN:'doc',__JND_COMPONENT_SNAPSHOT:{runtimeVersion:'1.7.3',daxiaochaoVersion:'1.20.0'},
                chrome:{webview:{postMessage:m=>messages.push(m)}},
                document:{visibilityState:'visible',querySelector:()=>({}),addEventListener(){},removeEventListener(){}},
                addEventListener:(k,f)=>events[k]=f,removeEventListener:k=>delete events[k],
                __JND:{onGameViewSession:f=>{scene=f;return ()=>released=true},getGameViewSceneBridgeDiagnostics:()=>({ready:true,account:'private-user',token:'secret'}),
                    getOfficialCanvasInputDiagnostics:()=>({available:true,corrections:3}),getSkinVoiceRuntimeDiagnostics:()=>({available:true})}};
            c.window=c;vm.runInNewContext(source,c);
            scene({account:'private-user',token:'secret'});events.error({target:{}});events.unhandledrejection({reason:'secret'});
            assert(messages.some(m=>m.kind==='scene-transition'));assert(messages.some(m=>m.kind==='resource-failed'));
            assert.equal(messages[0].scene.available,true);assert(!JSON.stringify(messages).includes('private-user'));assert(!JSON.stringify(messages).includes('secret'));
            events.pagehide({persisted:false});assert(released);assert(!events.error);assert(!events.unhandledrejection);
        }catch(e){console.error(e);process.exitCode=1}});
        """);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(GameDiagnosticsScript.Install);
        process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(process.ExitCode == 0, await errors);
    }

    // Execute just the real public market module, isolated from the game and its network.
    // The decoder/table contract is pinned to the verified 1.7.3 SHA in the release lock.
    private static (string Module, string[] Table) MarketModule()
    {
        string code = File.ReadAllText(Path.Combine(Root(), "src-csharp", "Jinnangdai.Resources", "Payload", "jinnangdai.runtime.js"));
        Assert.Contains("jinnangdai-runtime-version: 1.7.3", code);
        string array = Regex.Match(code, @"function a0packetlane\(\)\{const \w+=(\[.*?\]);").Groups[1].Value;
        var encoded = JsonSerializer.Deserialize<string[]>(array)!;
        const string source = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+/";
        const string target = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        var decoded = encoded.Select(value =>
        {
            string base64 = new(value.Select(c => source.IndexOf(c) is var index && index >= 0 ? target[index] : c).ToArray());
            return Encoding.UTF8.GetString(Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '=')));
        }).ToArray();
        int marker = code.IndexOf("(11576)", StringComparison.Ordinal);
        int start = code.LastIndexOf("function(){", marker, StringComparison.Ordinal);
        int end = code.IndexOf("}(),function(){", marker, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start);
        Assert.Equal("jnd:plugins:v1", decoded[(11576 - 153 + 358) % decoded.Length]);
        return ("(" + code[start..(end + 1)] + ")()", decoded);
    }

    [Theory]
    [InlineData("events")]
    [InlineData("hydrate")]
    [InlineData("save-failure")]
    [InlineData("next-reload")]
    public async Task RealFrozenMarketApiPersistsExplicitChangesOnly(string scenario)
    {
        var contract = MarketModule();
        var snapshot = new MarketplaceSnapshot(5, new() {
            ["one"] = new("one", true, true, 3), ["removed"] = new("removed", false, true, 4)
        }, new());
        var removed = snapshot with { Plugins = new() { ["one"] = new("one", false, true, 6) } };
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e"); start.ArgumentList.Add(Harness);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { scenario, module = contract.Module, table = contract.Table,
            hydrate = MarketplaceBridgeScript.Hydrate(snapshot), remove = MarketplaceBridgeScript.Hydrate(removed), bridge = MarketplaceBridgeScript.Install }));
        process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (TimeoutException) { process.Kill(true); throw; }
        Assert.True(process.ExitCode == 0, await errors + await output);
    }

    private const string Harness = """
    const vm=require('node:vm'), assert=require('node:assert/strict');
    let input='';process.stdin.on('data',s=>input+=s);process.stdin.on('end',()=>{try{
        const d=JSON.parse(input);
        function page(hydrate) {
            const storage=new Map([['auth','private-account'],['jnd:plugins:v1',JSON.stringify({installed:{removed:true},pinned:{one:false},purge:{private:true},other:'account-preference'})]]);
            const messages=[], listeners={}, webListeners={};let runs=0;
            const c=vm.createContext({console, __JND:{}, __JND_REPORT_TOKEN:'document-one', __JND_RUNTIME_OWNER:{version:'1.7.3'},
                localStorage:{getItem:k=>storage.get(k)||null,setItem:(k,v)=>storage.set(k,v),removeItem:k=>storage.delete(k)},
                addEventListener:(k,f)=>(listeners[k]||=[]).push(f),
                chrome:{webview:{postMessage:m=>messages.push(m),addEventListener:(k,f)=>(webListeners[k]||=[]).push(f),removeEventListener(){}}},
                setTimeout(){throw Error('real market API should be ready')},clearTimeout(){},
                a0AUDittraiL:i=>d.table[(i-153+358)%d.table.length]});c.window=c;
            vm.runInContext(hydrate,c);vm.runInContext(d.module,c);
            const api=c.__JND.plugins;
            api.register({id:'one',name:'插件一',run(){runs++},defaultInstalled:false,setPinned(){}});
            api.register({id:'removed',name:'已卸载',run(){throw Error('tombstone was ignored')},defaultInstalled:false});
            vm.runInContext(d.bridge,c);
            return {c,api,storage,messages,get runs(){return runs},send:m=>(webListeners.message||[]).forEach(f=>f({data:m}))};
        }
        const p=page(d.hydrate), mutations=()=>p.messages.filter(m=>m.operation==='install'||m.operation==='uninstall');
        assert(Object.isFrozen(p.api));assert.equal(p.runs,1);assert.equal(p.api.get('removed').installed,false);
        if(d.scenario==='events') {
            p.api.pin('one',false);assert.equal(mutations().length,0);
            p.api.uninstall('one');assert.equal(mutations().at(-1).operation,'uninstall');
            assert.equal(p.api.get('one').state,'running');assert.equal(p.api.get('one').pendingReload,true);
            p.api.install('one');assert.equal(mutations().at(-1).operation,'install');
            const before=mutations().length;p.api.register({id:'new-default',name:'新模块',defaultInstalled:false,run(){}});
            p.api.install('unknown');assert.equal(mutations().length,before);
        } else if(d.scenario==='hydrate') {
            assert.equal(p.storage.get('auth'),'private-account');
            const state=JSON.parse(p.storage.get('jnd:plugins:v1'));
            assert.equal(state.other,'account-preference');assert.equal(state.pinned.one,false);assert.equal(state.purge.private,true);
        } else if(d.scenario==='save-failure') {
            p.api.uninstall('one');const change=mutations().at(-1);
            p.send({type:'jnd-market-result',documentToken:'document-one',requestId:change.requestId,error:'disk full'});
            assert.equal(JSON.parse(p.storage.get('jnd:plugins:v1')).installed.one,true);
        } else if(d.scenario==='next-reload') {
            const other=page(d.remove);assert.equal(other.runs,0);assert.equal(other.api.get('one').installed,false);
            assert.equal(p.api.get('one').installed,true);assert.equal(p.runs,1);
        }
        console.log('passed '+d.scenario);
    }catch(e){console.error(e);process.exitCode=1}});
    """;
}
