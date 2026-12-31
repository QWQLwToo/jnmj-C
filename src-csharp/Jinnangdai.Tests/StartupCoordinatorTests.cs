using Jinnangdai.Common.Runtime;
using Jinnangdai.Shell.Helpers;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class StartupCoordinatorTests
{
    [Fact]
    public async Task DependencyReadinessAndGenerationPreventPrematureOrStaleActivation()
    {
        var coordinator = new StartupCoordinator();
        var calls = new List<string>();
        coordinator.Register(new("settings", "Settings", ["core"], context =>
        {
            Assert.Equal(new[] { "core" }, calls);
            calls.Add("settings");
            context.Report(StartupReadiness.SurfaceReady, double.NaN);
            return Task.CompletedTask;
        }));
        coordinator.Register(new("core", "Core", [], context =>
        {
            calls.Add("core"); context.Report(StartupReadiness.ResourcesWarm);
            return Task.CompletedTask;
        }, StartupReadiness.ResourcesWarm));
        await coordinator.RunAsync(CancellationToken.None);
        Assert.Equal(new[] { "core", "settings" }, calls);
        Assert.False(coordinator.ReportModulePhase("settings", coordinator.Generation - 1, StartupReadiness.Interactive));
        Assert.Equal(StartupReadiness.SurfaceReady, coordinator.Snapshot[0].Phase);
        Assert.True(coordinator.ReportModulePhase("settings", coordinator.Generation, StartupReadiness.Interactive));
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.RunAsync(CancellationToken.None));
    }

    [Fact]
    public async Task IndependentModulesOverlapWithinBoundAndDependentsWaitForCompletion()
    {
        var coordinator = new StartupCoordinator();
        var bothStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0, maximumActive = 0;
        async Task Prepare(StartupModuleContext context)
        {
            int current = Interlocked.Increment(ref active);
            int previous;
            do { previous = Volatile.Read(ref maximumActive); }
            while (current > previous && Interlocked.CompareExchange(ref maximumActive, current, previous) != previous);
            if (current == 2) bothStarted.TrySetResult();
            try
            {
                await bothStarted.Task.WaitAsync(context.CancellationToken);
                context.Report(StartupReadiness.SurfaceReady);
            }
            finally { Interlocked.Decrement(ref active); }
        }

        coordinator.Register(new("first", "First", [], Prepare, Timeout: TimeSpan.FromSeconds(2)));
        coordinator.Register(new("second", "Second", [], Prepare, Timeout: TimeSpan.FromSeconds(2)));
        coordinator.Register(new("dependent", "Dependent", ["first", "second"], context =>
        {
            Assert.Equal(0, Volatile.Read(ref active));
            context.Report(StartupReadiness.SurfaceReady);
            return Task.CompletedTask;
        }));

        await coordinator.RunAsync(CancellationToken.None);
        Assert.Equal(2, maximumActive);
        Assert.All(coordinator.Snapshot, snapshot => Assert.Equal(StartupReadiness.SurfaceReady, snapshot.Phase));
    }

    [Theory]
    [InlineData(false, "startup.dependency.missing")]
    [InlineData(true, "startup.dependency.cycle")]
    public async Task InvalidDependencyGraphStartsNoModule(bool cycle, string code)
    {
        var coordinator = new StartupCoordinator();
        int started = 0;
        coordinator.Register(new("a", "A", [cycle ? "b" : "missing"], _ => { started++; return Task.CompletedTask; }));
        if (cycle) coordinator.Register(new("b", "B", ["a"], _ => { started++; return Task.CompletedTask; }));
        var error = await Assert.ThrowsAsync<StartupModuleException>(() => coordinator.RunAsync(CancellationToken.None));
        Assert.Equal(code, error.Code);
        Assert.Equal(0, started);
        Assert.All(coordinator.Snapshot, snapshot => Assert.Equal(StartupReadiness.Failed, snapshot.Phase));
    }

    [Fact]
    public async Task AResourceWarmSignalCannotStandInForAWindow()
    {
        var coordinator = new StartupCoordinator();
        coordinator.Register(new("window", "Window", [], context =>
        { context.Report(StartupReadiness.ResourcesWarm); return Task.CompletedTask; }));
        var error = await Assert.ThrowsAsync<StartupModuleException>(() => coordinator.RunAsync(CancellationToken.None));
        Assert.Equal("startup.readiness.missing", error.Code);
        Assert.False(coordinator.ReportModulePhase("window", coordinator.Generation, StartupReadiness.Interactive));
    }

    [Fact]
    public async Task CooperativeTimeoutFinishesBeforeRetryAndRetainsDiagnostics()
    {
        var coordinator = new StartupCoordinator();
        int attempts = 0, active = 0;
        var phases = new List<StartupReadiness>();
        coordinator.ModuleChanged += snapshot => phases.Add(snapshot.Phase);
        coordinator.Register(new("retry", "Retry", [], async context =>
        {
            Assert.Equal(1, Interlocked.Increment(ref active));
            try
            {
                if (++attempts == 1) await Task.Delay(Timeout.Infinite, context.CancellationToken);
                context.Report(StartupReadiness.SurfaceReady);
            }
            finally { Interlocked.Decrement(ref active); }
        }, Timeout: TimeSpan.FromMilliseconds(50), Retries: 1));
        await coordinator.RunAsync(CancellationToken.None);
        Assert.Equal(2, attempts);
        Assert.Equal(0, active);
        Assert.Contains(StartupReadiness.Retrying, phases);
        Assert.Equal(StartupReadiness.SurfaceReady, coordinator.Snapshot.Single().Phase);
    }

    [Fact]
    public async Task UnresponsiveTimeoutCannotRetryOrAcceptLateReadiness()
    {
        var coordinator = new StartupCoordinator();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        StartupModuleContext? saved = null;
        int attempts = 0;
        coordinator.Register(new("blocked", "Blocked", [], context =>
        { attempts++; saved = context; return release.Task; }, Timeout: TimeSpan.FromMilliseconds(30), Retries: 2));
        try
        {
            var error = await Assert.ThrowsAsync<StartupModuleException>(() => coordinator.RunAsync(CancellationToken.None));
            Assert.Equal("startup.timeout.unresponsive", error.Code);
            saved!.Report(StartupReadiness.SurfaceReady);
            Assert.Equal(1, attempts);
            Assert.Equal(StartupReadiness.Failed, coordinator.Snapshot.Single().Phase);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task CancellationStopsDependentsAndDoesNotBecomeAFalseFailure()
    {
        var coordinator = new StartupCoordinator();
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.Register(new("pending", "Pending", [], async context =>
        { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, context.CancellationToken); }));
        coordinator.Register(new("downstream", "Downstream", ["pending"], _ => throw new Exception("must not start")));
        var run = coordinator.RunAsync(cancellation.Token);
        await entered.Task;
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.All(coordinator.Snapshot, snapshot => Assert.Equal(StartupReadiness.Cancelled, snapshot.Phase));
    }

    [Fact]
    public async Task CancellationWaitsForEveryRunningModuleBeforeReturning()
    {
        var coordinator = new StartupCoordinator();
        using var cancellation = new CancellationTokenSource();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstObservedCancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstMayFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ended = 0, dependentStarted = 0;

        coordinator.Register(new("first", "First", [], async context =>
        {
            firstStarted.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, context.CancellationToken); }
            catch (OperationCanceledException)
            {
                firstObservedCancellation.TrySetResult();
                await firstMayFinish.Task;
            }
            finally { Interlocked.Increment(ref ended); }
        }));
        coordinator.Register(new("second", "Second", [], context =>
        {
            context.Report(StartupReadiness.SurfaceReady);
            cancellation.Cancel();
            Interlocked.Increment(ref ended);
            return Task.CompletedTask;
        }));
        coordinator.Register(new("dependent", "Dependent", ["first", "second"], _ =>
        { Interlocked.Increment(ref dependentStarted); return Task.CompletedTask; }));

        var run = coordinator.RunAsync(cancellation.Token);
        await firstStarted.Task;
        await firstObservedCancellation.Task;
        Assert.False(run.IsCompleted);
        firstMayFinish.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Equal(2, ended);
        Assert.Equal(0, dependentStarted);
        Assert.Equal(StartupReadiness.Cancelled, coordinator.Snapshot.Single(item => item.ModuleId == "first").Phase);
        Assert.Equal(StartupReadiness.SurfaceReady, coordinator.Snapshot.Single(item => item.ModuleId == "second").Phase);
        Assert.Equal(StartupReadiness.Cancelled, coordinator.Snapshot.Single(item => item.ModuleId == "dependent").Phase);
    }
}
