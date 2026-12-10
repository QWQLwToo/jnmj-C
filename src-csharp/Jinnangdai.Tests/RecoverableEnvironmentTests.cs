using Jinnangdai.Shell.Helpers;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class RecoverableEnvironmentTests
{
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task ConcurrentFailuresAndReopensShareOneCleanupBeforeOneReplacement()
    {
        var cleanupStarted = Signal();
        var releaseCleanup = Signal();
        int creations = 0, cleanups = 0;
        var lifetime = new RecoverableEnvironment<object>(
            _ => { Interlocked.Increment(ref creations); return Task.FromResult(new object()); },
            async _ => { Interlocked.Increment(ref cleanups); cleanupStarted.TrySetResult(); await releaseCleanup.Task; });
        object failed = await lifetime.GetAsync();
        var recovery = lifetime.RecoverAsync(failed);
        await cleanupStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var callers = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() =>
        {
            lifetime.Invalidate(failed); // BrowserProcessExited and ProcessFailed can both report it.
            return (Recovery: lifetime.RecoverAsync(failed), Reopen: lifetime.GetAsync());
        })));
        Assert.All(callers, caller => { Assert.Same(recovery, caller.Recovery); Assert.Same(recovery, caller.Reopen); });
        Assert.Equal(1, cleanups);
        Assert.Equal(1, creations); // No creation until all old controllers retire.
        releaseCleanup.TrySetResult();
        object replacement = await recovery.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotSame(failed, replacement);
        Assert.Equal(2, creations);
        Assert.Same(replacement, await lifetime.GetAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedCleanupCanRetryExplicitlyOrByReopening(bool reopen)
    {
        var entered = Signal();
        var release = Signal();
        int cleanups = 0, creations = 0;
        var lifetime = new RecoverableEnvironment<object>(
            _ => { creations++; return Task.FromResult(new object()); },
            async _ =>
            {
                cleanups++;
                if (cleanups == 1) { entered.TrySetResult(); await release.Task; throw new IOException("fixture cleanup failure"); }
            });
        object failed = await lifetime.GetAsync();
        var first = lifetime.RecoverAsync(failed);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(first, lifetime.RecoverAsync(failed));
        Assert.Same(first, lifetime.GetAsync());
        release.TrySetResult();
        await Assert.ThrowsAsync<IOException>(() => first);
        Assert.Equal(1, creations);
        var retry = reopen ? lifetime.GetAsync() : lifetime.RecoverAsync(failed);
        Assert.NotSame(first, retry);
        var replacement = await retry.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotSame(failed, replacement);
        Assert.Equal(2, cleanups);
        Assert.Equal(2, creations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedReplacementCreationIsSharedAndReopenRetriesCleanup(bool cancel)
    {
        var entered = Signal();
        var release = Signal();
        int creations = 0, cleanups = 0;
        var lifetime = new RecoverableEnvironment<object>(async _ =>
        {
            creations++;
            if (creations == 2)
            {
                entered.TrySetResult(); await release.Task;
                if (cancel) throw new OperationCanceledException(new CancellationToken(true));
                throw new IOException("fixture creation failure");
            }
            return new object();
        }, _ => { cleanups++; return Task.CompletedTask; });
        object failed = await lifetime.GetAsync();
        var first = lifetime.RecoverAsync(failed);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(first, lifetime.GetAsync());
        Assert.Same(first, lifetime.RecoverAsync(failed));
        release.TrySetResult();
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        else await Assert.ThrowsAsync<IOException>(() => first);
        object replacement = await lifetime.GetAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotSame(failed, replacement);
        Assert.Equal(3, creations);
        Assert.Equal(2, cleanups);
    }

    [Fact]
    public async Task DelayedOldFailureCannotEvictReplacementOrStartAnotherFlight()
    {
        int creations = 0, cleanups = 0;
        var lifetime = new RecoverableEnvironment<object>(
            _ => { creations++; return Task.FromResult(new object()); },
            _ => { cleanups++; return Task.CompletedTask; });
        object first = await lifetime.GetAsync();
        object second = await lifetime.RecoverAsync(first);
        lifetime.Invalidate(first);
        Assert.Same(second, await lifetime.RecoverAsync(first));
        Assert.Same(second, await lifetime.GetAsync());
        lifetime.Invalidate(second);
        object third = await lifetime.GetAsync(); // Reopen after BrowserProcessExited, no ProcessFailed callback.
        lifetime.Invalidate(first);
        lifetime.Invalidate(second);
        Assert.Same(third, await lifetime.RecoverAsync(first));
        Assert.Same(third, await lifetime.RecoverAsync(second));
        Assert.True(lifetime.Owns(first)); // Route even very late Steam failures back to Steam, not shell UI.
        Assert.True(lifetime.Owns(second));
        Assert.True(lifetime.Owns(third));
        Assert.False(lifetime.Owns(new object()));
        Assert.Equal(3, creations);
        Assert.Equal(2, cleanups);
    }

    [Fact]
    public async Task CleanupReentrancyAndCloseReopenWaitForTheReservedFlight()
    {
        RecoverableEnvironment<object> lifetime = null!;
        Task<object>? reentrantRecovery = null, reentrantReopen = null;
        var entered = Signal();
        var release = Signal();
        int cleanups = 0;
        lifetime = new(_ => Task.FromResult(new object()), async failed =>
        {
            cleanups++;
            reentrantRecovery = lifetime.RecoverAsync(failed);
            reentrantReopen = lifetime.GetAsync();
            entered.TrySetResult();
            await release.Task;
        });
        object failed = await lifetime.GetAsync();
        var recovery = lifetime.RecoverAsync(failed);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(recovery, reentrantRecovery);
        Assert.Same(recovery, reentrantReopen);
        Assert.False(reentrantReopen!.IsCompleted);
        release.TrySetResult();
        object replacement = await recovery.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(replacement, await lifetime.GetAsync());
        Assert.Equal(1, cleanups);
    }

    [Fact]
    public async Task ConcurrentInitialOpenIsSingleFlightAndFailedCreationCanRetry()
    {
        var entered = Signal();
        var release = Signal();
        int creations = 0;
        var lifetime = new RecoverableEnvironment<object>(async _ =>
        {
            if (Interlocked.Increment(ref creations) == 1)
            {
                entered.TrySetResult(); await release.Task; throw new IOException("fixture initial failure");
            }
            return new object();
        }, _ => throw new InvalidOperationException("No existing controllers need cleanup."));
        var first = lifetime.GetAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(first, lifetime.GetAsync());
        release.TrySetResult();
        await Assert.ThrowsAsync<IOException>(() => first);
        object environment = await lifetime.GetAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(environment, await lifetime.GetAsync());
        Assert.Equal(2, creations);
    }

    [Fact]
    public async Task EnvironmentExitBeforePublicationIsLatchedAndNeverReturnedAsCurrent()
    {
        var candidateCreated = Signal();
        var releaseCreate = Signal();
        int creations = 0;
        var lifetime = new RecoverableEnvironment<object>(async exited =>
        {
            var candidate = new object();
            if (Interlocked.Increment(ref creations) == 1)
            {
                exited(candidate); // BrowserProcessExited arrives before the factory result is published.
                candidateCreated.TrySetResult();
                await releaseCreate.Task;
            }
            return candidate;
        }, _ => Task.CompletedTask);

        var first = lifetime.GetAsync();
        await candidateCreated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(first.IsCompleted);
        releaseCreate.TrySetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => first);

        var reopened = await lifetime.GetAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(reopened);
        Assert.Same(reopened, await lifetime.GetAsync());
        Assert.True(lifetime.Owns(reopened));
        Assert.Equal(2, creations);
    }

    [Fact]
    public async Task PublishedEnvironmentExitInvalidatesItAndReopenWaitsForRecovery()
    {
        Action<object>? exited = null;
        int creations = 0, cleanups = 0;
        var lifetime = new RecoverableEnvironment<object>(onExited =>
        {
            var environment = new object();
            if (Interlocked.Increment(ref creations) == 1) exited = onExited;
            return Task.FromResult(environment);
        }, _ => { cleanups++; return Task.CompletedTask; });

        object failed = await lifetime.GetAsync();
        exited!(failed); // The production BrowserProcessExited subscription callback.
        object replacement = await lifetime.GetAsync();

        Assert.NotSame(failed, replacement);
        Assert.Same(replacement, await lifetime.GetAsync());
        Assert.Equal(1, cleanups);
        Assert.Equal(2, creations);
    }
}
