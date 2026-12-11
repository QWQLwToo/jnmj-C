using System.Net;
using System.Net.Sockets;
using System.Text;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

[Collection("Channel transport resources")]
public sealed class SteamWebViewConnectProxyTests
{
    [Theory]
    [InlineData("steamcommunity.com", true)]
    [InlineData("login.steampowered.com", true)]
    [InlineData("cdn.steamstatic.com", true)]
    [InlineData("unknown.steampowered.com", false)]
    [InlineData("unknown.steamstatic.com", false)]
    [InlineData("steamcommunity.com.attacker.test", false)]
    [InlineData("attacker.test", false)]
    [InlineData("127.0.0.1", false)]
    public void ConnectHostPolicyIsLimitedToOfficialSteamTrees(string host, bool allowed) =>
        Assert.Equal(allowed, SteamWebViewConnectProxy.IsAllowedSteamHost(host));

    [Fact]
    public async Task AcceptsBasicProxyChallengeVariantsOnlyFromItsOwnProxyUri()
    {
        var transport = new DelegateTransport((_, _, _, _, _) => throw new InvalidOperationException("No tunnel should be opened."));
        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);
        string uri = proxy.ProxyUri.ToString();
        Assert.True(proxy.IsExpectedProxyUri(uri));
        Assert.False(proxy.IsExpectedProxyUri(uri + "?challenge=ignored"));
        Assert.False(proxy.IsExpectedProxyUri(uri + "#challenge"));
        Assert.True(SteamWebViewConnectProxy.IsBasicChallenge("Proxy-Authenticate: Basic realm=\"jnd-steam-login\""));
        Assert.False(SteamWebViewConnectProxy.IsBasicChallenge("Digest realm=\"jnd-steam-login\""));
        Assert.True(proxy.TryProvideProxyCredentials(uri, "Basic", (_, _) => { }));
        Assert.True(proxy.TryProvideProxyCredentials(uri, "Basic realm=\"browser-proxy\"", (_, _) => { }));
        Assert.False(proxy.TryProvideProxyCredentials(uri, "Digest realm=\"jnd-steam-login\"", (_, _) => { }));
        Assert.False(proxy.TryProvideProxyCredentials("http://127.0.0.1:9/", "Basic", (_, _) => { }));
    }

    [Fact]
    public async Task ConnectChallengeAuthenticatesAndCarriesOpaqueTlsBytes()
    {
        var destination = new TcpListener(IPAddress.Loopback, 0);
        destination.Start();
        int destinationPort = ((IPEndPoint)destination.LocalEndpoint).Port;
        var echoed = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task destinationTask = Task.Run(async () =>
        {
            using var peer = await destination.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
            using var peerStream = peer.GetStream();
            var bytes = new byte[4];
            int count = 0;
            while (count < bytes.Length)
            {
                int read = await peerStream.ReadAsync(bytes.AsMemory(count));
                if (read == 0) break;
                count += read;
            }
            if (count == bytes.Length)
            {
                await peerStream.WriteAsync(bytes);
                await peerStream.FlushAsync();
                echoed.TrySetResult(bytes);
            }
            else echoed.TrySetException(new IOException("fixture stream ended early"));
        });

        var transport = new DelegateTransport((host, port, purpose, mode, token) =>
        {
            Assert.Equal("login.steampowered.com", host);
            Assert.Equal(443, port);
            Assert.Equal(DirectedTrafficPurpose.SteamAuthentication, purpose);
            Assert.Equal(DirectedRouteMode.PreferApprovedRelay, mode);
            return ConnectAsync(destinationPort, token);
        });

        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);
        try
        {
            string challenge;
            using (var unauthenticated = new TcpClient())
            {
                await unauthenticated.ConnectAsync(IPAddress.Loopback, proxy.ProxyUri.Port);
                using var stream = unauthenticated.GetStream();
                await WriteHeaderAsync(stream, "CONNECT login.steampowered.com:443 HTTP/1.1\r\nHost: login.steampowered.com:443\r\n\r\n");
                challenge = await ReadHeaderAsync(stream);
            }
            Assert.Contains("407 Proxy Authentication Required", challenge);
            Assert.Contains("realm=\"jnd-steam-login\"", challenge);

            string? username = null, password = null;
            bool supplied = proxy.TryProvideProxyCredentials(proxy.ProxyUri.ToString(), challenge,
                (user, pass) => { username = user; password = pass; });
            Assert.True(supplied);
            Assert.False(string.IsNullOrEmpty(username));
            Assert.False(string.IsNullOrEmpty(password));
            Assert.False(proxy.TryProvideProxyCredentials("http://127.0.0.1:9/", challenge, (_, _) => { }));

            string authorization = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{password}"));
            using (var browser = new TcpClient())
            {
                await browser.ConnectAsync(IPAddress.Loopback, proxy.ProxyUri.Port);
                using var browserStream = browser.GetStream();
                await WriteHeaderAsync(browserStream,
                    $"CONNECT login.steampowered.com:443 HTTP/1.1\r\nHost: login.steampowered.com:443\r\nProxy-Authorization: Basic {authorization}\r\n\r\n");
                Assert.Contains("200 Connection Established", await ReadHeaderAsync(browserStream));

                byte[] payload = [0x16, 0x03, 0x01, 0x00];
                await browserStream.WriteAsync(payload);
                await browserStream.FlushAsync();
                byte[] received = new byte[payload.Length];
                await browserStream.ReadExactlyAsync(received);
                Assert.Equal(payload, received);
            }
            Assert.Equal(new byte[] { 0x16, 0x03, 0x01, 0x00 }, await echoed.Task.WaitAsync(TimeSpan.FromSeconds(2)));
            await destinationTask.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { destination.Stop(); }
    }

    [Fact]
    public async Task RejectsUnlistedHostAndWrongProxyCredentialsBeforeOpeningTransport()
    {
        int calls = 0;
        var transport = new DelegateTransport((_, _, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<Stream>(new MemoryStream());
        });
        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);

        var wrongCredentials = await SendConnectAsync(proxy, "login.steampowered.com:443", "Basic dXNlcjpwYXNz");
        Assert.Contains("407 Proxy Authentication Required", wrongCredentials);
        var wrongHost = await SendConnectAsync(proxy, "login.steampowered.com.attacker.test:443", null);
        Assert.Contains("403 Forbidden", wrongHost);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task IsolatedSteamWebViewRefusesNonSteamAuthenticationHosts()
    {
        int calls = 0;
        var transport = new DelegateTransport((_, _, purpose, mode, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<Stream>(new MemoryStream());
        });
        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);

        foreach (string host in new[] { "ptlogin2.qq.com", "m.wegame.com.cn", "web.sanguosha.com", "unlisted.steampowered.com" })
        {
            string response = await SendConnectAsync(proxy, host + ":443", null);
            Assert.Contains("403 Forbidden", response);
        }

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task SteamOAuthGameCallbackUsesDirectRouteWithoutEnteringRelay()
    {
        var observed = new TaskCompletionSource<(DirectedTrafficPurpose Purpose, DirectedRouteMode Mode)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new DelegateTransport((_, _, purpose, mode, _) =>
        {
            observed.TrySetResult((purpose, mode));
            return Task.FromResult<Stream>(new MemoryStream());
        });
        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);
        string challenge = await SendConnectAsync(proxy, "10th-ly-login.sanguosha.com:443", null);
        Assert.Contains("407 Proxy Authentication Required", challenge);
        string? username = null, password = null;
        Assert.True(proxy.TryProvideProxyCredentials(proxy.ProxyUri.ToString(), challenge,
            (user, pass) => { username = user; password = pass; }));
        string authorization = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{password}"));

        using var browser = new TcpClient();
        await browser.ConnectAsync(IPAddress.Loopback, proxy.ProxyUri.Port);
        using var stream = browser.GetStream();
        await WriteHeaderAsync(stream,
            $"CONNECT 10th-ly-login.sanguosha.com:443 HTTP/1.1\r\nHost: 10th-ly-login.sanguosha.com:443\r\nProxy-Authorization: Basic {authorization}\r\n\r\n");
        Assert.Contains("200 Connection Established", await ReadHeaderAsync(stream));
        Assert.Equal((DirectedTrafficPurpose.ChannelAuthentication, DirectedRouteMode.DirectOnly),
            await observed.Task.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task ConnectReturnsSanitizedBadGatewayWhenTransportCannotOpenTunnel()
    {
        var transport = new DelegateTransport((_, _, _, _, _) =>
            throw new IOException("fixture-secret-relay-credential"));
        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);
        string challenge = await SendConnectAsync(proxy, "steamcommunity.com:443", null);
        string? username = null, password = null;
        Assert.True(proxy.TryProvideProxyCredentials(proxy.ProxyUri.ToString(), challenge,
            (user, pass) => { username = user; password = pass; }));
        string authorization = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{password}"));

        string response = await SendConnectAsync(proxy, "steamcommunity.com:443", "Basic " + authorization);
        Assert.Contains("502 Bad Gateway", response);
        Assert.DoesNotContain("fixture-secret", response);
    }

    [Fact]
    public async Task MalformedAndDuplicateAuthorizationHeadersAreRejected()
    {
        int calls = 0;
        var transport = new DelegateTransport((_, _, _, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<Stream>(new MemoryStream());
        });
        await using var proxy = await SteamWebViewConnectProxy.StartAsync(transport);

        var wrongPort = await SendConnectAsync(proxy, "steamcommunity.com:444", null);
        Assert.Contains("400 Bad Request", wrongPort);
        var duplicate = await SendConnectAsync(proxy, "steamcommunity.com:443",
            "Basic one\r\nProxy-Authorization: Basic two");
        Assert.Contains("400 Bad Request", duplicate);
        Assert.Equal(0, calls);
    }

    private static async Task<Stream> ConnectAsync(int port, CancellationToken token)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(IPAddress.Loopback, port, token);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }

    private static async Task WriteHeaderAsync(NetworkStream stream, string value) =>
        await stream.WriteAsync(Encoding.ASCII.GetBytes(value));

    private static async Task<string> ReadHeaderAsync(NetworkStream stream)
    {
        using var buffer = new MemoryStream();
        var one = new byte[1];
        while (buffer.Length < 8192)
        {
            int read = await stream.ReadAsync(one.AsMemory());
            if (read == 0) throw new EndOfStreamException();
            buffer.WriteByte(one[0]);
            if (buffer.Length >= 4)
            {
                byte[] bytes = buffer.GetBuffer();
                int length = checked((int)buffer.Length);
                if (bytes[length - 4] == '\r' && bytes[length - 3] == '\n' && bytes[length - 2] == '\r' && bytes[length - 1] == '\n')
                    return Encoding.ASCII.GetString(bytes, 0, length);
            }
        }
        throw new InvalidDataException("fixture response header exceeded limit");
    }

    private static async Task<string> SendConnectAsync(SteamWebViewConnectProxy proxy, string authority, string? authorization)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, proxy.ProxyUri.Port);
        using var stream = client.GetStream();
        string headers = authorization == null ? "" : "Proxy-Authorization: " + authorization + "\r\n";
        await WriteHeaderAsync(stream, $"CONNECT {authority} HTTP/1.1\r\nHost: {authority}\r\n{headers}\r\n");
        return await ReadHeaderAsync(stream);
    }

    private sealed class DelegateTransport(
        Func<string, int, DirectedTrafficPurpose, DirectedRouteMode, CancellationToken, Task<Stream>> open) : IDirectedTransport
    {
        public event Action<DirectedRouteSnapshot>? RouteChanged { add { } remove { } }
        public Task<Stream> OpenConnectionAsync(string host, int port, DirectedTrafficPurpose purpose, DirectedRouteMode mode, CancellationToken cancellationToken) =>
            open(host, port, purpose, mode, cancellationToken);
    }
}
