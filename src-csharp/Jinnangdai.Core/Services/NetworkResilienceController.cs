using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace Jinnangdai.Core.Services;

public enum NetworkResiliencePhase
{
    Normal,
    Degraded
}

public sealed record NetworkResilienceSnapshot(NetworkResiliencePhase Phase, int ConsecutiveFailures,
    DateTimeOffset? DegradedUntil, string? LastHost, string? LastReason);

// Tracks transient transport failures without changing the normal request path.
// The degraded window is short and self-healing so a temporary outage cannot
// permanently slow healthy connections.
public sealed class NetworkResilienceController
{
    private readonly object _gate = new();
    private readonly Queue<DateTimeOffset> _failures = new();
    private bool _enabled = true;
    private int _successes;
    private NetworkResilienceSnapshot _snapshot = new(NetworkResiliencePhase.Normal, 0, null, null, null);

    public event Action<NetworkResilienceSnapshot>? Changed;
    public bool AutomaticModeEnabled { get { lock (_gate) return _enabled; } }
    public NetworkResilienceSnapshot Snapshot
    {
        get
        {
            NetworkResilienceSnapshot current;
            NetworkResilienceSnapshot? changed = null;
            lock (_gate)
            {
                if (_snapshot.Phase == NetworkResiliencePhase.Degraded &&
                    _snapshot.DegradedUntil is { } degradedUntil && degradedUntil <= DateTimeOffset.UtcNow)
                {
                    _failures.Clear();
                    _successes = 0;
                    changed = _snapshot = new(NetworkResiliencePhase.Normal, 0, null, null, null);
                }
                current = _snapshot;
            }
            if (changed != null) Changed?.Invoke(changed);
            return current;
        }
    }

    public void SetEnabled(bool enabled)
    {
        NetworkResilienceSnapshot? changed = null;
        lock (_gate)
        {
            _enabled = enabled;
            if (!enabled)
            {
                _failures.Clear();
                _successes = 0;
                changed = _snapshot = new(NetworkResiliencePhase.Normal, 0, null, null, null);
            }
        }
        if (changed != null) Changed?.Invoke(changed);
    }

    public void ObserveFailure(string? host, string? reason)
    {
        host = SafeHost(host);
        NetworkResilienceSnapshot? changed = null;
        lock (_gate)
        {
            if (!_enabled) return;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            while (_failures.TryPeek(out var item) && now - item > TimeSpan.FromSeconds(45)) _failures.Dequeue();
            _failures.Enqueue(now);
            _successes = 0;
            if (_failures.Count >= 2)
            {
                DateTimeOffset until = now + TimeSpan.FromMinutes(2);
                changed = _snapshot = new(NetworkResiliencePhase.Degraded, _failures.Count, until, host, reason);
            }
            else
            {
                changed = _snapshot = new(_snapshot.Phase, _failures.Count, _snapshot.DegradedUntil, host, reason);
            }
        }
        Changed?.Invoke(changed);
    }

    public void ObserveSuccess(string? host = null)
    {
        host = SafeHost(host);
        NetworkResilienceSnapshot? changed = null;
        lock (_gate)
        {
            if (!_enabled) return;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (_snapshot.Phase == NetworkResiliencePhase.Degraded && _snapshot.DegradedUntil > now)
            {
                _successes++;
                if (_successes >= 3)
                {
                    _failures.Clear();
                    _successes = 0;
                    changed = _snapshot = new(NetworkResiliencePhase.Normal, 0, null, host, null);
                }
            }
            else if (_snapshot.Phase == NetworkResiliencePhase.Degraded || _failures.Count > 0)
            {
                _failures.Clear();
                _successes = 0;
                changed = _snapshot = new(NetworkResiliencePhase.Normal, 0, null, host, null);
            }
        }
        if (changed != null) Changed?.Invoke(changed);
    }

    public bool ShouldRetry(string method)
    {
        _ = Snapshot;
        lock (_gate)
        {
            if (!_enabled || _snapshot.Phase != NetworkResiliencePhase.Degraded || _snapshot.DegradedUntil <= DateTimeOffset.UtcNow) return false;
            return string.Equals(method, HttpMethod.Get.Method, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(method, HttpMethod.Head.Method, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool IsTransient(Exception error) => error is HttpRequestException or SocketException or TimeoutException or
        IOException or TaskCanceledException;

    public static bool IsTransientStatus(HttpStatusCode status)
    {
        int code = (int)status;
        return code == 408 || code == 425 || code == 429 || code >= 500;
    }

    public static TimeSpan RetryDelay(int attempt) => TimeSpan.FromMilliseconds(attempt switch
    {
        1 => 350,
        2 => 1000,
        _ => 2000
    });

    private static string? SafeHost(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        ? uri.Host : value?.Split('/', '?', '#')[0];
}
