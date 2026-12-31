using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jinnangdai.Core.Services;

/// <summary>
/// Connects to the user's explicitly enabled Watt Toolkit SOCKS5 listener on
/// loopback. Destination TLS remains end-to-end; this class only negotiates a
/// SOCKS5 CONNECT tunnel and never changes OS network configuration.
/// </summary>
public sealed class WattSocks5TlsRelay(int localPort) : IApprovedTlsRelay
{
    public const int DefaultLocalPort = 8868;
    private static readonly IPAddress Loopback = IPAddress.Loopback;

    public int LocalPort { get; } = localPort is >= 1 and <= 65535
        ? localPort
        : throw new ArgumentOutOfRangeException(nameof(localPort));

    /// <summary>Checks the configured loopback endpoint without sending any destination or credential data.</summary>
    public static async Task<bool> ProbeNoAuthListenerAsync(int localPort, CancellationToken cancellationToken = default)
    {
        if (localPort is < 1 or > 65535) return false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using var client = new TcpClient(AddressFamily.InterNetwork);
            await client.ConnectAsync(Loopback, localPort, deadline.Token).ConfigureAwait(false);
            using var stream = client.GetStream();
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 }, deadline.Token).ConfigureAwait(false);
            byte[] response = new byte[2];
            await ReadExactlyAsync(stream, response, deadline.Token).ConfigureAwait(false);
            return response[0] == 0x05 && response[1] == 0x00;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException) { return false; }
    }

    public async Task<Stream> OpenTunnelAsync(string host, int port, CancellationToken cancellationToken)
    {
        if (port != 443) throw new ArgumentOutOfRangeException(nameof(port), "Only TLS port 443 is supported.");
        string destination = CanonicalHost(host);
        if (!DirectedTransport.Shared.IsRelayTarget(destination, port, DirectedTrafficPurpose.SteamAuthentication) &&
            !DirectedTransport.Shared.IsRelayTarget(destination, port, DirectedTrafficPurpose.GitHubUpdate))
            throw new ArgumentException("The destination is outside the approved login and download host list.", nameof(host));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));

        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        NetworkStream? stream = null;
        bool transferred = false;
        try
        {
            await socket.ConnectAsync(Loopback, LocalPort, deadline.Token).ConfigureAwait(false);
            stream = new NetworkStream(socket, ownsSocket: true);

            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 }, deadline.Token).ConfigureAwait(false);
            byte[] method = new byte[2];
            await ReadExactlyAsync(stream, method, deadline.Token).ConfigureAwait(false);
            if (method[0] != 0x05 || method[1] != 0x00)
                throw new HttpRequestException("The local SOCKS5 listener did not accept no-auth mode.");

            byte[] hostBytes = Encoding.ASCII.GetBytes(destination);
            if (hostBytes.Length is < 1 or > 255) throw new ArgumentException("The destination host is too long.", nameof(host));
            byte[] request = new byte[7 + hostBytes.Length];
            request[0] = 0x05; request[1] = 0x01; request[2] = 0x00; request[3] = 0x03;
            request[4] = (byte)hostBytes.Length;
            hostBytes.CopyTo(request, 5);
            request[^2] = (byte)(port >> 8); request[^1] = (byte)port;
            await stream.WriteAsync(request, deadline.Token).ConfigureAwait(false);

            byte[] response = new byte[4];
            await ReadExactlyAsync(stream, response, deadline.Token).ConfigureAwait(false);
            if (response[0] != 0x05 || response[1] != 0x00 || response[2] != 0x00)
                throw new HttpRequestException("The local SOCKS5 listener rejected the TLS tunnel.");
            int addressLength = response[3] switch
            {
                0x01 => 4,
                0x04 => 16,
                0x03 => await ReadByteAsync(stream, deadline.Token).ConfigureAwait(false),
                _ => throw new HttpRequestException("The local SOCKS5 listener returned an invalid address type.")
            };
            byte[] boundAddressAndPort = new byte[addressLength + 2];
            await ReadExactlyAsync(stream, boundAddressAndPort, deadline.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            transferred = true;
            return stream;
        }
        finally
        {
            if (!transferred)
            {
                if (stream != null) await stream.DisposeAsync().ConfigureAwait(false);
                else socket.Dispose();
            }
        }
    }

    private static string CanonicalHost(string host)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        string candidate = host.Trim().TrimEnd('.');
        if (IPAddress.TryParse(candidate, out _) || Uri.CheckHostName(candidate) != UriHostNameType.Dns)
            throw new ArgumentException("A DNS destination is required.", nameof(host));
        return new System.Globalization.IdnMapping().GetAscii(candidate).ToLowerInvariant();
    }

    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (count == 0) throw new IOException("The local SOCKS5 listener closed during negotiation.");
            offset += count;
        }
    }

    private static async Task<int> ReadByteAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[1];
        await ReadExactlyAsync(stream, buffer, cancellationToken).ConfigureAwait(false);
        return buffer[0];
    }
}
