namespace Jinnangdai.Common.Presentation;

public sealed class SettingsToastQueue
{
    public sealed class Entry(string message, bool error)
    {
        public string Message { get; } = message;
        public bool Error { get; } = error;
        public TimeSpan Remaining { get; internal set; } = TimeSpan.FromSeconds(error ? 8 : 3);
        public bool PointerInside { get; set; }
        public bool FocusInside { get; set; }
    }
    private readonly List<Entry> _items = [];
    public IReadOnlyList<Entry> Items => _items;
    public Entry Push(string message, bool error)
    {
        var existing = _items.FirstOrDefault(x => x.Message == message && x.Error == error);
        if (existing != null)
        {
            // Keep the native toast and its keyboard/pointer state alive.
            existing.Remaining = TimeSpan.FromSeconds(error ? 8 : 3);
            return existing;
        }
        var entry = new Entry(message, error);
        _items.Add(entry);
        if (_items.Count > 3) _items.RemoveAt(0);
        return entry;
    }
    public void Advance(TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero) return;
        foreach (var item in _items)
            if (!item.PointerInside && !item.FocusInside) item.Remaining -= elapsed;
        _items.RemoveAll(x => x.Remaining <= TimeSpan.Zero);
    }
    public void Remove(Entry item) => _items.Remove(item);
    public void Clear() => _items.Clear();
}
