namespace Jinnangdai.Common.Presentation;

// An operation owns its lease until completion, including exceptions and dialogs.
public sealed class UiOperationGate
{
    private Lease? _active;
    public string? ActiveAction => Volatile.Read(ref _active)?.Action;
    public IDisposable? TryBegin(string action)
    {
        var lease = new Lease(this, action);
        return Interlocked.CompareExchange(ref _active, lease, null) == null ? lease : null;
    }
    private sealed class Lease(UiOperationGate owner, string action) : IDisposable
    {
        internal string Action { get; } = action;
        public void Dispose() => Interlocked.CompareExchange(ref owner._active, null, this);
    }
}
