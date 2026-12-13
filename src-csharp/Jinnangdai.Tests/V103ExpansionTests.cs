using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V103ExpansionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "jnd-expansion-" + Guid.NewGuid().ToString("N"));
    public V103ExpansionTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void ThemeDefaultsAndInvalidChoicesMigrate()
    {
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{}"); var settings = new SettingsService(path).Current;
        Assert.Equal("HeroUI", settings.UiStyle); Assert.Equal("System", settings.UiThemeMode); Assert.True(settings.UiAnimationsEnabled);
        File.WriteAllText(path, "{\"UiStyle\":\"unknown\",\"UiThemeMode\":null,\"UiAnimationsEnabled\":false}");
        settings = new SettingsService(path).Current;
        Assert.Equal("HeroUI", settings.UiStyle); Assert.Equal("System", settings.UiThemeMode); Assert.False(settings.UiAnimationsEnabled);
    }

    [Theory]
    [InlineData("https://*.sanguosha.com/*", "https://sanguosha.com/x/pc/", true)]
    [InlineData("https://*.sanguosha.com/*", "https://evil-sanguosha.com/x/pc/", false)]
    [InlineData("/https:\\/\\/web\\.sanguosha\\.com\\/x\\//", "https://web.sanguosha.com/x/pc/", true)]
    [InlineData("<all_urls>", "file:///private/file.js", false)]
    public void MatchingRules(string pattern, string url, bool expected) => Assert.Equal(expected, PluginStore.MatchesUrl(new[] { pattern }, url));

    private const string Header = "// ==UserScript==\n// @name Example\n// @version 1.0.0\n";

    [Fact]
    public void ParseAllSupportedDeclarations()
    {
        var meta = PluginStore.ParseHeader(Header + "// @match https://*.sanguosha.com/*\n// @exclude *login*\n// @exclude-match https://example.com/*\n// @noframes\n// @run-at document-start\n// @grant GM.getValue\n// @connect example.com\n// @require https://example.com/dep.js\n// @resource logo https://example.com/logo.png\n// @downloadURL https://example.com/main.js\n// ==/UserScript==\n");
        Assert.Equal("document-start", meta.RunAt); Assert.True(meta.NoFrames); Assert.Equal(2, meta.Exclude.Count);
        Assert.Contains("GM.getValue", meta.Grants); Assert.Single(meta.Requires); Assert.Single(meta.Resources);
        Assert.EndsWith("/main.js", meta.DownloadUrl);
        Assert.Throws<FormatException>(() => PluginStore.ParseHeader(Header + "// @run-at unknown\n// ==/UserScript=="));
    }

    [Fact]
    public async Task PlainScriptsAndLegacyIndexesRemainGameOnly()
    {
        string source = Path.Combine(_dir, "plain.js"); File.WriteAllText(source, "window.plain=true");
        var store = new PluginStore(Path.Combine(_dir, "plugins")); var result = await store.InstallAsync(source);
        Assert.Empty(result.meta.Match); store.SetEnabled(result.meta.Id, false);
        File.WriteAllText(source, "window.plain=2"); await store.InstallAsync(source, result.meta.Id);
        Assert.False(store.List().Single().Enabled);
        store.SetEnabled(result.meta.Id, true);
        Assert.Empty(store.GetStartupRecords().Single().Value.Match);
    }

    [Fact]
    public async Task CredentialReadingScriptIsRejectedAndLegacyInstallIsDisabledBeforeInjection()
    {
        string source = Path.Combine(_dir, "unsafe.js");
        File.WriteAllText(source, "document.querySelector('input[name=password]').value");
        var newStore = new PluginStore(Path.Combine(_dir, "new-plugins"));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => newStore.InstallAsync(source));
        Assert.Contains("检测到脚本可能读取登录表单字段", error.Message);
        Assert.Empty(newStore.List());

        string legacyDir = Path.Combine(_dir, "legacy-plugins");
        Directory.CreateDirectory(legacyDir);
        string legacyCode = "document.cookie";
        File.WriteAllText(Path.Combine(legacyDir, "legacy.user.js"), legacyCode);
        File.WriteAllText(Path.Combine(legacyDir, "index.json"), JsonSerializer.Serialize(new[]
        {
            new PluginMeta { Id = "legacy", Name = "Legacy", Code = legacyCode, Enabled = true, UpdatedAt = 1 }
        }));

        var legacyStore = new PluginStore(legacyDir);
        legacyStore.PreflightCredentialAccess();
        Assert.False(legacyStore.List().Single().Enabled);
        Assert.Contains(CustomPluginCredentialPolicy.BlockedNotePrefix, legacyStore.List().Single().Note);
        Assert.Empty(legacyStore.GetStartupRecords());
    }

    [Fact]
    public void MissingOrMalformedEnabledPluginsAreDisabledAndSkipped()
    {
        string legacyDir = Path.Combine(_dir, "broken-plugins");
        Directory.CreateDirectory(legacyDir);
        File.WriteAllText(Path.Combine(legacyDir, "malformed.user.js"), Header + "// @run-at unknown\n// ==/UserScript==");
        File.WriteAllText(Path.Combine(legacyDir, "index.json"), JsonSerializer.Serialize(new[]
        {
            new PluginMeta { Id = "missing", Name = "Missing", Code = "window.stale=true", Enabled = true, UpdatedAt = 1 },
            new PluginMeta { Id = "malformed", Name = "Malformed", Code = "window.stale=true", Enabled = true, UpdatedAt = 1 }
        }));

        var store = new PluginStore(legacyDir);
        Assert.Empty(store.GetStartupRecords());
        Assert.All(store.List(), plugin =>
        {
            Assert.False(plugin.Enabled);
            Assert.Contains(CustomPluginCredentialPolicy.BlockedNotePrefix, plugin.Note);
        });
    }

    [Fact]
    public async Task DependenciesArePreparedTransactionallyAndUpdateKeepsIdentity()
    {
        string version = "1.0.0"; bool badDependency = false;
        var handler = new Handler(request => new(HttpStatusCode.OK)
        {
            Content = new StringContent(request.RequestUri!.AbsolutePath.EndsWith("dep.js") ? "window.dep=1;" :
                Header.Replace("1.0.0", version) + "// @require " + (badDependency ? "http://example.com/dep.js" : "https://example.com/dep.js") + "\n// @resource text https://example.com/dep.js\n// ==/UserScript==\nwindow.body=1;")
        });
        var store = new PluginStore(Path.Combine(_dir, "plugins"), new HttpClient(handler));
        var first = await store.InstallAsync("https://example.com/main.js"); store.SetEnabled(first.meta.Id, false);
        version = "1.1.0"; var updated = await store.UpdateAsync(first.meta.Id);
        Assert.True(updated.updated); Assert.Equal(first.meta.Id, updated.meta.Id); Assert.False(updated.meta.Enabled);
        Assert.Contains("window.dep", updated.meta.DependencyCode); Assert.Single(updated.meta.ResourceData);
        version = "1.2.0"; badDependency = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => store.UpdateAsync(first.meta.Id));
        Assert.Equal("1.1.0", new PluginStore(Path.Combine(_dir, "plugins")).List().Single().Version);
    }

    [Fact]
    public async Task VersionMismatchDoesNotCommitAndCorruptIndexCannotBeOverwritten()
    {
        int calls = 0;
        var store = new PluginStore(Path.Combine(_dir, "plugins"), new HttpClient(new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent(Header.Replace("1.0.0", ++calls == 2 ? "2.0.0" : "1.0.0") + "// ==/UserScript==\n") })));
        await store.InstallAsync("https://example.com/main.js");
        await Assert.ThrowsAsync<InvalidDataException>(() => store.UpdateAsync("main"));
        Assert.Equal("1.0.0", store.List().Single().Version);
        string broken = Path.Combine(_dir, "broken"); Directory.CreateDirectory(broken); File.WriteAllText(Path.Combine(broken, "index.json"), "bad-json");
        var unreadable = new PluginStore(broken);
        Assert.NotNull(unreadable.LastReadError);
        Assert.Throws<InvalidDataException>(() => unreadable.Remove("one"));
        Assert.Equal("bad-json", File.ReadAllText(Path.Combine(broken, "index.json")));
    }

    [Fact]
    public void MarketplaceCatalogMetadataAndTombstonesStayShared()
    {
        string path = Path.Combine(_dir, "market.json"); var first = new MarketplaceInstallStore(path);
        first.UpdateCatalog("1.7.3", new Dictionary<string, MarketplaceCatalogEntry> { ["one"] = new("One", "2.0", "Description") });
        first.SetInstalled("one", true); var other = new MarketplaceInstallStore(path);
        Assert.Equal("2.0", other.Read().Plugins["one"].Version);
        other.SetInstalled("one", false);
        first.Migrate("old", new Dictionary<string, bool> { ["one"] = true });
        Assert.False(first.Read().Plugins["one"].Installed); Assert.Equal("Description", first.Read().Plugins["one"].Description);
        first.UpdateCatalog("1.7.2", new Dictionary<string, string>());
        Assert.True(first.Read().Plugins["one"].Available);
    }

    [Fact]
    public void WorkspaceRequestsOnlyExplicitSelectedPages()
    {
        var workspace = new PluginWorkspace(); var commands = new List<PluginPageCommand>(); workspace.Command += commands.Add;
        workspace.Register("one", "One", true); workspace.Register("two", "Two", false);
        workspace.Report("one", new("test", "1", "正在运行"));
        Assert.Empty(commands);
        workspace.Request(new("one", "reload")); Assert.Single(commands); Assert.Equal("one", commands[0].PageId);
        workspace.Forget("one"); workspace.Request(new("one", "reload")); Assert.Single(commands); Assert.Single(workspace.Pages);
    }

    [Fact]
    public void AccountSummaryDoesNotDecryptPasswordAndRejectsWrongIdentity()
    {
        string path = Path.Combine(_dir, "credentials.json"); var store = new CredentialStore(path);
        Assert.True(store.Set("guanfu", "account", "secret", uid: "uid1"));
        store.UpdateIdentity("guanfu", "account", "Wrong", "uid2");
        Assert.Equal("", store.ListSummaries("guanfu").Single().Nick);
        store.UpdateIdentity("guanfu", "account", "Correct", "uid1");
        var summary = store.ListSummaries("guanfu").Single(); Assert.Equal("Correct", summary.Nick);
        string serialized = JsonSerializer.Serialize(summary); Assert.DoesNotContain("secret", serialized); Assert.DoesNotContain("Password", serialized);
        Assert.Null(typeof(CredentialStore.AccountSummary).GetProperty("Password"));
    }

    [Fact]
    public async Task CacheMissNeverUsesHostHttpAndBrowserResponseBecomesHit()
    {
        var handler = new Handler(_ => throw new InvalidOperationException("Must not download"));
        var cache = new SharedAssetCache(Path.Combine(_dir, "cache"), new HttpClient(handler));
        var uri = new Uri("https://web.sanguosha.com/assets/test.png");
        Assert.Null(await cache.OpenCachedAsync(uri)); Assert.Equal(0, handler.Calls);
        var headers = Headers();
        Assert.True(await cache.ObserveResponseAsync(uri, 200, headers, () => Task.FromResult<Stream?>(new MemoryStream(new byte[] { 1, 2, 3 }))));
        using var content = (await cache.OpenCachedAsync(uri))!.Content; Assert.Equal(3, content.Length); Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("Cache-Control", "private, max-age=60")]
    [InlineData("Cache-Control", "public, no-cache, max-age=60")]
    [InlineData("Age", "120")]
    [InlineData("Set-Cookie", "sid=abc")]
    [InlineData("Content-Type", "application/json")]
    public async Task UnsafeOrExpiredResponsesAreNotCached(string name, string value)
    {
        var cache = new SharedAssetCache(Path.Combine(_dir, "cache")); var headers = Headers(); headers[name] = value;
        bool read = false;
        Assert.False(await cache.ObserveResponseAsync(new Uri("https://web.sanguosha.com/assets/test.png"), 200, headers, () => { read = true; return Task.FromResult<Stream?>(new MemoryStream(new byte[] { 1, 2, 3 })); }));
        if (name != "Age") Assert.False(read);
    }

    private static Dictionary<string, string> Headers() => new(StringComparer.OrdinalIgnoreCase) { ["Cache-Control"] = "public, max-age=60", ["Content-Type"] = "image/png", ["Content-Length"] = "3" };
    [Fact]
    public async Task ObservedResponseCancellationAndTruncationLeaveNoPartialHit()
    {
        var cache = new SharedAssetCache(Path.Combine(_dir, "cache"));
        var uri = new Uri("https://web.sanguosha.com/assets/cancel.png");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.False(await cache.ObserveResponseAsync(uri, 200, Headers(), () => Task.FromResult<Stream?>(new MemoryStream(new byte[] { 1, 2, 3 })), cancellation.Token));
        Assert.False(await cache.ObserveResponseAsync(uri, 200, Headers(), () => Task.FromResult<Stream?>(new MemoryStream(new byte[] { 1 }))));
        Assert.Null(await cache.OpenCachedAsync(uri));
        Assert.False(File.Exists(cache.GetCachePath(uri)));
    }

    [Theory]
    [InlineData("example.com", "api.example.com", true)]
    [InlineData("example.com", "evil-example.com", false)]
    [InlineData("unrelated.com", "web.sanguosha.com", false)]
    [InlineData("*", "web.sanguosha.com", true)]
    public void CustomRequestsUseOnlyDeclaredHosts(string allowed, string host, bool expected) => Assert.Equal(expected, GmRequestHost.DeclaredHostAllowed(host, new[] { allowed }));

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) { Calls++; return Task.FromResult(respond(request)); }
    }

    [Theory]
    [InlineData("timing")]
    [InlineData("matching")]
    [InlineData("permissions")]
    [InlineData("resources")]
    [InlineData("menus")]
    [InlineData("xhr")]
    [InlineData("isolation")]
    public async Task IndependentUserscriptsExecuteInRealJavascript(string mode)
    {
        var storage = new GmStorageHost(Path.Combine(_dir, "gm"));
        storage.SetValue(1, "custom-one", "saved", "one-account");
        storage.SetValue(2, "custom-one", "saved", "other-account");
        PluginMeta Make(string id, string code, string runAt = "document-idle", params string[] grants) => new() { Id = id, Version = "1.0.0", Name = id, Code = code, RunAt = runAt, Grants = grants.ToList() };
        var records = mode switch
        {
            "timing" => new[] { Make("start", "window.order.push('start')", "document-start"), Make("end", "window.order.push('end')", "document-end"), Make("idle", "window.order.push('idle')") },
            "matching" => new[] { Make("default", "window.order.push('default')"), new PluginMeta { Id = "explicit", Code = "window.order.push('explicit')", Match = new() { "https://*.sanguosha.com/*" }, Exclude = new() { "*blocked*" }, NoFrames = true } },
            "permissions" => new[] { Make("none", "if(typeof GM_getValue!=='undefined')throw Error('leak');window.order.push('none')"), Make("unsupported", "throw Error('must not run')", "document-idle", "GM_download"), Make("failure", "throw Error('expected')") },
            "resources" => new[] { new PluginMeta { Id = "resource", Code = "if(window.dependency!==7)throw Error('order');window.resourceText=GM_getResourceText('text');window.resourceUrl=GM_getResourceURL('text');", DependencyCode = "window.dependency=7;", Resources = new() { ["text"] = "https://example.com/a.txt" }, ResourceData = new() { ["text"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("资源")) }, Grants = new() { "GM_getResourceText", "GM_getResourceURL" } }, new PluginMeta { Id = "missing", Requires = new() { "https://example.com/absent.js" }, Code = "throw Error('must not run')" } },
            "menus" => new[] { Make("one", "GM_registerMenuCommand('Settings',()=>window.clicked=true)", "document-idle", "GM_registerMenuCommand") },
            "xhr" => new[] { Make("one", "GM_xmlhttpRequest({url:'https://example.com/api',onload:r=>window.response=r.responseText});GM.xmlHttpRequest({url:'https://example.com/fail'}).catch(e=>window.rejected=true);", "document-idle", "GM_xmlhttpRequest", "GM.xmlHttpRequest") },
            _ => new[] { Make("one", "window.saved=GM_getValue('saved');GM_setValue('new',123)", "document-idle", "GM_getValue", "GM_setValue") }
        };
        string script = CustomPluginScript.Build(records, 1, storage);
        string other = CustomPluginScript.Build(records, 2, storage);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e"); start.ArgumentList.Add(Javascript);
        using var process = Process.Start(start)!; var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script, other, mode })); process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        Assert.True(process.ExitCode == 0, await errors + await output);
    }

    private const string Javascript = """
    const vm=require('node:vm'),assert=require('node:assert/strict');let text='';process.stdin.on('data',d=>text+=d);
    process.stdin.on('end',async()=>{try{
      const data=JSON.parse(text);
      function create(url='https://web.sanguosha.com/x/pc/index.html',frame=false,code=data.script){
        const messages=[],events={},timers=[];let receive;
        const c=vm.createContext({URL,TextDecoder,Uint8Array,atob,Blob,structuredClone,order:[],location:new URL(url),GM_getValue:()=>{throw Error('privileged')},
          document:{readyState:'loading',addEventListener:(n,f)=>(events[n]||=[]).push(f),head:{appendChild(){}},createElement:()=>({})},
          chrome:{webview:{postMessage:m=>messages.push(structuredClone(m)),addEventListener:(n,f)=>receive=f,removeEventListener(){}}},
          setTimeout:(f,d)=>{timers.push({f,d});return timers.length},clearTimeout(){},addEventListener:(n,f)=>(events[n]||=[]).push(f)});
        c.window=c;c.self=c;c.top=frame?{}:c;vm.runInContext(code,c);
        return {c,messages,events,send:m=>receive({data:m}),ready(){events.DOMContentLoaded?.forEach(f=>f());timers.filter(t=>t.d===0).forEach(t=>t.f())}};
      }
      let a=create();
      if(data.mode==='timing'){assert.deepEqual([...a.c.order],['start']);a.ready();assert.deepEqual([...a.c.order],['start','end','idle']);vm.runInContext(data.script,a.c);assert.equal(a.c.order.length,3);}
      else if(data.mode==='matching'){a.ready();assert.deepEqual([...a.c.order],['default','explicit']);let b=create('https://sanguosha.com/login/x/index');b.ready();assert.deepEqual([...b.c.order],['explicit']);let f=create(undefined,true);f.ready();assert.deepEqual([...f.c.order],['default']);let x=create('https://sanguosha.com/blocked');x.ready();assert.equal(x.c.order.length,0);}
      else {a.ready();
        if(data.mode==='permissions'){assert.equal(a.c.order[0],'none');assert(a.messages.some(m=>m.state==='权限不支持'));assert(a.messages.some(m=>m.state==='执行异常'));}
        if(data.mode==='resources'){assert.equal(a.c.resourceText,'资源');assert(a.c.resourceUrl.startsWith('data:text/plain'));assert(a.messages.some(m=>m.state==='依赖失败'));}
        if(data.mode==='menus'){a.send({type:'jnd-custom-result',token:a.c.__JND_CUSTOM.token,id:'one',command:'Settings'});assert(a.c.clicked);}
        if(data.mode==='xhr'){const requests=a.messages.filter(m=>m.action==='xhr');assert.equal(requests.length,2);assert(!('onload' in requests[0].details));for(const m of requests)a.send({type:'jnd-custom-result',token:m.token,requestId:m.requestId,value:m===requests[0]?{kind:'load',responseText:'success'}:{kind:'error',error:'expected'}});await new Promise(r=>setImmediate(r));assert.equal(a.c.response,'success');assert(a.c.rejected);}
        if(data.mode==='isolation'){assert.equal(a.c.saved,'one-account');const b=create(undefined,false,data.other);b.ready();assert.equal(b.c.saved,'other-account');assert(a.messages.some(m=>m.action==='set'&&m.key==='new'&&m.value===123));}
      }
      console.log('passed '+data.mode);
    }catch(e){console.error(e);process.exitCode=1;}});
    """;
}
