namespace Jinnangdai.Common.Diagnostics;

public sealed record StatusEvent(DateTimeOffset Time, string Category, string Message, bool Error);

// Bounded session journal; it contains status descriptions, never setting values.
public sealed class StatusJournal(int capacity = 200)
{
    private readonly int _capacity = Math.Clamp(capacity, 1, 1000);
    private readonly Queue<StatusEvent> _events = new();
    private readonly object _gate = new();
    public long Revision { get; private set; }
    public StatusEvent[] Events { get { lock (_gate) return _events.ToArray(); } }
    public void Add(string category, string message, bool error = false)
    {
        lock (_gate)
        {
            _events.Enqueue(new(DateTimeOffset.Now, category, message, error));
            while (_events.Count > _capacity) _events.Dequeue();
            Revision++;
        }
    }
    public void Clear() { lock (_gate) { _events.Clear(); Revision++; } }
}
