using Jinnangdai.Common.Models;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public class ClientUpdateSessionTests
{
    private sealed class Backend : IClientUpdateBackend
    {
        public int Checks, Downloads, Installs, Discards;
        public TaskCompletionSource? CheckGate, DownloadGate, InstallGate;
        public TaskCompletionSource? DiscardGate;
        public TaskCompletionSource CheckStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IProgress<UpdateDownloadProgress>? Progress;
        public bool FailCheck, FailDownload, FailInstall, NoOffer, DelayedCancellation;
        public static ClientUpdateOffer Offer = new("v99.0.0", "https://github.com/fixture.exe", new string('A', 64), "fixture", true);
        public async Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token)
        {
            Interlocked.Increment(ref Checks);
            CheckStarted.TrySetResult();
            if (CheckGate != null) await CheckGate.Task.WaitAsync(token);
            if (FailCheck) throw new IOException("fixture offline");
            return new(NoOffer ? null : Offer, NoOffer ? "current" : "available");
        }
        public async Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token)
        {
            Interlocked.Increment(ref Downloads); Progress = progress;
            if (DownloadGate != null)
            {
                if (DelayedCancellation) await DownloadGate.Task;
                else await DownloadGate.Task.WaitAsync(token);
            }
            token.ThrowIfCancellationRequested();
            if (FailDownload) throw new IOException("fixture truncated");
            progress.Report(100); return "fixture-only.exe";
        }
        public async Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token)
        {
            Interlocked.Increment(ref Installs);
            Assert.Equal("fixture-only.exe", path);
            if (InstallGate != null) await InstallGate.Task.WaitAsync(token);
            if (FailInstall) throw new IOException("fixture launch denied");
        }
        public async Task DiscardAsync()
        {
            Interlocked.Increment(ref Discards);
            if (DiscardGate != null) await DiscardGate.Task;
        }
    }
    [Fact]
    public async Task ConcurrentChecksReserveOneWorkerAndRejectStaleRevision()
    {
        var backend = new Backend { CheckGate = new() }; var session = new ClientUpdateSession(backend);
        var work = Enumerable.Range(0, 50).Select(_ => Task.Run(() => session.CheckAsync(0))).ToArray();
        await backend.CheckStarted.Task.WaitAsync(TimeSpan.FromSeconds(5)); Assert.Equal("checking", session.Snapshot.Phase);
        Assert.Equal(1, backend.Checks); Assert.False(session.SetChannel(ClientUpdateChannel.Dev, session.Snapshot.Revision));
        backend.CheckGate.SetResult(); await Task.WhenAll(work);
        Assert.Equal("available", session.Snapshot.Phase);
        await session.DownloadAsync(0); Assert.Equal(0, backend.Downloads);
    }
    [Fact]
    public async Task DetachedViewsDoNotStopWorkAndReattachedViewReadsActualProgress()
    {
        var backend = new Backend { DownloadGate = new() }; var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0);
        int viewUpdates = 0; void View() => viewUpdates++;
        session.Changed += View;
        var work = session.DownloadAsync(session.Snapshot.Revision);
        long cancelRevision = session.Snapshot.Revision;
        session.Changed -= View; int atHide = viewUpdates;
        backend.Progress!.Report(21); backend.Progress.Report(63); backend.Progress.Report(10);
        Assert.Equal(atHide, viewUpdates); Assert.Equal(63, session.Snapshot.Progress);
        Assert.Equal("downloading", session.Snapshot.Phase);
        Assert.Equal(cancelRevision, session.Snapshot.Revision);
        session.Changed += View; backend.Progress.Report(81);
        Assert.True(viewUpdates > atHide);
        backend.DownloadGate.SetResult(); await work;
        Assert.Equal("ready", session.Snapshot.Phase); Assert.Equal(100, session.Snapshot.Progress);
        Assert.Equal(0, backend.Installs); // Finishing a download never installs.
    }
    [Fact]
    public async Task CancelWaitsForWorkerAndRetryIgnoresOldProgress()
    {
        var backend = new Backend { DownloadGate = new() }; var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); var work = session.DownloadAsync(session.Snapshot.Revision);
        var old = backend.Progress!;
        Assert.True(session.CancelDownload(session.Snapshot.Revision)); await work;
        Assert.Equal("cancelled", session.Snapshot.Phase); Assert.False(session.CancelDownload(session.Snapshot.Revision));
        backend.DownloadGate = new(); var retry = session.DownloadAsync(session.Snapshot.Revision);
        old.Report(99); Assert.Equal(0, session.Snapshot.Progress);
        backend.Progress!.Report(35); Assert.Equal(35, session.Snapshot.Progress);
        backend.DownloadGate.SetResult(); await retry; Assert.Equal(2, backend.Downloads);
    }
    [Fact]
    public async Task FailedCheckAndDownloadCanRetryWithoutDuplicateOrAutomaticInstall()
    {
        var backend = new Backend { FailCheck = true }; var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); Assert.Equal("check", session.Snapshot.FailedAction);
        backend.FailCheck = false; await session.CheckAsync(session.Snapshot.Revision);
        backend.FailDownload = true; await session.DownloadAsync(session.Snapshot.Revision);
        Assert.Equal("download", session.Snapshot.FailedAction);
        backend.FailDownload = false; await session.DownloadAsync(session.Snapshot.Revision);
        Assert.Equal("ready", session.Snapshot.Phase); Assert.Equal(0, backend.Installs);
    }
    [Fact]
    public async Task InstallRequiresStagedPackageAndExplicitFreshCommandAndCanRetryLaunchFailure()
    {
        var backend = new Backend { FailInstall = true }; var session = new ClientUpdateSession(backend);
        await session.InstallAsync(0); Assert.Equal(0, backend.Installs);
        await session.CheckAsync(0); await session.InstallAsync(session.Snapshot.Revision); Assert.Equal(0, backend.Installs);
        await session.DownloadAsync(session.Snapshot.Revision);
        long revision = session.Snapshot.Revision; await session.InstallAsync(revision);
        Assert.Equal("install", session.Snapshot.FailedAction);
        backend.FailInstall = false; backend.InstallGate = new();
        var first = session.InstallAsync(session.Snapshot.Revision);
        var duplicate = session.InstallAsync(session.Snapshot.Revision);
        Assert.Equal(2, backend.Installs); backend.InstallGate.SetResult(); await Task.WhenAll(first, duplicate);
        Assert.Equal("handed-off", session.Snapshot.Phase);
        await session.InstallAsync(session.Snapshot.Revision); Assert.Equal(2, backend.Installs);
    }
    [Fact]
    public async Task ChangingChannelInvalidatesOfferAndStagedPackage()
    {
        var backend = new Backend(); var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); await session.DownloadAsync(session.Snapshot.Revision);
        Assert.True(session.SetChannel(ClientUpdateChannel.Beta, session.Snapshot.Revision));
        Assert.Null(session.Snapshot.Offer); Assert.Equal("idle", session.Snapshot.Phase);
        await session.InstallAsync(session.Snapshot.Revision); Assert.Equal(0, backend.Installs);
        Assert.False(session.SetChannel((ClientUpdateChannel)999, session.Snapshot.Revision));
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task RealExitCancelsActiveWorkAndRejectsFurtherCommands(bool downloading)
    {
        var backend = new Backend(); var session = new ClientUpdateSession(backend);
        Task work;
        if (downloading) { await session.CheckAsync(0); backend.DownloadGate = new(); work = session.DownloadAsync(session.Snapshot.Revision); }
        else { backend.CheckGate = new(); work = session.CheckAsync(0); }
        await session.StopAsync(); await work;
        Assert.Equal("stopped", session.Snapshot.Phase);
        int checks = backend.Checks; await session.CheckAsync(session.Snapshot.Revision); Assert.Equal(checks, backend.Checks);
        Assert.False(session.SetChannel(ClientUpdateChannel.Beta, session.Snapshot.Revision));
    }
    [Fact]
    public async Task CurrentVersionDoesNotEnableDownload()
    {
        var backend = new Backend { NoOffer = true }; var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); Assert.Equal("current", session.Snapshot.Phase);
        await session.DownloadAsync(session.Snapshot.Revision); Assert.Equal(0, backend.Downloads);
    }
    [Theory]
    [InlineData("idle")] [InlineData("available")] [InlineData("ready")] [InlineData("failed")]
    public async Task StopWithoutActiveWorkPublishesTerminalSnapshotOnce(string phase)
    {
        var backend = new Backend(); var session = new ClientUpdateSession(backend);
        if (phase != "idle") await session.CheckAsync(0);
        if (phase is "ready" or "failed")
        {
            backend.FailDownload = phase == "failed";
            await session.DownloadAsync(session.Snapshot.Revision);
        }
        Assert.Equal(phase, session.Snapshot.Phase);
        long revision = session.Snapshot.Revision; int changes = 0;
        session.Changed += () => changes++;
        await session.StopAsync();
        Assert.Equal("stopped", session.Snapshot.Phase);
        Assert.Equal(revision + 1, session.Snapshot.Revision);
        Assert.Null(session.Snapshot.Offer); Assert.Null(session.Snapshot.FailedAction);
        Assert.False(session.Snapshot.Busy); Assert.Equal(1, changes);
        await session.StopAsync(); Assert.Equal(1, changes);
        await session.InstallAsync(session.Snapshot.Revision);
        Assert.Equal(0, backend.Installs);
    }
    [Fact]
    public async Task StopWaitsForDelayedBackendRetirementAndInvalidatesItsOffer()
    {
        var backend = new Backend { DownloadGate = new(), DelayedCancellation = true };
        var session = new ClientUpdateSession(backend); await session.CheckAsync(0);
        var download = session.DownloadAsync(session.Snapshot.Revision);
        var stop = session.StopAsync(); Assert.False(stop.IsCompleted);
        var rejected = session.CheckAsync(session.Snapshot.Revision); Assert.Same(stop, rejected);
        Assert.Equal(1, backend.Checks); Assert.Equal(1, backend.Downloads);
        backend.DownloadGate.SetResult(); await Task.WhenAll(download, stop);
        Assert.Equal("stopped", session.Snapshot.Phase); Assert.Null(session.Snapshot.Offer);
        Assert.Null(session.Snapshot.FailedAction); Assert.False(session.Snapshot.Busy);
    }
    [Fact]
    public async Task UnknownLengthUsesBytesWithoutInventingPercentOrInvalidatingCancel()
    {
        var backend = new Backend { DownloadGate = new() }; var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); var work = session.DownloadAsync(session.Snapshot.Revision);
        long revision = session.Snapshot.Revision;
        backend.Progress!.Report(new(-1, 81920, null, 40960));
        Assert.True(session.Snapshot.Indeterminate); Assert.Equal(81920, session.Snapshot.DownloadedBytes);
        Assert.Null(session.Snapshot.TotalBytes); Assert.Equal(40960, session.Snapshot.BytesPerSecond);
        Assert.Equal(0, session.Snapshot.Progress); Assert.True(session.CancelDownload(revision)); await work;
    }
    [Fact]
    public async Task ExitWaitsForOwnedStageCleanupAndRejectsNewWork()
    {
        var backend = new Backend(); var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); await session.DownloadAsync(session.Snapshot.Revision);
        int before = backend.Discards;
        backend.DiscardGate = new();
        var stop = session.StopAsync();
        Assert.False(stop.IsCompleted); Assert.Equal(before + 1, backend.Discards);
        Assert.Same(stop, session.CheckAsync(session.Snapshot.Revision));
        Assert.Same(stop, session.StopAsync());
        backend.DiscardGate.SetResult(); await stop;
        Assert.Equal("stopped", session.Snapshot.Phase);
    }
    [Fact]
    public async Task HiddenViewsDoNotDiscardTheStageButNewCheckDoes()
    {
        var backend = new Backend(); var session = new ClientUpdateSession(backend);
        await session.CheckAsync(0); await session.DownloadAsync(session.Snapshot.Revision);
        int before = backend.Discards;
        Action view = () => { }; session.Changed += view; session.Changed -= view;
        Assert.Equal(before, backend.Discards);
        await session.CheckAsync(session.Snapshot.Revision);
        Assert.Equal(before + 1, backend.Discards);
    }
}
