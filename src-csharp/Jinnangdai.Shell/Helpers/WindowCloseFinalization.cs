namespace Jinnangdai.Shell.Helpers;

internal sealed class WindowCloseFinalization
{
    private readonly object _sync = new();
    private bool _requestInFlight;
    private bool _nativeCloseReady;
    private bool _cleanupAlreadyRun;
    private long _nextRequestId;
    private long _activeRequestId;

    internal bool NativeCloseReady { get { lock (_sync) return _nativeCloseReady; } }
    internal bool RequestInFlight { get { lock (_sync) return _requestInFlight; } }
    internal bool CleanupAlreadyRun { get { lock (_sync) return _cleanupAlreadyRun; } }

    internal bool TryBeginOrdinaryRequest(bool cleanupAlreadyRun, out long requestId)
        => TryBeginRequest(cleanupAlreadyRun, out requestId);

    internal bool TryBeginRestartRequest(bool cleanupAlreadyRun, out long requestId)
        => TryBeginRequest(cleanupAlreadyRun, out requestId);

    private bool TryBeginRequest(bool cleanupAlreadyRun, out long requestId)
    {
        lock (_sync)
        {
            if (_requestInFlight || _nativeCloseReady)
            {
                requestId = 0;
                return false;
            }
            _requestInFlight = true;
            _cleanupAlreadyRun |= cleanupAlreadyRun;
            requestId = _activeRequestId = ++_nextRequestId;
            return true;
        }
    }

    internal void ReleaseRequest(long requestId)
    {
        lock (_sync)
        {
            if (!_requestInFlight || _activeRequestId != requestId) return;
            _requestInFlight = false;
            _activeRequestId = 0;
        }
    }

    internal async Task FinalizeAsync(long requestId, Func<Task> ensureRetirement, Func<Action, Task> finalizeNativeClose)
    {
        try
        {
            lock (_sync)
                if (!_requestInFlight || _activeRequestId != requestId)
                    throw new InvalidOperationException("Window close request is no longer current.");
            await ensureRetirement();
            await finalizeNativeClose(MarkNativeCloseReady);
        }
        finally { ReleaseRequest(requestId); }
    }

    private void MarkNativeCloseReady()
    {
        lock (_sync) _nativeCloseReady = true;
    }
}
