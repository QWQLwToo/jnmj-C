#if DEBUG
using Jinnangdai.Common.Models;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Views;
using System.Reflection;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Jinnangdai.Shell.Helpers;

// Real HWND/WebView and production bridge; controlled, network-free backend.
// No installer, input injection, foreground assertion, memory trim or GC.
internal static class HeroPreloadSmoke
{
    internal static async Task VerifyTerminalAsync(SettingsWindow owner, List<string> report)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var surfaceField = typeof(SettingsWindow).GetField("_heroTerminalSurface", flags)!;
        if (surfaceField.GetValue(owner) != null) throw new Exception("Terminal was not cold before preparation");
        // A pre-cancelled preparation must not expose a host or retire another wait.
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try { await owner.PrepareHeroTerminalAsync(cancelled.Token); throw new Exception("Terminal ignored pre-cancel"); }
            catch (OperationCanceledException) { }
        }
        var first = owner.PrepareHeroTerminalAsync();
        var second = owner.PrepareHeroTerminalAsync();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(25));
        var terminal = (HeroWebSurface)surfaceField.GetValue(owner)!;
        var dock = (SettingsTerminalDock)typeof(SettingsWindow).GetField("_statusDock", flags)!.GetValue(owner)!;
        var core = terminal.Core ?? throw new Exception("Cold terminal has no core");
        int navigations = (int)typeof(HeroWebSurface).GetField("_navigationCount", flags)!.GetValue(terminal)!;
        if (dock.IsVisible) throw new Exception("Terminal preparation exposed a closed dock");
        for (int cycle = 0; cycle < 20; cycle++)
        {
            dock.SetExpanded(true);
            await owner.PrepareHeroTerminalAsync();
            dock.SetExpanded(false);
        }
        await Task.Delay(1200);
        if (!core.IsSuspended || dock.IsVisible) throw new Exception("Hidden terminal did not suspend");
        dock.SetExpanded(true);
        if (core.IsSuspended) throw new Exception("Terminal reopen did not resume");
        if (!ReferenceEquals(terminal, surfaceField.GetValue(owner)) ||
            navigations != (int)typeof(HeroWebSurface).GetField("_navigationCount", flags)!.GetValue(terminal)!)
            throw new Exception("Terminal reopen rebuilt or navigated its surface");
        dock.SetExpanded(false);
        // Controlled first-paint gate exercises hide/cancel/dispose without a
        // renderer race or a synthetic timeout; production dock code is used.
        using (var pendingDock = new SettingsTerminalDock(owner, new Grid(), _ => { }))
        {
            var pendingPaint = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stop = new CancellationTokenSource();
            var preparation = pendingDock.PrepareAsync(pendingPaint.Task, stop.Token);
            pendingDock.SetExpanded(true); pendingDock.SetExpanded(false);
            stop.Cancel();
            try { await preparation; throw new Exception("Pending terminal ignored cancellation"); }
            catch (OperationCanceledException) { }
            if (pendingDock.IsVisible) throw new Exception("Cancelled preparation left terminal visible");
            var disposal = pendingDock.PrepareAsync(pendingPaint.Task);
            pendingDock.Dispose();
            try { await disposal.WaitAsync(TimeSpan.FromSeconds(2)); throw new Exception("Disposed dock left preparation active"); }
            catch (OperationCanceledException) { }
        }
        report.Add("TERMINAL cold pre-cancel, concurrent prepare joins, reopen20 same WebView/navigation count; hidden suspend and resume. Direct production dock calls, not physical input.");
        report.Add("TERMINAL controlled pending paint: rapid expand/collapse + cancel leaves no visible HWND; dispose cancels pending preparation immediately.");
    }

    internal static async Task VerifySplashAsync(List<string> report, string output)
    {
        var splash = new StartupSplash();
        splash.ApplyInitializedTheme();
        bool closed = false;
        splash.Closed += (_, _) => closed = true;
        var coordinator = new StartupCoordinator();
        var order = new List<string>();
        coordinator.Register(new("first", "模块一已准备", [], context => { order.Add("first"); context.Report(StartupReadiness.SurfaceReady); return Task.CompletedTask; }));
        coordinator.Register(new("second", "模块二已准备", ["first"], context => { order.Add("second"); context.Report(StartupReadiness.SurfaceReady); return Task.CompletedTask; }));
        splash.SetStartupSnapshots(coordinator.Generation, coordinator.Snapshot);
        splash.AppWindow.Move(new(-20000, -20000)); splash.AppWindow.Show(false);
        try
        {
            // The first host snapshot must precede the first paint acknowledgement;
            // this is the same ordering used by App.StartAsync.
            await splash.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
            var core = splash.SmokeSurface.Core ?? throw new InvalidOperationException("Splash HeroUI WebView not ready");
            async Task Until(string script, string stage)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (await core.ExecuteScriptAsync(script) != "true")
                { if (watch.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException(stage); await Task.Delay(30); }
            }
            async Task Capture(string name)
            {
                var state = await core.ExecuteScriptAsync("({text:document.body.innerText,active:document.activeElement?.getAttribute('aria-label')||document.activeElement?.textContent||'',progress:document.querySelector('.progress-bar')?.getAttribute('aria-valuenow')})");
                File.WriteAllText(Path.Combine(output, name + ".json"), state);
            }
            await Task.Delay(100);
            var loadingFrame = await UiLoadingProbe.SampleAsync(splash.SmokeSurface);
            bool animations = SettingsService.Instance.Current.UiAnimationsEnabled;
            UiLoadingProbe.Verify(loadingFrame, animations);
            File.WriteAllText(Path.Combine(output, $"splash-loading-{animations}-frames.json"), loadingFrame.ToString());
            await coordinator.RunAsync(CancellationToken.None, snapshots => splash.SetStartupSnapshots(coordinator.Generation, snapshots));
            if (!order.SequenceEqual(["first", "second"])) throw new Exception("Splash module dependency order");
            await Until("document.querySelector('.startup-card') && !document.querySelector('.startup-modules')", "Splash progress-only surface");
            await Until("document.querySelector('.startup-heading img')?.naturalWidth>0", "Splash bundled brand image");
            await Capture("splash-ready");
            try { coordinator.Register(new("first", "重复模块", [], _ => Task.CompletedTask)); throw new Exception("Duplicate module accepted"); }
            catch (InvalidOperationException) { }
            var cancelled = new StartupCoordinator();
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            cancelled.Register(new("not-run", "已取消", [], _ => throw new Exception("Cancelled module ran")));
            try { await cancelled.RunAsync(cancellation.Token); throw new Exception("Startup ignored cancellation"); }
            catch (OperationCanceledException) { }
            var failure = new StartupCoordinator();
            failure.Register(new("controlled-failure", "受控初始化失败", [], _ => throw new IOException("isolated fixture failure")));
            try { await failure.RunAsync(CancellationToken.None, snapshots => splash.SetStartupSnapshots(failure.Generation, snapshots)); throw new Exception("Startup hid module error"); }
            catch (IOException) { }
            splash.SetStartupSnapshots(failure.Generation, failure.Snapshot);
            splash.ShowFailure("startup.module.failed"); await Task.Delay(100);
            await Until("document.body.innerText.includes('初始化未完成')", "Splash HeroUI failure");
            string failedText = await core.ExecuteScriptAsync("document.body.innerText");
            splash.ShowFailure("startup.module.failed");
            await Until("document.body.innerText.includes('初始化未完成')", "Repeated Splash HeroUI failure");
            string repeatedText = await core.ExecuteScriptAsync("document.body.innerText");
            if (repeatedText != failedText) throw new Exception("Repeated splash error changed HeroUI content");

            static async Task ExpectStartupCode(Func<Task> run, string code)
            {
                try { await run(); throw new Exception("Startup scenario unexpectedly succeeded: " + code); }
                catch (StartupModuleException error) when (error.Code == code) { }
                catch (TimeoutException) when (code == "startup.module.timeout") { }
            }
            var missingDependency = new StartupCoordinator();
            missingDependency.Register(new("dependent", "缺失依赖验证", ["unregistered"], _ => Task.CompletedTask));
            await ExpectStartupCode(() => missingDependency.RunAsync(CancellationToken.None), "startup.dependency.missing");
            if (missingDependency.Snapshot.Any(item => item.Phase != StartupReadiness.Failed)) throw new Exception("Missing dependency did not fail closed");

            var cycle = new StartupCoordinator();
            cycle.Register(new("cycle-a", "循环依赖A", ["cycle-b"], _ => Task.CompletedTask));
            cycle.Register(new("cycle-b", "循环依赖B", ["cycle-a"], _ => Task.CompletedTask));
            await ExpectStartupCode(() => cycle.RunAsync(CancellationToken.None), "startup.dependency.cycle");

            int retries = 0; bool observedRetry = false;
            var retry = new StartupCoordinator();
            retry.ModuleChanged += snapshot => observedRetry |= snapshot.Phase == StartupReadiness.Retrying;
            retry.Register(new("retry-once", "瞬时故障恢复", [], context =>
            {
                if (Interlocked.Increment(ref retries) == 1) throw new IOException("controlled transient failure");
                context.Report(StartupReadiness.ResourcesWarm, .75);
                return Task.CompletedTask;
            }, StartupReadiness.ResourcesWarm, TimeSpan.FromSeconds(2), Retries: 1));
            await retry.RunAsync(CancellationToken.None);
            if (retries != 2 || !observedRetry || retry.Snapshot.Single().Phase != StartupReadiness.ResourcesWarm || retry.Snapshot.Single().Progress != 1)
                throw new Exception("Startup retry/readiness lifecycle contract");

            var falseReady = new StartupCoordinator();
            falseReady.Register(new("false-ready", "不允许自动就绪", [], _ => Task.CompletedTask));
            await ExpectStartupCode(() => falseReady.RunAsync(CancellationToken.None), "startup.readiness.missing");

            int unresponsiveStarts = 0;
            StartupModuleContext? expiredContext = null;
            var unresponsiveTask = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var unresponsive = new StartupCoordinator();
            unresponsive.Register(new("unresponsive", "超时后拒绝迟到回写", [], context =>
            { Interlocked.Increment(ref unresponsiveStarts); expiredContext = context; return unresponsiveTask.Task; },
                StartupReadiness.SurfaceReady, TimeSpan.FromMilliseconds(100), Retries: 2));
            await ExpectStartupCode(() => unresponsive.RunAsync(CancellationToken.None), "startup.timeout.unresponsive");
            expiredContext!.Report(StartupReadiness.Interactive);
            unresponsiveTask.TrySetResult();
            if (unresponsiveStarts != 1 || unresponsive.Snapshot.Single().Phase != StartupReadiness.Failed)
                throw new Exception("Unresponsive module retried or wrote stale readiness after timeout");

            var responsiveTimeout = new StartupCoordinator();
            responsiveTimeout.Register(new("responsive-timeout", "可取消超时", [], context => Task.Delay(Timeout.Infinite, context.CancellationToken),
                StartupReadiness.ResourcesWarm, TimeSpan.FromMilliseconds(50)));
            await ExpectStartupCode(() => responsiveTimeout.RunAsync(CancellationToken.None), "startup.module.timeout");

            string retryFocus = await core.ExecuteScriptAsync("document.activeElement?.textContent === '以兼容模式重试'");
            if (retryFocus != "true")
                throw new Exception("Splash failure retry focus");
            await Capture("splash-failure");
            splash.ShowFailure("startup.module.timeout");
            await Until("document.body.innerText.includes('启动模块响应超时')", "Splash HeroUI timeout");
            await Capture("splash-timeout");
            // Registry growth must remain usable without a scrollable module list.
            var expanded = new StartupCoordinator();
            for (int index = 0; index < 12; index++)
                expanded.Register(new("extension-" + index + new string('x', 80), "扩展模块", [], _ => Task.CompletedTask));
            splash.SetStartupSnapshots(expanded.Generation, expanded.Snapshot);
            splash.ShowFailure("startup.module.timeout");
            splash.AppWindow.Resize(new(390, 320));
            await Until("(()=>{const s=document.querySelector('.startup-splash'),b=[...document.querySelectorAll('.startup-card .card__footer button')];return s.scrollHeight<=s.clientHeight && document.documentElement.scrollWidth<=innerWidth && b.length===2 && b.every(x=>{const r=x.getBoundingClientRect();return r.top>=0&&r.bottom<=innerHeight})})()", "Splash compact failure actions");
            await Capture("splash-small-timeout");
            await core.ExecuteScriptAsync("document.querySelector('[aria-label=\"取消启动并退出\"]').click()");
            await Task.Delay(100);
            if (!closed) throw new Exception("Splash cancel button did not close HWND");
            report.Add("SPLASH HeroUI WebView snapshots ready/failure/timeout; progress-only UI, bundled brand loaded, compact390x320 failure actions fit without scroll; module order/unique ID/pre-cancel/error propagation; retry focus; DOM cancel closes HWND. Restart NOT executed; timeout presentation injected, not 30s deadline measurement; no physical keyboard/screen-reader certification.");
        }
        finally { if (!closed) splash.Close(); }
    }

    private sealed class Backend : IClientUpdateBackend
    {
        internal int Downloads, Installs;
        internal IProgress<UpdateDownloadProgress>? Progress;
        internal TaskCompletionSource Transfer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token)
            => Task.FromResult(new ClientUpdateCheck(new("v99.0.0", "https://github.com/fixture.exe", new string('A', 64), "isolated fixture", true), "fixture available"));
        public async Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token)
        {
            Downloads++; Progress = progress;
            await Transfer.Task.WaitAsync(token); return "fixture-only.exe";
        }
        public Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token)
        { Installs++; throw new InvalidOperationException("No installer may run in this probe"); }
    }
    internal static async Task VerifyUpdateAsync(List<string> report, string output)
    {
        var backend = new Backend(); var session = new ClientUpdateSession(backend);
        ClientUpdateWindows.UseSmokeSession(session);
        await ClientUpdateWindows.PrepareAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(25));
        var window = ClientUpdateWindows.Current!;
        var surface = window.SmokeSurface!;
        async Task Until(Func<bool> condition)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!condition()) { if (watch.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("Update preload/suspend/resume"); await Task.Delay(30); }
        }
        await Until(() => surface.Core?.IsSuspended == true);
        if (window.AppWindow.IsVisible) throw new Exception("Update preloading exposed a window");
        for (int count = 0; count < 50; count++)
        {
            ClientUpdateWindows.Show();
            if (!ReferenceEquals(window, ClientUpdateWindows.Current)) throw new Exception("Reopen duplicated the update HWND");
        }
        if (surface.Core!.IsSuspended) throw new Exception("Update did not resume");
        await session.CheckAsync(session.Snapshot.Revision);
        var transfer = session.DownloadAsync(session.Snapshot.Revision);
        backend.Progress!.Report(17);
        var loadingWait = System.Diagnostics.Stopwatch.StartNew();
        while (await surface.Core.ExecuteScriptAsync("Boolean(document.querySelector('.loading-indicator-slot > .spinner'))") != "true")
        { if (loadingWait.Elapsed.TotalSeconds > 5) throw new TimeoutException("Update loading indicator"); await Task.Delay(25); }
        var loadingFrames = new List<object>();
        foreach (bool animations in new[] { false, true })
        {
            SettingsService.Instance.Update(s => s.UiAnimationsEnabled = animations);
            var motionWait = System.Diagnostics.Stopwatch.StartNew();
            while (await surface.Core.ExecuteScriptAsync("document.documentElement.dataset.motion === " + JsonSerializer.Serialize(animations ? "on" : "off")) != "true")
            { if (motionWait.Elapsed.TotalSeconds > 5) throw new TimeoutException("Update motion state"); await Task.Delay(25); }
            var loadingFrame = await UiLoadingProbe.SampleAsync(surface);
            UiLoadingProbe.Verify(loadingFrame, animations);
            loadingFrames.Add(new { animations, sample = loadingFrame });
        }
        File.WriteAllText(Path.Combine(output, "update-loading-frames.json"), JsonSerializer.Serialize(loadingFrames));
        window.HideProgress();
        await Until(() => surface.Core?.IsSuspended == true);
        backend.Progress.Report(68);
        if (session.Snapshot.Progress != 68 || backend.Downloads != 1) throw new Exception("Suspending UI stopped or duplicated background work");
        ClientUpdateWindows.Show();
        if (surface.Core.IsSuspended) throw new Exception("Hidden updating surface failed to resume");
        var ready = System.Diagnostics.Stopwatch.StartNew();
        while (await surface.Core.ExecuteScriptAsync("document.body.innerText.includes('68%')") != "true")
        { if (ready.Elapsed > TimeSpan.FromSeconds(5)) throw new Exception("Restored update UI did not show current progress"); await Task.Delay(25); }
        report.Add("UPDATE preload hidden/suspended; reopen50 same HWND; background17->68 while renderer suspended; resume shows68; resumeMs=" + ready.ElapsedMilliseconds);
        window.HideProgress();
        await ClientUpdateWindows.ShutdownAsync(); await transfer;
        if (surface.Core != null || session.Snapshot.Busy || backend.Installs != 0) throw new Exception("Update exit retained work/core or ran an installer");
        report.Add("UPDATE actual exit cancels and retires controlled background transfer, disposes core, no installation");
    }
}
#endif
