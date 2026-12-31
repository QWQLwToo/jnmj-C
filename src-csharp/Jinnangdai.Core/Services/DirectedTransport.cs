using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Core.Services;

public enum DirectedTrafficPurpose
{
    ChannelAuthentication,
    SteamAuthentication,
    GitHubUpdate
}

public enum DirectedRouteMode
{
    DirectOnly,
    PreferApprovedRelay
}

public enum DirectedRouteState
{
    Direct,
    Relaying,
    DirectFallback,
    Offline
}

public sealed record DirectedRouteSnapshot(DirectedRouteState State, DirectedTrafficPurpose Purpose, string Host, string ErrorCode);

/// <summary>
/// Opens a byte stream for the official destination. A relay implementation must
/// authenticate its own encrypted connection and tunnel the destination TLS bytes
/// unchanged; the owning SocketsHttpHandler still validates the official TLS peer.
/// </summary>
public interface IApprovedTlsRelay
{
    Task<System.IO.Stream> OpenTunnelAsync(string host, int port, CancellationToken cancellationToken);
}

public interface IDirectedTransport
{
    event Action<DirectedRouteSnapshot>? RouteChanged;

    Task<System.IO.Stream> OpenConnectionAsync(
        string host,
        int port,
        DirectedTrafficPurpose purpose,
        DirectedRouteMode mode,
        CancellationToken cancellationToken);
}

/// <summary>
/// Application-scoped, domain-limited transport for login and update traffic.
/// It changes no operating-system network settings. Without an explicitly supplied
/// approved relay it uses fresh DNS results and direct TLS connections only.
/// </summary>
public sealed class DirectedTransport : IDirectedTransport
{
    /// <summary>One application transport shared by channel requests, Steam WebView CONNECT, and GitHub updates.</summary>
    public static DirectedTransport Shared { get; } = new();

