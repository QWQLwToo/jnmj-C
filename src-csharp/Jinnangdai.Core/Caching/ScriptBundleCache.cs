namespace Jinnangdai.Core.Caching;

// Per-injector, account-independent bundles only. Neither credentials nor document tokens belong here.
internal sealed class ScriptBundleCache(int capacity = 6, long maximumBytes = 32L * 1024 * 1024)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, string Code)>> _items = new();
    private readonly LinkedList<(string Key, string Code)> _lru = new();
    private long _bytes;
    internal int Count { get { lock (_gate) return _items.Count; } }
    public string GetOrAdd(string key, Func<string> build)
    {
        lock (_gate)
        {
            if (_items.TryGetValue(key, out var hit))
            {
                _lru.Remove(hit); _lru.AddFirst(hit); return hit.Value.Code;
            }
            string code = build();
            long bytes = code.Length * 2L;
            if (capacity < 1 || bytes > maximumBytes) return code;
            while (_lru.Last is { } last && (_items.Count >= capacity || _bytes + bytes > maximumBytes))
            {
                _items.Remove(last.Value.Key); _bytes -= last.Value.Code.Length * 2L; _lru.RemoveLast();
            }
            var node = _lru.AddFirst((key, code)); _items.Add(key, node); _bytes += bytes;
            return code;
        }
    }
    public void Clear() { lock (_gate) { _items.Clear(); _lru.Clear(); _bytes = 0; } }
}
