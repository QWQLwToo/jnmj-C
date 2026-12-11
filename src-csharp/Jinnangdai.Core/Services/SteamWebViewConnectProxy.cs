using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Jinnangdai.Core.Services;

/// <summary>
/// A loopback-only, per-process CONNECT bridge for the isolated Steam login
/// WebView. It forwards encrypted TLS bytes through the application's approved
/// transport and never terminates or inspects the destination TLS session.
/// </summary>
public sealed class SteamWebViewConnectProxy : IAsyncDisposable
{
    private const int HeaderLimit = 8192;
    private const int MaxConnections = 24;
    private const string AuthRealm = "jnd-steam-login";
    private const string SteamGameCallbackHost = "10th-ly-login.sanguosha.com";

    private readonly IDirectedTransport _transport;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _capacity = new(MaxConnections, MaxConnections);
    private readonly ConcurrentDictionary<int, Task> _connections = new();
    private readonly string _username = "jnd-webview";
    private readonly string _password;
    private readonly string _expectedAuthorization;
    private readonly Task _acceptLoop;
    private int _nextConnection;
    private int _disposed;

    private SteamWebViewConnectProxy(IDirectedTransport transport)
    {
        _transport = transport;
        _password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _expectedAuthorization = "Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_username}:{_password}"));
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(16);
        var endpoint = (IPEndPoint)_listener.LocalEndpoint;
        ProxyUri = new Uri($"http://127.0.0.1:{endpoint.Port}/", UriKind.Absolute);
        _acceptLoop = AcceptLoopAsync(_lifetime.Token);
    }

    public Uri ProxyUri { get; }

    /// <summary>Only the non-secret loopback endpoint is placed in Chromium arguments.</summary>
    public string BrowserArguments => $"--proxy-server={ProxyUri.GetLeftPart(UriPartial.Authority)} --proxy-bypass-list=<-loopback>";

    public static Task<SteamWebViewConnectProxy> StartAsync(IDirectedTransport transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        return Task.FromResult(new SteamWebViewConnectProxy(transport));
    }

    /// <summary>Supply ephemeral credentials only for this listener's Basic proxy challenge.</summary>
    public bool TryProvideProxyCredentials(string? challengedUri, string? challenge, Action<string, string> provide)
    {
        ArgumentNullException.ThrowIfNull(provide);
        if (Volatile.Read(ref _disposed) != 0 || !IsExpectedProxyUri(challengedUri) || !IsBasicChallenge(challenge))
            return false;

        provide(_username, _password);
        return true;
    }

    internal bool IsExpectedProxyUri(string? challengedUri)
    {
        return Uri.TryCreate(challengedUri, UriKind.Absolute, out var uri) &&
            uri.Scheme.Equals(ProxyUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
            uri.Host.Equals(ProxyUri.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == ProxyUri.Port &&
            uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.UserInfo) &&
            string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
    }

    internal static bool IsBasicChallenge(string? challenge)
    {
        if (string.IsNullOrWhiteSpace(challenge)) return false;
        foreach (string line in challenge.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = line.Trim();
            int colon = candidate.IndexOf(':');
            if (colon >= 0)
            {
                if (!candidate[..colon].Equals("Proxy-Authenticate", StringComparison.OrdinalIgnoreCase)) continue;
                candidate = candidate[(colon + 1)..].TrimStart();
            }
            ReadOnlySpan<char> value = candidate.AsSpan().Trim();
            int separator = value.IndexOfAny(' ', '\t');
            ReadOnlySpan<char> scheme = separator < 0 ? value : value[..separator];
            if (scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested) { break; }
            catch (SocketException) when (cancellationToken.IsCancellationRequested) { break; }

            if (!_capacity.Wait(0))
            {
                client.Dispose();
                continue;
            }

            int id = Interlocked.Increment(ref _nextConnection);
            var task = HandleClientAsync(client, cancellationToken);
            _connections[id] = task;
            _ = task.ContinueWith(completed =>
            {
                _connections.TryRemove(id, out var ignored);
                _capacity.Release();
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken lifetime)
    {
        using (client)
        using (var stream = client.GetStream())
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime))
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                string? header = await ReadHeaderAsync(stream, deadline.Token).ConfigureAwait(false);
                if (header == null) return;
                if (!TryParseRequest(header, out var host, out var authorization))
                {
                    await WriteResponseAsync(stream, 400, "Bad Request", deadline.Token).ConfigureAwait(false);
                    return;
                }
                bool steamHost = IsAllowedSteamHost(host);
                bool callbackHost = host.Equals(SteamGameCallbackHost, StringComparison.OrdinalIgnoreCase);
                // This listener is owned by the isolated Steam authorization
                // WebView. Never let its global Chromium proxy arguments become
                // a general relay for QQ, WeGame, game traffic or arbitrary
                // authentication hosts, even when another app component allows
                // those hosts in its own GM transport.
                if (!steamHost && !callbackHost)
                {
                    await WriteResponseAsync(stream, 403, "Forbidden", deadline.Token).ConfigureAwait(false);
                    return;
                }
                if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(authorization ?? ""), Encoding.ASCII.GetBytes(_expectedAuthorization)))
                {
                    await WriteResponseAsync(stream, 407, "Proxy Authentication Required", deadline.Token, $"Proxy-Authenticate: Basic realm=\"{AuthRealm}\"\r\n").ConfigureAwait(false);
                    return;
                }
                if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
                {
                    await WriteResponseAsync(stream, 502, "Bad Gateway", deadline.Token).ConfigureAwait(false);
                    return;
                }

                Stream upstream;
                try
                {
                    upstream = await _transport.OpenConnectionAsync(host, 443,
                        steamHost ? DirectedTrafficPurpose.SteamAuthentication : DirectedTrafficPurpose.ChannelAuthentication,
                        steamHost ? DirectedRouteMode.PreferApprovedRelay : DirectedRouteMode.DirectOnly,
                        deadline.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
                {
                    await WriteResponseAsync(stream, 502, "Bad Gateway", lifetime).ConfigureAwait(false);
                    return;
                }
                using (upstream)
                {
                    await WriteResponseAsync(stream, 200, "Connection Established", deadline.Token, closeConnection: false).ConfigureAwait(false);

                    using var tunnel = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
                    Task toDestination = stream.CopyToAsync(upstream, tunnel.Token);
                    Task toBrowser = upstream.CopyToAsync(stream, tunnel.Token);
                    await Task.WhenAny(toDestination, toBrowser).ConfigureAwait(false);
                    tunnel.Cancel();
                    await IgnoreTunnelEndAsync(toDestination).ConfigureAwait(false);
                    await IgnoreTunnelEndAsync(toBrowser).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException) { }
        }
    }

    private static async Task<string?> ReadHeaderAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[HeaderLimit];
        int count = 0;
        var one = new byte[1];
        while (count < buffer.Length)
        {
            int read = await stream.ReadAsync(one.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) return null;
            buffer[count++] = one[0];
            if (count >= 4 && buffer[count - 4] == '\r' && buffer[count - 3] == '\n' && buffer[count - 2] == '\r' && buffer[count - 1] == '\n')
                return Encoding.ASCII.GetString(buffer, 0, count);
        }
        return null;
    }

    private static bool TryParseRequest(string header, out string host, out string? authorization)
    {
        host = "";
        authorization = null;
        var lines = header.Split("\r\n", StringSplitOptions.None);
        if (lines.Length < 2) return false;
        var request = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (request.Length != 3 || request[0] != "CONNECT" || request[2] is not ("HTTP/1.1" or "HTTP/1.0")) return false;

        string authority = request[1];
        int colon = authority.LastIndexOf(':');
        if (colon <= 0 || authority.IndexOf(':') != colon || authority.AsSpan(colon + 1).SequenceEqual("443") == false) return false;
        string candidate = authority[..colon].TrimEnd('.');
        if (Uri.CheckHostName(candidate) != UriHostNameType.Dns) return false;
        try { host = new IdnMapping().GetAscii(candidate).ToLowerInvariant(); }
        catch (ArgumentException) { return false; }

        int authCount = 0;
        foreach (string line in lines.Skip(1))
        {
            int separator = line.IndexOf(':');
            if (separator <= 0) continue;
            if (!line[..separator].Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase)) continue;
            authCount++;
            authorization = line[(separator + 1)..].Trim();
        }
        return authCount <= 1;
    }

    internal static bool IsAllowedSteamHost(string host) => DirectedTransport.IsSteamAuthenticationHost(host);

    private static async Task WriteResponseAsync(NetworkStream stream, int status, string reason, CancellationToken token,
        string extraHeaders = "", bool closeConnection = true)
    {
        string termination = closeConnection ? "Connection: close\r\nContent-Length: 0\r\n" : "";
        byte[] response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {reason}\r\n{extraHeaders}{termination}\r\n");
        await stream.WriteAsync(response, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    private static async Task IgnoreTunnelEndAsync(Task task)
    {
        try { await task.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
    }

    internal string ExpectedProxyAuthorizationForTests => _expectedAuthorization;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _lifetime.Cancel();
        _listener.Stop();
        try { await _acceptLoop.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        Task[] pending = _connections.Values.ToArray();
        if (pending.Length != 0)
        {
            try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or IOException or SocketException) { }
        }
        _lifetime.Dispose();
        _capacity.Dispose();
        GC.SuppressFinalize(this);
    }
}
