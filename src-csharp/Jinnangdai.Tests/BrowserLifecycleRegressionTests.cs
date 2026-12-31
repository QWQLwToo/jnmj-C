using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class BrowserLifecycleRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-lifetime-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    [Fact]
    public void NavigationInvalidatesOnlyDocumentCallbacks()
    {
        var view = new ViewLifetimeContext(); var old = view.Capture();
        view.BeginDocument();
        Assert.False(view.IsCurrent(old)); Assert.True(view.IsCurrent(old, document: false));
        view.ReplaceView(); Assert.False(view.IsCurrent(old, document: false));
        Assert.True(view.IsCurrent(view.Capture()));
    }

    [Fact]
    public void DuplicateCloseCannotReleaseViewTwice()
    {
        var view = new ViewLifetimeContext(); var stamp = view.Capture();
        Assert.True(view.TryClose()); var closed = view.Capture();
        Assert.False(view.TryClose()); Assert.Equal(closed, view.Capture());
        Assert.False(view.IsCurrent(stamp)); Assert.False(view.IsCurrent(closed));
    }

    [Fact]
    public async Task RetirementFailurePreservesIdentityAndRetriesOnlyIncompleteSteps()
    {
        var identity = new object();
        int first = 0, second = 0, third = 0;
        bool failSecond = true;
        var retirement = new Jinnangdai.Shell.Helpers.RetryableRetirement(identity,
            () => { first++; return Task.CompletedTask; },
            () =>
            {
                second++;
                if (failSecond) { failSecond = false; throw new InvalidOperationException("transient controller close failure"); }
                return Task.CompletedTask;
            },
            () => { third++; return Task.CompletedTask; });

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => retirement.RunAsync());
        Assert.Equal("transient controller close failure", failure.Message);
        Assert.Same(identity, retirement.Identity);
        Assert.Equal(1, retirement.CompletedSteps);
        Assert.Equal((1, 1, 0), (first, second, third));

        await retirement.RunAsync();
        Assert.Same(identity, retirement.Identity);
        Assert.Equal(3, retirement.CompletedSteps);
        Assert.Equal((1, 2, 1), (first, second, third));

        await retirement.RunAsync();
        Assert.Equal((1, 2, 1), (first, second, third));
    }

    [Fact]
    public Task WindowCloseRetriesFinalizationAfterRetirementFailure()
        => AssertCloseRetryAfterRetirementFailureAsync((flow, cleanupAlreadyRun) =>
        {
            var accepted = flow.TryBeginOrdinaryRequest(cleanupAlreadyRun, out var requestId);
            return (accepted, requestId);
        });

    [Fact]
    public Task RestartCloseRetriesFinalizationAfterRetirementFailure()
        => AssertCloseRetryAfterRetirementFailureAsync((flow, cleanupAlreadyRun) =>
        {
            var accepted = flow.TryBeginRestartRequest(cleanupAlreadyRun, out var requestId);
            return (accepted, requestId);
        });

    [Fact]
    public void RejectedRestartRequestDoesNotReleaseOrdinaryRequestInFlight()
    {
        var flow = new Jinnangdai.Shell.Helpers.WindowCloseFinalization();
        Assert.True(flow.TryBeginOrdinaryRequest(cleanupAlreadyRun: false, out var ordinaryRequestId));
        Assert.False(flow.TryBeginRestartRequest(cleanupAlreadyRun: true, out var rejectedRestartRequestId));
        Assert.Equal(0, rejectedRestartRequestId);
        Assert.True(flow.RequestInFlight);
        Assert.False(flow.NativeCloseReady);
        flow.ReleaseRequest(rejectedRestartRequestId);
        Assert.True(flow.RequestInFlight);
        flow.ReleaseRequest(ordinaryRequestId);
        Assert.False(flow.RequestInFlight);
    }

    [Fact]
    public async Task RestartWaitsForQueuedOrdinaryRequestFailureThenTakesOverAndCloses()
    {
        var flow = new Jinnangdai.Shell.Helpers.WindowCloseFinalization();
        using var closeGate = new SemaphoreSlim(1, 1);
        Assert.True(flow.TryBeginOrdinaryRequest(cleanupAlreadyRun: true, out var ordinaryRequestId));
        int retirementCalls = 0, nativeCloseCalls = 0, restartRuns = 0;

        var restart = flow.RunRestartRequestAsync(closeGate, () => true, async restartRequestId =>
        {
            restartRuns++;
            await flow.FinalizeAsync(restartRequestId,
                () => { retirementCalls++; return Task.CompletedTask; },
                markNativeCloseReady => { markNativeCloseReady(); nativeCloseCalls++; return Task.CompletedTask; });
        });
        Assert.False(restart.IsCompleted);
        Assert.Equal(0, restartRuns); // The ordinary close has the token but has not run from its queue yet.

        await Assert.ThrowsAsync<InvalidOperationException>(() => flow.FinalizeAsync(ordinaryRequestId,
            () => { retirementCalls++; throw new InvalidOperationException("transient ordinary retirement failure"); },
            _ => { nativeCloseCalls++; return Task.CompletedTask; }));
        await restart;

        Assert.Equal(2, retirementCalls);
        Assert.Equal(1, restartRuns);
        Assert.Equal(1, nativeCloseCalls);
        Assert.True(flow.NativeCloseReady);
        Assert.False(flow.RequestInFlight);
    }

    [Fact]
    public async Task RestartWaitsForQueuedOrdinaryRequestSuccessWithoutClosingTwice()
    {
        var flow = new Jinnangdai.Shell.Helpers.WindowCloseFinalization();
        using var closeGate = new SemaphoreSlim(1, 1);
        Assert.True(flow.TryBeginOrdinaryRequest(cleanupAlreadyRun: true, out var ordinaryRequestId));
        int nativeCloseCalls = 0, restartRuns = 0;

        var restart = flow.RunRestartRequestAsync(closeGate, () => true, async restartRequestId =>
        {
            restartRuns++;
            await flow.FinalizeAsync(restartRequestId, () => Task.CompletedTask,
                markNativeCloseReady => { markNativeCloseReady(); nativeCloseCalls++; return Task.CompletedTask; });
        });
        Assert.False(restart.IsCompleted);
        Assert.Equal(0, restartRuns);

        await flow.FinalizeAsync(ordinaryRequestId, () => Task.CompletedTask,
            markNativeCloseReady => { markNativeCloseReady(); nativeCloseCalls++; return Task.CompletedTask; });
        await restart;

        Assert.Equal(0, restartRuns);
        Assert.Equal(1, nativeCloseCalls);
        Assert.True(flow.NativeCloseReady);
        Assert.False(flow.RequestInFlight);
    }

    private static async Task AssertCloseRetryAfterRetirementFailureAsync(Func<Jinnangdai.Shell.Helpers.WindowCloseFinalization, bool, (bool Accepted, long RequestId)> beginRequest)
    {
        int retirementCalls = 0, nativeCloseCalls = 0;
        var flow = new Jinnangdai.Shell.Helpers.WindowCloseFinalization();
        var retirement = new Jinnangdai.Shell.Helpers.RetryableRetirement(new object(), () =>
        {
            if (++retirementCalls == 1) throw new InvalidOperationException("transient retirement failure");
            return Task.CompletedTask;
        });

        var firstRequest = beginRequest(flow, true);
        Assert.True(firstRequest.Accepted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => flow.FinalizeAsync(firstRequest.RequestId,
            retirement.RunAsync,
            _ =>
            {
                nativeCloseCalls++;
                return Task.CompletedTask;
            }));

        Assert.True(flow.CleanupAlreadyRun);
        Assert.False(flow.RequestInFlight);
        Assert.False(flow.NativeCloseReady);
        Assert.Equal(0, nativeCloseCalls);
        var retryRequest = beginRequest(flow, true);
        Assert.True(retryRequest.Accepted);
        Assert.NotEqual(firstRequest.RequestId, retryRequest.RequestId);
        Assert.True(flow.RequestInFlight);

        await flow.FinalizeAsync(retryRequest.RequestId, retirement.RunAsync, markNativeCloseReady =>
        {
            markNativeCloseReady();
            nativeCloseCalls++;
            return Task.CompletedTask;
        });
        Assert.Equal(2, retirementCalls);
        Assert.True(flow.NativeCloseReady);
        Assert.False(flow.RequestInFlight);
        Assert.Equal(1, nativeCloseCalls);
    }

    [Fact]
    public void SafeRetryIsLocalAndSurvivesControllerReplacement()
    {
        var a = new ViewLifetimeContext(); var b = new ViewLifetimeContext();
        a.SuppressExternalScripts(true); a.ReplaceView(); a.BeginDocument();
        Assert.True(a.ExternalScriptsSuppressed); Assert.False(b.ExternalScriptsSuppressed);
        a.SuppressExternalScripts(false); Assert.False(a.ExternalScriptsSuppressed);
    }

    [Fact]
    public void ManualRetryResetsRecoveryBudget()
    {
        var policy = new TabRecoveryPolicy(); var now = DateTimeOffset.UtcNow;
        for (int i = 0; i < 2; i++) { Assert.True(policy.TryBegin(now, out _)); policy.Complete(); }
        Assert.False(policy.TryBegin(now, out _)); policy.Reset();
        Assert.True(policy.TryBegin(now, out var delay)); Assert.Equal(TimeSpan.FromSeconds(1), delay);
    }

    [Fact]
    public async Task StorageChangesAreOrderedDurableAndIsolated()
    {
        var storage = new GmStorageHost(_root); var changes = new List<GmStorageChange>();
        storage.Changed += changes.Add;
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => storage.SetValueAsync(2, "custom-a", "value", i, "parent")));
        Assert.Equal(Enumerable.Range(0, 20), changes.Select(c => (int)c.NewValue!));
        Assert.All(changes, c => { Assert.Equal(2, c.Slot); Assert.Equal("custom-a", c.ScriptId); Assert.Equal("parent", c.Source); });
        Assert.Empty(storage.GetAll(1, "custom-a")); Assert.Empty(storage.GetAll(2, "custom-b"));
        var reloaded = new GmStorageHost(_root);
        Assert.Equal(19, ((JsonElement)reloaded.GetValue(2, "custom-a", "value", null)!).GetInt32());
        await storage.DeleteValueAsync(2, "custom-a", "value", "child");
        Assert.True(changes[^1].Removed); Assert.Equal(19, changes[^1].OldValue);
        await storage.DeleteValueAsync(2, "custom-a", "value"); Assert.Equal(21, changes.Count);
    }

    [Fact]
    public async Task CancelledDocumentCannotWriteStorage()
    {
        var storage = new GmStorageHost(_root); using var stop = new CancellationTokenSource(); stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.SetValueAsync(1, "custom-a", "value", 1, cancellation: stop.Token));
        Assert.Empty(storage.GetAll(1, "custom-a"));
    }

    [Fact]
    public void IdenticalPluginStatusDoesNotKeepRefreshingUi()
    {
        var workspace = new PluginWorkspace(); int changes = 0;
        workspace.Register("page", "fixture", true); workspace.Changed += () => changes++;
        for (int i = 0; i < 100; i++) workspace.Report("page", new("a", "1", "执行异常", "repeat", ["menu"]));
        Assert.Equal(1, changes);
        workspace.Report("page", new("a", "1", "正在运行")); Assert.Equal(2, changes);
        workspace.Forget("page"); workspace.Report("page", new("a", "1", "late")); Assert.Empty(workspace.Pages);
    }

    [Theory]
    [InlineData("code-first")]
    [InlineData("state-first")]
    [InlineData("listeners")]
    [InlineData("close-handle")]
    [InlineData("callback-error")]
    [InlineData("pagehide")]
    [InlineData("identity-poll")]
    public async Task UserscriptCompatibilityRunsInJavascript(string mode)
    {
        var plugin = new PluginMeta { Id = "one", Version = "1", RunAt = "document-start", Match = ["<all_urls>"],
            Grants = ["GM_getValue", "GM_setValue", "GM_deleteValue", "GM_addValueChangeListener", "GM_removeValueChangeListener", "GM_openInTab", "GM_registerMenuCommand", "GM_xmlhttpRequest"],
            Code = """
            window.saved=GM_getValue('initial');window.changes=[];
            window.listen=GM_addValueChangeListener('value',(...args)=>window.changes.push(args));
            window.remove=()=>GM_removeValueChangeListener(window.listen);
            window.write=v=>GM_setValue('value',v);window.erase=()=>GM_deleteValue('value');
            window.open=()=>GM_openInTab('/auth',{active:false,setParent:true});
            GM_registerMenuCommand('Fail',async()=>{throw Error('menu-failure')});
            window.xhr=()=>GM_xmlhttpRequest({url:'https://fixture.test/api',onload:async()=>{throw Error('xhr-failure')}});
            """ };
        if (mode == "identity-poll")
        {
            plugin.Version = "1.4.9";
            plugin.Code += """
            const page=window;
            const installNotifyHook = () => {
              if(!page.Sgs){
                if(!page.__SGS_GAME_IDENTITY_NOTIFY_TIMER__){
                  const poll=()=>{
                    page.__SGS_GAME_IDENTITY_NOTIFY_TIMER__ = 0;
                    if (installNotifyHook()) return;
                    page.__SGS_GAME_IDENTITY_NOTIFY_TIMER__ = setTimeout(poll, 250);
                  };
                  page.__SGS_GAME_IDENTITY_NOTIFY_TIMER__ = setTimeout(poll, 250);
                }
                return false;
              }
              return true;
            };
            installNotifyHook();
            """;
            Assert.True(CustomPluginCompatibilityPolicy.NeedsIdentityPollCoalescing(plugin));
            plugin.Version = "1.4.10"; Assert.False(CustomPluginCompatibilityPolicy.NeedsIdentityPollCoalescing(plugin));
            plugin.Version = "1.4.9";
        }
        var storage = new GmStorageHost(_root); storage.SetValue(1, "custom-one", "initial", 42);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-e"); start.ArgumentList.Add(Javascript);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { mode, code = CustomPluginScript.BuildCode([plugin]), state = CustomPluginScript.BuildStorageInitialization([plugin], 1, storage) }));
        process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15)); }
        catch { process.Kill(true); throw; }
        Assert.True(process.ExitCode == 0, await errors + await output);
    }

    private const string Javascript = """
    const vm=require('node:vm'),assert=require('node:assert/strict');let input='';process.stdin.on('data',x=>input+=x);
    process.stdin.on('end',async()=>{try{
      const d=JSON.parse(input),messages=[],events={},timers=new Map();let receive,n=0;
      const c=vm.createContext({URL,structuredClone,location:new URL('https://fixture.test/index'),document:{readyState:'complete'},
        setTimeout:(f)=>{timers.set(++n,f);return n},clearTimeout:i=>timers.delete(i),
        addEventListener:(k,f)=>(events[k]||=[]).push(f),removeEventListener(){},
        chrome:{webview:{postMessage:m=>messages.push(structuredClone(m)),addEventListener:(k,f)=>receive=f,removeEventListener:()=>receive=null}}});
      c.window=c;c.self=c;c.top=c;
      for(const code of d.mode==='code-first'?[d.code,d.state]:[d.state,d.code])vm.runInContext(code,c);
      const send=m=>receive?.({data:{type:'jnd-custom-result',token:c.__JND_CUSTOM.token,id:'one',...m}});
      const settle=()=>new Promise(r=>setImmediate(r));
      const ack=()=>messages.filter(m=>m.requestId).forEach(m=>send({requestId:m.requestId,value:true}));
      assert.equal(c.saved,42);vm.runInContext(d.code,c);assert.equal(messages.filter(m=>m.action==='state'&&m.state==='正在运行').length,1);
      if(d.mode==='listeners'){
        c.write(7);assert.equal(c.changes[0][3],false);assert.equal(c.changes[0][2],7);
        send({change:true,key:'value',value:9,source:'child'});assert.equal(c.changes[1][1],7);assert.equal(c.changes[1][3],true);
        send({change:true,key:'value',value:99,source:c.__JND_CUSTOM.token});assert.equal(c.changes.length,2);
        send({id:'other',change:true,key:'value',value:55,source:'child'});assert.equal(c.changes.length,2);
        send({change:true,key:'value',removed:true,source:'child'});assert.equal(c.changes[2][2],undefined);
        c.remove();send({change:true,key:'value',value:10,source:'child'});assert.equal(c.changes.length,3);ack();
      }
      if(d.mode==='close-handle'){
        const h=c.open();h.close();h.close();const open=messages.find(m=>m.action==='openTab');
        assert.equal(open.active,false);assert.equal(open.setParent,true);assert.equal(messages.filter(m=>m.action==='closeTab').length,1);
        let closed=0;h.onclose=()=>closed++;send({closed:true,handle:open.handle});send({closed:true,handle:open.handle});
        assert.equal(h.closed,true);assert.equal(closed,1);ack();
      }
      if(d.mode==='callback-error'){
        send({command:'Fail'});c.xhr();const request=messages.find(m=>m.action==='xhr');
        send({requestId:request.requestId,value:{kind:'load',responseText:'ok'}});await settle();
        assert(messages.some(m=>m.error==='menu-failure'));assert(messages.some(m=>m.error==='xhr-failure'));
      }
      if(d.mode==='pagehide'){
        const h=c.open();c.write(1);ack();await settle();events.pagehide[0]({persisted:false});
        assert.equal(receive,null);assert.equal(timers.size,0);assert.equal(c.__JND_CUSTOM_BOOT,undefined);
      }
      if(d.mode==='identity-poll'){
        const original=c.setTimeout;
        for(let i=0;i<100;i++){
          assert.equal(timers.size,1);const [id,callback]=timers.entries().next().value;timers.delete(id);callback();
        }
        c.Sgs={};const [id,callback]=timers.entries().next().value;timers.delete(id);callback();
        assert.equal(timers.size,0);assert.equal(c.setTimeout,original);
      }
      await settle();console.log('passed '+d.mode);
    }catch(e){console.error(e);process.exitCode=1;}});
    """;
}
