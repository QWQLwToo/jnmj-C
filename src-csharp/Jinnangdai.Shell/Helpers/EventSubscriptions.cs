namespace Jinnangdai.Shell.Helpers;

internal sealed class EventSubscriptions : IDisposable
{
    private readonly List<Action> _remove = new();
    private bool _released;
    internal void Add(Action remove)
    {
        if (_released) throw new InvalidOperationException("Subscription scope is already released.");
        _remove.Add(remove);
    }
    // Destroyed callbacks must only release managed references. In particular,
    // queuing an eventual -= against the dead frame is still unsafe.
    internal void Abandon() { _released = true; _remove.Clear(); }
    public void Dispose()
    {
        if (_released) return;
        _released = true;
        var pending = _remove.ToArray();
        _remove.Clear();
        foreach (var remove in pending)
            try { remove(); } catch (System.Runtime.InteropServices.COMException) { } catch (InvalidOperationException) { }
    }
}
