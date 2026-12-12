using System.Security.Cryptography;
using System.Text;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;

namespace Jinnangdai.Core.Caching;

// Per-injector, account-independent bundles only. Neither credentials nor document tokens belong here.
internal sealed class ScriptBundleCache(int capacity = 4, long maximumBytes = 2L * 1024 * 1024)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, string Code)>> _items = new();
    private readonly LinkedList<(string Key, string Code)> _lru = new();
    private SessionCacheManager? _sessionCache;
    private long _bytes;
    private long _diskReads, _diskWrites;
    internal int Count { get { lock (_gate) return _items.Count; } }
    internal long InMemoryBytes { get { lock (_gate) return _bytes; } }
    internal long DiskReads { get { lock (_gate) return _diskReads; } }
    internal long DiskWrites { get { lock (_gate) return _diskWrites; } }

    internal void ConfigureSessionCache(SessionCacheManager? sessionCache)
    {
        lock (_gate)
        {
            _items.Clear(); _lru.Clear(); _bytes = 0;
            _sessionCache = sessionCache;
        }
    }

    public string GetOrAdd(string key, Func<string> build)
    {
        lock (_gate)
        {
            if (_items.TryGetValue(key, out var hit))
            {
                _lru.Remove(hit); _lru.AddFirst(hit); return hit.Value.Code;
            }

            string cacheKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
            if (_sessionCache?.TryReadGeneratedBundle(cacheKey, out var cached) == true && cached != null)
            {
                _diskReads++;
                DiagnosticLog.Write("script-bundle-cache", $"result=disk-hit; bytes={cached.Length * 2L}; retained=bounded");
                RememberIfSmall(key, cached);
                return cached;
            }

            string code = build();
            long bytes = code.Length * 2L;
            bool spilled = _sessionCache?.TryWriteGeneratedBundle(cacheKey, code) == true;
            if (spilled) _diskWrites++;
            DiagnosticLog.Write("script-bundle-cache", $"result={(spilled ? "disk-write" : "memory-or-bypass")}; bytes={bytes}; retained={(bytes <= maximumBytes ? "memory-budget" : "none")}");
            RememberIfSmall(key, code);
            return code;
        }
    }

    private void RememberIfSmall(string key, string code)
    {
        long bytes = code.Length * 2L;
        if (capacity < 1 || bytes > maximumBytes) return;
            while (_lru.Last is { } last && (_items.Count >= capacity || _bytes + bytes > maximumBytes))
            {
                _items.Remove(last.Value.Key); _bytes -= last.Value.Code.Length * 2L; _lru.RemoveLast();
            }
            var node = _lru.AddFirst((key, code)); _items.Add(key, node); _bytes += bytes;
    }

    public void Clear()
    {
        lock (_gate)
        {
            _items.Clear(); _lru.Clear(); _bytes = 0;
            _sessionCache?.ClearGeneratedBundles();
        }
    }
}
