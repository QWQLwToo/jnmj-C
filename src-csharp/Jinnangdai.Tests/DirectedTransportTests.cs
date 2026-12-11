using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Jinnangdai.Core.Logging;
using Jinnangdai.Common.Diagnostics;
using Xunit;

namespace Jinnangdai.Tests;

[CollectionDefinition("Channel transport resources", DisableParallelization = true)]
public sealed class ChannelTransportResourceCollection { }

[Collection("Channel transport resources")]
public sealed class DirectedTransportTests
{
    [Theory]
    [InlineData("api.steampowered.com", 443, DirectedTrafficPurpose.SteamAuthentication, true)]
    [InlineData("store.steampowered.com", 443, DirectedTrafficPurpose.SteamAuthentication, true)]
    [InlineData("cdn.fastly.steamstatic.com", 443, DirectedTrafficPurpose.SteamAuthentication, true)]
    [InlineData("store.steamstatic.com", 443, DirectedTrafficPurpose.SteamAuthentication, true)]
    [InlineData("steamcommunity.com.attacker.test", 443, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("unknown.steampowered.com", 443, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("unknown.steamstatic.com", 443, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("attacker.fastly.steamstatic.com", 443, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("steamstatic.com.attacker.test", 443, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("steampowered.com.attacker.test", 443, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("steamcommunity.com", 80, DirectedTrafficPurpose.SteamAuthentication, false)]
    [InlineData("steamcommunity.com", 443, DirectedTrafficPurpose.GitHubUpdate, false)]
    [InlineData("api.github.com", 443, DirectedTrafficPurpose.GitHubUpdate, false)]
    [InlineData("release-assets.githubusercontent.com", 443, DirectedTrafficPurpose.GitHubUpdate, true)]
    [InlineData("attacker.githubusercontent.com", 443, DirectedTrafficPurpose.GitHubUpdate, false)]
    [InlineData("github.com", 8443, DirectedTrafficPurpose.GitHubUpdate, false)]
    [InlineData("github.com", 443, DirectedTrafficPurpose.ChannelAuthentication, false)]
    public void RelayTargetsAreExactAndPurposeBound(string host, int port, DirectedTrafficPurpose purpose, bool allowed) =>
        Assert.Equal(allowed, new DirectedTransport().IsRelayTarget(host, port, purpose));

    [Fact]
    public async Task GitHubReleasePagesAreTheOnlyGithubAssetUrlsAccepted()
    {
        string folder = Path.Combine(Path.GetTempPath(), "jnd-github-scope-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var handler = new DownloadHandler("fixture");
            var service = new GitHubUpdateService(new HttpClient(handler));
            await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAssetAsync("https://github.com/owner/repo/issues/1", folder));
            await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAssetAsync("https://api.github.com/repos/owner/repo/releases", folder));
            Assert.Equal(0, handler.Calls);
            await service.DownloadAssetAsync("https://github.com/owner/repo/releases/download/v1/fixture.zip", folder);
            Assert.Equal(1, handler.Calls);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task RelayFailureBacksOffAndDirectOnlyNeverCallsRelay()
    {
        int directCalls = 0;
        var transport = new DirectedTransport((_, _, _) => { directCalls++; return Task.FromResult<Stream>(new MemoryStream()); });
        var relay = new Relay((_, _, _) => throw new AuthenticationException("secret-token-in-node-error"));
        var states = new List<DirectedRouteSnapshot>(); transport.RouteChanged += states.Add;
        transport.ConfigureApprovedRelay(relay, true);
        using var one = await transport.OpenConnectionAsync("steamcommunity.com", 443, DirectedTrafficPurpose.SteamAuthentication, DirectedRouteMode.PreferApprovedRelay, default);
        using var two = await transport.OpenConnectionAsync("steamcommunity.com", 443, DirectedTrafficPurpose.SteamAuthentication, DirectedRouteMode.PreferApprovedRelay, default);
        using var three = await transport.OpenConnectionAsync("steamcommunity.com", 443, DirectedTrafficPurpose.SteamAuthentication, DirectedRouteMode.DirectOnly, default);
        Assert.Equal(1, relay.Calls); Assert.Equal(3, directCalls);
        Assert.Contains(states, s => s.State == DirectedRouteState.DirectFallback && s.ErrorCode == "relay_tls_failure");
        Assert.DoesNotContain("secret-token", JsonSerializer.Serialize(states));
        transport.ConfigureApprovedRelay(relay, false);
        using var four = await transport.OpenConnectionAsync("steamcommunity.com", 443, DirectedTrafficPurpose.SteamAuthentication, DirectedRouteMode.PreferApprovedRelay, default);
        Assert.Equal(1, relay.Calls);
    }

    [Fact]
    public async Task CancellationNeverStartsFallbackOrAcceptsLateRelayStream()
    {
        using var cancel = new CancellationTokenSource();
        int directCalls = 0;
        var transport = new DirectedTransport((_, _, _) => { directCalls++; return Task.FromResult<Stream>(new MemoryStream()); });
        var stream = new MemoryStream();
        transport.ConfigureApprovedRelay(new Relay((_, _, _) => { cancel.Cancel(); return Task.FromResult<Stream>(stream); }), true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.OpenConnectionAsync("steamcommunity.com", 443,
            DirectedTrafficPurpose.SteamAuthentication, DirectedRouteMode.PreferApprovedRelay, cancel.Token));
        Assert.Equal(0, directCalls); Assert.False(stream.CanRead);
    }

    [Fact]
    public async Task DisableDuringConnectRetiresLateTunnel()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new DirectedTransport((_, _, _) => Task.FromResult<Stream>(new MemoryStream()));
        transport.ConfigureApprovedRelay(new Relay((_, _, _) => { started.SetResult(); return release.Task; }), true);
        var task = transport.OpenConnectionAsync("release-assets.githubusercontent.com", 443, DirectedTrafficPurpose.GitHubUpdate, DirectedRouteMode.PreferApprovedRelay, default);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        transport.ConfigureApprovedRelay(null, false);
        var late = new MemoryStream(); release.SetResult(late);
        using var result = await task;
        Assert.False(late.CanRead); Assert.True(result.CanRead);
    }

    [Fact]
    public async Task FailedConnectionsReleaseSocketsAndCancellationHasNoFallbackLoop()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        // Observe the socket owner directly: process-wide handle counts also
        // include unrelated runtime handles and are noisy under a full test run.
        var sockets = new List<Socket>();
        Socket CreateSocket() { var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true }; sockets.Add(socket); return socket; }
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        for (int i = 0; i < 20; i++) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DirectedTransport.ConnectDirectAsync("127.0.0.1", port, cancelled.Token, CreateSocket));
        Assert.All(sockets, socket => Assert.True(socket.SafeHandle.IsClosed));
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 200; i++) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DirectedTransport.ConnectDirectAsync("127.0.0.1", port, cancelled.Token, CreateSocket));
        await Assert.ThrowsAnyAsync<SocketException>(() => DirectedTransport.ConnectDirectAsync("127.0.0.1", port, default, CreateSocket));
        Assert.Equal(221, sockets.Count);
        Assert.All(sockets, socket => Assert.True(socket.SafeHandle.IsClosed));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task GmCancellationAndRetryRetirePendingAndDoNotExposeExceptionSecrets()
    {
        var handler = new PendingHandler(); using var host = new GmRequestHost(new HttpClient(handler));
        var pending = host.ExecuteRequestAsync("owned", "{\"url\":\"https://steamcommunity.com/test\",\"timeout\":5000}");
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        host.AbortRequest("owned");
        using var abort = JsonDocument.Parse(await pending);
        Assert.Equal("abort", abort.RootElement.GetProperty("kind").GetString()); Assert.Equal(0, host.PendingRequestCount);
        handler.Fail = true;
        string failed = await host.ExecuteRequestAsync("owned", "{\"url\":\"https://steamcommunity.com/test\"}");
        Assert.DoesNotContain("private-cookie", failed);
        Assert.Contains("tls_validation_failed", failed); Assert.Equal(0, host.PendingRequestCount);
    }

    [Fact]
    public async Task ChannelRequestLifecycleUsesPairedSafeEventsForSuccessAndDenial()
    {
        long cursor = DiagnosticLog.OutputSequence;
        using var host = new GmRequestHost(new HttpClient(new SuccessHandler()));
        string success = await host.ExecuteRequestAsync("safe", "{\"url\":\"https://steamcommunity.com/private-path?token=fixture-secret\"}");
        string denied = await host.ExecuteRequestAsync("denied", "{\"url\":\"https://attacker.example/private-path?token=fixture-secret\"}");
        Assert.Contains("\"kind\":\"load\"", success);
        Assert.Contains("host_not_allowed", denied);

        var events = DiagnosticLog.ReadEvents(cursor, 1000).Where(e => e.Action == "channel.request").ToArray();
        var starts = events.Where(e => e.Phase == "request-start").ToArray();
        Assert.Equal(2, starts.Length);
        foreach (var start in starts)
        {
            var completion = Assert.Single(events, e => e.OperationId == start.OperationId && e.Phase == "request-complete");
            Assert.Equal(start.Generation, completion.Generation);
            Assert.Equal("channel-protocol", start.Source);
        }
        Assert.Contains(events, e => e.Phase == "request-complete" && e.Result == "failure" && e.ErrorCode == "host_not_allowed");
        string serialized = System.Text.Json.JsonSerializer.Serialize(events);
        Assert.DoesNotContain("fixture-secret", serialized);
        Assert.DoesNotContain("private-path", serialized);
    }

    [Fact]
    public async Task DisablingRelayRetiresPooledStreamsWithoutReplayingRequests()
    {
        var raw = new MemoryStream();
        var transport = new DirectedTransport((_, _, _) => Task.FromResult<Stream>(new MemoryStream()));
        transport.ConfigureApprovedRelay(new Relay((_, _, _) => Task.FromResult<Stream>(raw)), true);
        using var stream = await transport.OpenConnectionAsync("release-assets.githubusercontent.com", 443, DirectedTrafficPurpose.GitHubUpdate, DirectedRouteMode.PreferApprovedRelay, default);
        Assert.True(stream.CanRead);
        transport.ConfigureApprovedRelay(null, false);
        Assert.False(raw.CanRead); Assert.False(stream.CanRead);
    }

    [Fact]
    public async Task RelayIgnoringCancellationHasBoundedWaitAndLateStreamIsDisposed()
    {
        var release = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new DirectedTransport((_, _, _) => Task.FromResult<Stream>(new MemoryStream()));
        transport.ConfigureApprovedRelay(new Relay((_, _, _) => release.Task), true);
        var clock = Stopwatch.StartNew();
        using var direct = await transport.OpenConnectionAsync("release-assets.githubusercontent.com", 443, DirectedTrafficPurpose.GitHubUpdate, DirectedRouteMode.PreferApprovedRelay, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.InRange(clock.Elapsed.TotalSeconds, 2.5, 5);
        var late = new MemoryStream(); release.SetResult(late);
        for (int i = 0; i < 100 && late.CanRead; i++) await Task.Delay(10);
        Assert.False(late.CanRead);
    }

    [Fact]
    public void EvidenceDoesNotContainPathQueryHeaderValuesOrRawErrors()
    {
        LoginRecorder.TakeEvidence();
        LoginRecorder.Record("fixture-private-id", "POST", "https://user:fixture-private@steamcommunity.com/fixture-private?fixture-private=fixture-private", 0,
            ["Authorization: fixture-private", "fixture-private: value"], error: "fixture-private-error");
        string evidence = LoginRecorder.DumpEvidenceJson();
        Assert.DoesNotContain("fixture-private", evidence);
        Assert.Contains("request_failed", evidence);
        Assert.Contains("steamcommunity.com", evidence);
    }

    [Fact]
    public async Task MidStreamFailureRestartsAtOfficialUrlAndVerifiesBeforeReplacingFile()
    {
        long cursor = DiagnosticLog.OutputSequence;
        string folder = Path.Combine(Path.GetTempPath(), "jnd-channel-download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder); string target = Path.Combine(folder, "fixture.zip"); File.WriteAllText(target, "previous");
        var fallback = new DownloadHandler("good");
        var service = new GitHubUpdateService(new HttpClient(new BrokenDownloadHandler()), new HttpClient(fallback));
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("good")));
        try
        {
            const string downloadUrl = "https://github.com/owner/repo/releases/download/v1/fixture.zip";
            string file = await service.DownloadAssetAsync(downloadUrl, folder, expectedSha256: hash, expectedLength: 4);
            Assert.Equal("good", File.ReadAllText(file)); Assert.Equal(1, fallback.Calls);
            Assert.Equal(downloadUrl, fallback.Url); Assert.Empty(Directory.GetFiles(folder, "*.partial"));
            var successfulDownload = DiagnosticLog.ReadEvents(cursor, 1000).Where(e => e.Action == "github.download").ToArray();
            var successStart = Assert.Single(successfulDownload, e => e.Phase == "download-start");
            var successEnd = Assert.Single(successfulDownload, e => e.OperationId == successStart.OperationId && e.Phase == "download-complete");
            Assert.Equal("success", successEnd.Result);
            var invalid = new GitHubUpdateService(new HttpClient(new DownloadHandler("evil")));
            await Assert.ThrowsAsync<InvalidDataException>(() => invalid.DownloadAssetAsync(downloadUrl, folder, expectedSha256: hash));
            Assert.Equal("good", File.ReadAllText(target)); Assert.Empty(Directory.GetFiles(folder, "*.partial"));
            var allDownloads = DiagnosticLog.ReadEvents(cursor, 1000).Where(e => e.Action == "github.download").ToArray();
            Assert.Contains(allDownloads, e => e.Phase == "download-complete" && e.Result == "failure" && e.ErrorCode == "integrity_failed");
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task RedirectAndCancellationNeverTriggerDirectRetry()
    {
        var fallback = new DownloadHandler("fallback");
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        var service = new GitHubUpdateService(new HttpClient(new DownloadHandler("good")), new HttpClient(fallback));
        const string downloadUrl = "https://github.com/owner/repo/releases/download/v1/fixture.zip";
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DownloadAssetAsync(downloadUrl, Path.GetTempPath(), cancellationToken: cancel.Token));
        Assert.Equal(0, fallback.Calls);
        var redirect = new GitHubUpdateService(new HttpClient(new ForeignRedirectHandler()), new HttpClient(fallback));
        await Assert.ThrowsAsync<HttpRequestException>(() => redirect.DownloadAssetAsync(downloadUrl, Path.GetTempPath()));
        Assert.Equal(0, fallback.Calls);
    }

    private sealed class Relay(Func<string, int, CancellationToken, Task<Stream>> open) : IApprovedTlsRelay
    {
        public int Calls;
        public Task<Stream> OpenTunnelAsync(string host, int port, CancellationToken token) { Calls++; return open(host, port, token); }
    }
    private sealed class PendingHandler : HttpMessageHandler
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Fail;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Fail) throw new HttpRequestException("private-cookie", new AuthenticationException("private-cookie"));
            Started.TrySetResult(); await Task.Delay(Timeout.Infinite, token); return new(HttpStatusCode.OK);
        }
    }
    private sealed class SuccessHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("fixture-ok"), RequestMessage = request });
    }
    private sealed class DownloadHandler(string body) : HttpMessageHandler
    {
        public int Calls; public string? Url;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Calls++; Url = request.RequestUri!.AbsoluteUri; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body), RequestMessage = request }); }
    }
    private sealed class BrokenDownloadHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) });
    }
    private sealed class BrokenStream : MemoryStream
    {
        public override bool CanSeek => false;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => throw new IOException("fixture disconnected");
    }
    private sealed class ForeignRedirectHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://attacker.test/file") } });
    }
}
