using System.Runtime.CompilerServices;

namespace Jinnangdai.Shell.Helpers;

/// <summary>
/// One creation/recovery flight per profile root. Delegates stay on the caller's
/// synchronization context (the WinUI dispatcher in production), never Task.Run.
/// A failed flight is retryable; old instances cannot invalidate a replacement.
/// </summary>
internal sealed class RecoverableEnvironment<T>(Func<Action<T>, Task<T>> create, Func<T, Task> prepareRecovery) where T : class
{
    private readonly object _gate = new();
    private readonly ConditionalWeakTable<T, object> _owned = new();
    private T? _current, _retired;
    private Flight? _flight;

    private sealed class Flight(T? source, TaskCompletionSource<T> completion)
    {
        internal T? Source { get; } = source;
        internal TaskCompletionSource<T> Completion { get; } = completion;
        internal Task<T> Task => Completion.Task;
        internal bool CandidateExitedBeforePublish { get; set; }
    }

    internal bool Owns(T environment) => _owned.TryGetValue(environment, out _);

    internal Task<T> GetAsync()
    {
        Flight? started;
        Task<T> task;
        lock (_gate) task = GetOrStartLocked(out started);
        if (started != null) _ = RunAsync(started);
        return task;
    }

    internal void Invalidate(T failed)
    {
        lock (_gate) InvalidateLocked(failed);
    }

    internal Task<T> RecoverAsync(T failed)
    {
        Flight? started = null;
        Task<T> task;
        lock (_gate)
        {
            if (ReferenceEquals(_current, failed) || ReferenceEquals(_retired, failed))
            {
                // Reserve the source/task before any cleanup callback can reenter.
                if (ReferenceEquals(_flight?.Source, failed) && IsReusable(_flight)) return _flight!.Task;
                InvalidateLocked(failed);
            }
            // Unknown/late sources follow the latest flight instead of creating
            // another environment or returning an already-retired replacement.
            task = GetOrStartLocked(out started);
        }
        if (started != null) _ = RunAsync(started);
        return task;
    }

    private void InvalidateLocked(T failed)
    {
        if (!ReferenceEquals(_current, failed)) return;
        _current = null;
        _retired = failed;
        _flight = null;
    }

    private static bool IsReusable(Flight? flight) => flight != null && !flight.Task.IsFaulted && !flight.Task.IsCanceled;

    private Task<T> GetOrStartLocked(out Flight? started)
    {
        started = null;
        if (IsReusable(_flight)) return _flight!.Task;
        // Reopening after a failed recovery must also retry controller cleanup;
        // it must not skip straight to creating an environment on the same root.
        started = new(_retired, new(TaskCreationOptions.RunContinuationsAsynchronously));
        _flight = started;
        return started.Task;
    }

    private async Task RunAsync(Flight flight)
    {
        try
        {
            await Task.Yield();
            if (flight.Source != null) await prepareRecovery(flight.Source);
            var environment = await create(candidate => OnCandidateExited(flight, candidate));
            lock (_gate)
            {
                if (flight.CandidateExitedBeforePublish)
                {
                    // BrowserProcessExited can be delivered after the factory
                    // attaches its handler but before its returned environment
                    // is published as current. Do not hand out that dead object.
                    flight.Completion.TrySetException(new InvalidOperationException("The WebView environment exited before publication."));
                    return;
                }
                _current = environment;
                _retired = null;
                _owned.GetValue(environment, static _ => new());
                // Publish the result and its identity atomically. Continuations
                // cannot run inline while the state lock is held.
                flight.Completion.TrySetResult(environment);
            }
        }
        catch (OperationCanceledException error) { flight.Completion.TrySetCanceled(error.CancellationToken); }
        catch (Exception error) { flight.Completion.TrySetException(error); }
    }

    private void OnCandidateExited(Flight flight, T candidate)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_current, candidate))
            {
                InvalidateLocked(candidate);
                return;
            }
            if (ReferenceEquals(_flight, flight)) flight.CandidateExitedBeforePublish = true;
        }
    }
}
