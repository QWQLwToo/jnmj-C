using System.Net;
using System.Net.Sockets;
using System.Text;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class WattSocks5TlsRelayTests
{
    [Fact]
    public async Task ProbesTheConfiguredNoAuthSocksListenerWithoutOpeningATunnel()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
            using var stream = client.GetStream();
            byte[] greeting = new byte[3]; await ReadExactlyAsync(stream, greeting);
            Assert.Equal(new byte[] { 5, 1, 0 }, greeting);
            await stream.WriteAsync(new byte[] { 5, 0 });
        });

        Assert.True(await WattSocks5TlsRelay.ProbeNoAuthListenerAsync(port));
        await server.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ProbeRejectsUnavailableAndNonSocksListeners()
    {
        using var unavailable = new TcpListener(IPAddress.Loopback, 0);
        unavailable.Start();
        int closedPort = ((IPEndPoint)unavailable.LocalEndpoint).Port;
        unavailable.Stop();
        Assert.False(await WattSocks5TlsRelay.ProbeNoAuthListenerAsync(closedPort));
        Assert.False(await WattSocks5TlsRelay.ProbeNoAuthListenerAsync(0));

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
            using var stream = client.GetStream();
            byte[] greeting = new byte[3]; await ReadExactlyAsync(stream, greeting);
            await stream.WriteAsync(new byte[] { 5, 2 });
        });
        Assert.False(await WattSocks5TlsRelay.ProbeNoAuthListenerAsync(port));
        await server.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task UsesLoopbackNoAuthSocksAndPreservesOpaqueTlsBytes()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var acceptedDestination = new TaskCompletionSource<(string Host, int Port)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
            using var stream = client.GetStream();
            byte[] greeting = new byte[3]; await ReadExactlyAsync(stream, greeting);
            Assert.Equal(new byte[] { 5, 1, 0 }, greeting);
            await stream.WriteAsync(new byte[] { 5, 0 });

            byte[] prefix = new byte[5]; await ReadExactlyAsync(stream, prefix);
            Assert.Equal(new byte[] { 5, 1, 0, 3 }, prefix[..4]);
            byte[] addressAndPort = new byte[prefix[4] + 2]; await ReadExactlyAsync(stream, addressAndPort);
            string host = Encoding.ASCII.GetString(addressAndPort, 0, prefix[4]);
            int destinationPort = addressAndPort[^2] * 256 + addressAndPort[^1];
            acceptedDestination.TrySetResult((host, destinationPort));
            await stream.WriteAsync(new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 0x12, 0x34 });
            await stream.WriteAsync(Encoding.ASCII.GetBytes("opaque-tls-fixture"));
            byte[] sink = new byte[1];
            try { _ = await stream.ReadAsync(sink).AsTask().WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (IOException) { }
        });

        await using var tunnel = await new WattSocks5TlsRelay(port).OpenTunnelAsync("LOGIN.SteamPowered.com.", 443, default);
        Assert.Equal(("login.steampowered.com", 443), await acceptedDestination.Task.WaitAsync(TimeSpan.FromSeconds(3)));
        byte[] fixture = new byte["opaque-tls-fixture".Length];
        await ReadExactlyAsync(tunnel, fixture);
        Assert.Equal("opaque-tls-fixture", Encoding.ASCII.GetString(fixture));
        await tunnel.DisposeAsync();
        await server.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void RejectsInvalidLocalPort(int port) => Assert.Throws<ArgumentOutOfRangeException>(() => new WattSocks5TlsRelay(port));

    [Theory]
    [InlineData("attacker.test")]
    [InlineData("unknown.steampowered.com")]
    [InlineData("api.github.com")]
    public async Task RejectsUnapprovedHostBeforeOpeningLocalSocket(string host) =>
        await Assert.ThrowsAsync<ArgumentException>(() => new WattSocks5TlsRelay(1080).OpenTunnelAsync(host, 443, default));

    [Fact]
    public async Task OnlyRequestsTlsPortAndRejectsSocksAuthenticationRequirement()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new WattSocks5TlsRelay(1080).OpenTunnelAsync("steamcommunity.com", 80, default));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
            using var stream = client.GetStream();
            byte[] greeting = new byte[3]; await ReadExactlyAsync(stream, greeting);
            await stream.WriteAsync(new byte[] { 5, 2 });
        });
        await Assert.ThrowsAsync<HttpRequestException>(() => new WattSocks5TlsRelay(port).OpenTunnelAsync("steamcommunity.com", 443, default));
        await server.WaitAsync(TimeSpan.FromSeconds(3));
    }

    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer[offset..]);
            if (read == 0) throw new IOException("Unexpected end of SOCKS fixture stream.");
            offset += read;
        }
    }
}