    private static readonly HashSet<string> SteamHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "steamcommunity.com", "api.steampowered.com", "login.steampowered.com", "store.steampowered.com",
        "help.steampowered.com", "cdn.steamstatic.com", "community.cloudflare.steamstatic.com",
        "store.cloudflare.steamstatic.com", "shared.cloudflare.steamstatic.com",
        // The current official Steam login page serves its stylesheet and
        // scripts from Fastly and its logo from store.steamstatic.com. Keep
        // these as exact hosts; do not widen this to a wildcard CDN rule.
        "cdn.fastly.steamstatic.com", "store.steamstatic.com"
    };
    private static readonly HashSet<string> GitHubHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com", "release-assets.githubusercontent.com",
        "objects.githubusercontent.com", "github-releases.githubusercontent.com"
    };
    private readonly object _gate = new();
    private readonly Func<string, int, CancellationToken, Task<System.IO.Stream>> _connectDirect;
    private IApprovedTlsRelay? _relay;
    private bool _relayEnabled;
    private long _revision;
    private DateTimeOffset _retryRelayAfter;
    private readonly HashSet<RetiringRelayStream> _relayStreams = new();

    public DirectedTransport() : this(ConnectDirectAsync) { }

    internal DirectedTransport(Func<string, int, CancellationToken, Task<System.IO.Stream>> connectDirect) =>
        _connectDirect = connectDirect;

    public event Action<DirectedRouteSnapshot>? RouteChanged;

    public void ConfigureApprovedRelay(IApprovedTlsRelay? relay, bool enabled)
    {
        RetiringRelayStream[] retired;
        lock (_gate)
        {
            _relay = relay;
            _relayEnabled = relay != null && enabled;
            _retryRelayAfter = default;
            _revision++;
            retired = _relayStreams.ToArray();
            _relayStreams.Clear();
        }
        foreach (var stream in retired) stream.Dispose();
    }

    public bool IsRelayTarget(string host, int port, DirectedTrafficPurpose purpose)
    {
        if (port != 443 || string.IsNullOrWhiteSpace(host)) return false;
        return purpose switch
        {
            DirectedTrafficPurpose.SteamAuthentication => IsSteamAuthenticationHost(host),
            DirectedTrafficPurpose.GitHubUpdate => GitHubHosts.Contains(host),
            _ => false
        };
    }

    internal static bool IsSteamAuthenticationHost(string host) => SteamHosts.Contains(host);

    public async Task<System.IO.Stream> OpenConnectionAsync(
        string host,
        int port,
        DirectedTrafficPurpose purpose,
        DirectedRouteMode mode,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));

        IApprovedTlsRelay? relay;
        long revision;
        lock (_gate)
        {
            revision = _revision;
            relay = _relayEnabled && DateTimeOffset.UtcNow >= _retryRelayAfter &&
                mode == DirectedRouteMode.PreferApprovedRelay && IsRelayTarget(host, port, purpose) ? _relay : null;
        }
        if (relay != null)
        {
            try
            {
                using var relayDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                relayDeadline.CancelAfter(TimeSpan.FromSeconds(3));
                // A third-party relay may ignore cancellation. Bound the wait
                // ourselves and dispose any stream it produces after retirement.
                var opening = Task.Run(() => relay.OpenTunnelAsync(host, port, relayDeadline.Token), CancellationToken.None);
                System.IO.Stream stream;
                try { stream = await opening.WaitAsync(relayDeadline.Token).ConfigureAwait(false); }
                catch
                {
                    _ = opening.ContinueWith(task =>
                    {
                        if (task.Status == TaskStatus.RanToCompletion) task.Result.Dispose();
                        else _ = task.Exception;
                    }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    throw;
                }
                bool retired;
                lock (_gate)
                {
                    retired = revision != _revision;
                    if (!retired && !cancellationToken.IsCancellationRequested)
                    {
                        var tracked = new RetiringRelayStream(stream, RemoveStream);
                        _relayStreams.Add(tracked);
                        stream = tracked;
                    }
                }
                if (cancellationToken.IsCancellationRequested || retired)
                {
                    stream.Dispose();
                    cancellationToken.ThrowIfCancellationRequested();
                    return await _connectDirect(host, port, cancellationToken).ConfigureAwait(false);
                }
                Publish(new(DirectedRouteState.Relaying, purpose, host, ""));
                return stream;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Publish(new(DirectedRouteState.DirectFallback, purpose, host, "cancelled"));
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                // Fail closed to a direct, certificate-validated request. The
                // stable code is safe for the runtime event stream; ex.Message
                // can contain proxy credentials and must never be published.
                Publish(new(DirectedRouteState.DirectFallback, purpose, host, Classify(ex)));
                lock (_gate) if (revision == _revision) _retryRelayAfter = DateTimeOffset.UtcNow.AddSeconds(30);
                if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
            }
        }

        try
        {
            var stream = await _connectDirect(host, port, cancellationToken).ConfigureAwait(false);
            if (relay == null) Publish(new(DirectedRouteState.Direct, purpose, host, ""));
            return stream;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            Publish(new(DirectedRouteState.Offline, purpose, host, Classify(ex)));
            throw;
        }
    }

    public HttpMessageHandler CreateHandler(DirectedTrafficPurpose purpose, DirectedRouteMode mode = DirectedRouteMode.PreferApprovedRelay)
    {
        return new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = async (context, cancellationToken) => await OpenConnectionAsync(
                context.DnsEndPoint.Host,
                context.DnsEndPoint.Port,
                purpose,
                mode,
                cancellationToken).ConfigureAwait(false)
        };
    }

    internal static Task<System.IO.Stream> ConnectDirectAsync(string host, int port, CancellationToken cancellationToken) =>
        ConnectDirectAsync(host, port, cancellationToken, static () => new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true });

    internal static async Task<System.IO.Stream> ConnectDirectAsync(
        string host, int port, CancellationToken cancellationToken, Func<Socket> socketFactory)
    {
        // Socket.ConnectAsync resolves a fresh address set and handles both IP
        // families. One owner releases it on every unsuccessful path.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        var socket = socketFactory();
        bool transferred = false;
        try
        {
            await socket.ConnectAsync(host, port, deadline.Token).ConfigureAwait(false);
            var stream = new NetworkStream(socket, ownsSocket: true);
            transferred = true;
            return stream;
        }
        finally { if (!transferred) socket.Dispose(); }
    }

    private void Publish(DirectedRouteSnapshot snapshot)
    {
        ChannelRuntimeEvents.RouteChanged(snapshot);
        try { RouteChanged?.Invoke(snapshot); }
        catch { /* Observability listeners cannot fail a network request. */ }
    }

    private void RemoveStream(RetiringRelayStream stream) { lock (_gate) _relayStreams.Remove(stream); }

    private sealed class RetiringRelayStream(System.IO.Stream inner, Action<RetiringRelayStream> removed) : System.IO.Stream
    {
        private int _disposed;
        public override bool CanRead => Volatile.Read(ref _disposed) == 0 && inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => Volatile.Read(ref _disposed) == 0 && inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken token) => inner.FlushAsync(token);
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => inner.ReadAsync(buffer, token);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default) => inner.WriteAsync(buffer, token);
        public override long Seek(long offset, System.IO.SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        protected override void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                try { if (disposing) inner.Dispose(); }
                finally { removed(this); }
            }
            base.Dispose(disposing);
        }
    }

    private static string Classify(Exception exception) => exception switch
    {
        AuthenticationException => "relay_tls_failure",
        SocketException => "connect_failure",
        HttpRequestException => "relay_protocol_failure",
        OperationCanceledException => "relay_timeout",
        _ when exception is AggregateException aggregate && aggregate.InnerExceptions.Any(e => e is AuthenticationException) => "relay_tls_failure",
        _ when exception is AggregateException aggregate && aggregate.InnerExceptions.Any(e => e is SocketException) => "connect_failure",
        _ => "relay_unavailable"
    };
}
