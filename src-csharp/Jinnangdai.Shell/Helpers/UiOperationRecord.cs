using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Shell.Helpers;

// Owned by the UI adapter; the shared event sink remains unchanged.
internal sealed class UiOperationRecord : IDisposable
{
    private static readonly AsyncLocal<UiOperationRecord?> Ambient = new();
    internal static UiOperationRecord? Current => Ambient.Value;
    internal string Id { get; }
    private readonly string _action, _description;
    private readonly object _sync = new();
    private bool _completed, _requested, _failed, _cancelled;
    private int _pending;
    private OperationResult _result;

    internal UiOperationRecord(string action, string description, string? operationId = null)
    {
        Id = operationId is { Length: > 0 and <= 96 } && operationId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or ':' or '_')
            ? operationId : Guid.NewGuid().ToString("N");
        _action = action; _description = description;
        DiagnosticLog.RecordOperation(OperationSource.Client, action, OperationResult.Accepted, description, operationId: Id);
    }

    internal void Complete(OperationResult result)
    {
        lock (_sync)
        {
            if (_completed || _requested || result == OperationResult.Accepted) return;
            _requested = true; _result = result;
            TryComplete();
        }
    }

    internal void Fail() { lock (_sync) _failed = true; }
    internal void Cancel() { lock (_sync) _cancelled = true; }
    internal IDisposable Activate()
    {
        var previous = Ambient.Value; Ambient.Value = this;
        return new Lease(() => Ambient.Value = previous);
    }
    internal IDisposable Hold()
    {
        lock (_sync)
        {
            if (_completed) throw new InvalidOperationException("Operation already completed");
            _pending++;
        }
        return new Lease(() => { lock (_sync) { _pending--; TryComplete(); } });
    }
    private void TryComplete()
    {
        if (!_requested || _completed || _pending != 0) return;
        _completed = true;
        var result = _failed ? OperationResult.Failure : _cancelled ? OperationResult.Cancelled : _result;
        DiagnosticLog.RecordOperation(OperationSource.Client, _action, result, _description, operationId: Id, count: false);
    }
    private sealed class Lease(Action release) : IDisposable
    {
        private Action? _release = release;
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    // An early return, closing window or superseded action is not a success.
    public void Dispose() => Complete(OperationResult.Cancelled);
}
