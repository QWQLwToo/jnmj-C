using System.Threading;

namespace Jinnangdai.Core.Services;

// Shared by every window. Only queued work is reprioritized; running work owns
// its lease until it actually finishes, even when its document is cancelled.
public sealed class TabWorkScheduler
{
    private readonly object _gate = new();
    private readonly List<Waiter> _waiting = new();
    private bool _busy;
    private bool _enabled = true;
    private sealed record Waiter(Func<bool> Priority, TaskCompletionSource<IDisposable> Completion, CancellationToken Token);
    public static TabWorkScheduler Startup { get; } = new();
    public static TabWorkScheduler Injection { get; } = new();

    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            _enabled = enabled;
            if (!enabled)
            {
                foreach (var waiter in _waiting)
                    if (waiter.Token.IsCancellationRequested) waiter.Completion.TrySetCanceled(waiter.Token);
                    else waiter.Completion.TrySetResult(new Lease(null));
                _waiting.Clear();
            }
            else Drain();
        }
    }

    public async Task<IDisposable> EnterAsync(Func<bool> priority, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource<IDisposable>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = new Waiter(priority, completion, token);
        lock (_gate)
        {
            if (!_enabled) return new Lease(null);
            _waiting.Add(waiter);
            Drain();
        }
        using var registration = token.Register(() =>
        {
            lock (_gate)
            {
                _waiting.Remove(waiter);
                completion.TrySetCanceled(token);
            }
        });
        return await completion.Task;
    }

    private void Drain()
    {
        if (_busy) return;
        _waiting.RemoveAll(w => { if (!w.Token.IsCancellationRequested) return false; w.Completion.TrySetCanceled(w.Token); return true; });
        if (_waiting.Count == 0) return;
        var next = _waiting.FirstOrDefault(w => w.Priority()) ?? _waiting[0];
        _waiting.Remove(next);
        _busy = true;
        next.Completion.SetResult(new Lease(this));
    }
    private sealed class Lease(TabWorkScheduler? owner) : IDisposable
    {
        private TabWorkScheduler? _owner = owner;
        public void Dispose()
        {
            var scheduler = Interlocked.Exchange(ref _owner, null);
            if (scheduler == null) return;
            lock (scheduler._gate) { scheduler._busy = false; scheduler.Drain(); }
        }
    }
}
