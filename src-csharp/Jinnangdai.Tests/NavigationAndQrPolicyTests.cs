using System;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Navigation;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class NavigationAndQrPolicyTests
{
    [Theory]
    [InlineData("https://game.4399iw2.com/yxxsgs/pc/index.php", true)]
    [InlineData("https://evil4399.com/yxxsgs/pc/index.php", false)]
    [InlineData("https://game.4399iw2.com/not-yxxsgs/index.php", false)]
    public void EntryMatchingUsesExact4399HostAndPath(string url, bool expected)
    {
        Assert.Equal(expected, EntriesManager.MatchesEntry("4399", new Uri(url)));
    }

    [Fact]
    public void RetiredEntriesAreNotActiveGameMatches()
    {
        Assert.False(EntriesManager.MatchesAnyEntry(new Uri("https://play.7k7k.com/index.html")));
    }

    [Fact]
    public void BootstrapUsesElectronChannelAndExactGameDocumentRules()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-injector-" + Guid.NewGuid().ToString("N"));
        string payloadDir = Path.Combine(dir, "payload");
        Directory.CreateDirectory(payloadDir);
        try
        {
            File.WriteAllText(Path.Combine(payloadDir, "jinnangdai.runtime.js"), "window.__JND_UPDATE_CORE = {};");
            var injector = new ScriptInjector(dir, null, null, true);
            string bootstrap = injector.BuildBootstrapScript(4, "4399");
            string enhancement = injector.BuildGameEnhancementsScript(4, "4399", Array.Empty<Jinnangdai.Common.Models.PluginMeta>());

            Assert.Equal("4399-new", EntriesManager.GetEntryById("4399")?.HostChannel);
            Assert.Contains("4399-new", bootstrap);
            Assert.Contains("4399-new", enhancement);
            Assert.Contains("/\\/yxxsgs(?:\\/|$)/i.test(path)", bootstrap);
            Assert.DoesNotContain("path.includes('yxxsgs')", bootstrap);
            Assert.DoesNotContain("game7k7k", bootstrap);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("app://minimize", "Minimize")]
    [InlineData("app://exitgame", "ExitGame")]
    [InlineData("app://delcache", "DeleteCache")]
    [InlineData("app://openurls|https://my.4399.com/yxsgs/", "OpenUrls")]
    [InlineData("app://loadgame:https://game.4399iw2.com/yxxsgs/pc/index.php|https://game.4399iw2.com/yxxsgs/pc/index.php", "LoadGame")]
    public void AppActionsAcceptOnlyKnownActionsAndHttpTargets(string raw, string expected)
    {
        Assert.True(NavigationPolicy.TryParseAppAction(raw, out var action));
        Assert.NotNull(action);
        Assert.Equal(expected, action!.Kind.ToString());
    }

    [Theory]
    [InlineData("app://openurls|javascript:alert(1)")]
    [InlineData("app://unknown")]
    [InlineData("app://exitgame|https://example.com")]
    public void AppActionsRejectUnsupportedTargets(string raw)
    {
        Assert.False(NavigationPolicy.TryParseAppAction(raw, out _));
    }

    [Fact]
    public void QrPayloadDecoderSupportsDataUrlsAndRejectsBadPayloads()
    {
        string dataUrl = "data:image/png;base64," + Convert.ToBase64String(new byte[] { 1, 2, 3 });
        Assert.True(QrPayloadDecoder.TryDecode(dataUrl, out var bytes, out var svg, out _));
        Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
        Assert.False(svg);

        string svgData = "data:image/svg+xml," + Uri.EscapeDataString("<svg></svg>");
        Assert.True(QrPayloadDecoder.TryDecode(svgData, out _, out var isSvg, out _));
        Assert.True(isSvg);

        Assert.False(QrPayloadDecoder.TryDecode("not-base64", out _, out _, out var error));
        Assert.Contains("解码", error);
    }

    [Fact]
    public async Task GmRequestsRejectRedirectsOutsideWhitelist()
    {
        using var client = new HttpClient(new RedirectHandler());
        var host = new GmRequestHost(client);
        string result = await host.ExecuteRequestAsync("test", "{\"url\":\"https://web.sanguosha.com/start\",\"redirect\":\"follow\"}", new System.Collections.Generic.List<string> { "sanguosha.com" });
        Assert.Contains("\"errorCode\":\"redirect_host_denied\"", result);
    }

    [Fact]
    public async Task SharedAssetCacheDoesNotFetchPlainHttp()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cache = new SharedAssetCache(dir, new HttpClient(new ThrowingHandler()));
            await using var stream = await cache.GetOrCreateStreamAsync(new Uri("http://game.4399iw2.com/yxxsgs/main.js"));
            Assert.Null(stream);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SharedAssetCacheLeavesScriptsAndWorkersOnTheirOriginalOrigin()
    {
        Assert.False(SharedAssetCache.IsSharedAsset(new Uri("https://game.4399iw2.com/yxxsgs/main.js")));
        Assert.True(SharedAssetCache.IsSharedAsset(new Uri("https://game.4399iw2.com/yxxsgs/res/ui.png")));
    }

    [Fact]
    public async Task SharedAssetCacheForwardsRefererAndPreservesMimeType()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-cache-" + Guid.NewGuid().ToString("N"));
        var handler = new AssetResponseHandler();
        try
        {
            var cache = new SharedAssetCache(dir, new HttpClient(handler));
            var result = await cache.GetOrCreateAssetAsync(
                new Uri("https://game.4399iw2.com/yxxsgs/res/icon.png"),
                "https://my.4399.com/yxsgs/");

            Assert.NotNull(result);
            Assert.Equal("https://my.4399.com/yxsgs/", handler.Referrer?.AbsoluteUri);
            Assert.Equal("image/png", result!.ContentType);
            await using var stream = result.Content;
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            Assert.Equal(new byte[] { 1, 2, 3 }, memory.ToArray());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task CacheDiskFailureStillReturnsDownloadedAsset()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-cache-blocked-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "directory blocked by file");
        try
        {
            var cache = new SharedAssetCache(path, new HttpClient(new AssetResponseHandler()));
            var asset = await cache.GetOrCreateAssetAsync(new Uri("https://game.4399iw2.com/yxxsgs/icon.png"));
            Assert.NotNull(asset);
            using var stream = asset!.Content;
            Assert.Equal(3, stream.Length);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void GmStorageDiskFailureRejectsUncommittedValueAndCanRetryPersistence()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-store-blocked-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "blocked");
        try
        {
            var store = new GmStorageHost(path);
            Assert.Throws<IOException>(() => store.SetValue(1, "login", "key", "value"));
            Assert.Null(store.GetValue(1, "login", "key", null));
            Assert.NotNull(store.LastPersistenceError);
            File.Delete(path);
            store.SetValue(1, "login", "key", "value");
            Assert.Null(store.LastPersistenceError);
            Assert.Equal("value", new GmStorageHost(path).GetValue(1, "login", "key", null)?.ToString());
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path); }
    }

    [Fact]
    public async Task TlsFailureProducesRecoverableRequestError()
    {
        using var client = new HttpClient(new TlsFailureHandler());
        var host = new GmRequestHost(client);
        using var result = System.Text.Json.JsonDocument.Parse(await host.ExecuteRequestAsync("tls", "{\"url\":\"https://sh-sgs.net/test\"}"));
        Assert.Equal("error", result.RootElement.GetProperty("kind").GetString());
        Assert.Equal("tls_validation_failed", result.RootElement.GetProperty("errorCode").GetString());
    }

    [Theory]
    [InlineData("https://malicious.example/icon.png")]
    [InlineData("http://game.4399iw2.com/yxxsgs/icon.png")]
    public async Task AssetRedirectCannotLeaveAllowedHttpsHosts(string target)
    {
        var cache = new SharedAssetCache(Path.GetTempPath(), new HttpClient(new AssetRedirectHandler(target)));
        Assert.Null(await cache.GetOrCreateAssetAsync(new Uri("https://game.4399iw2.com/yxxsgs/icon-redirect-test.png")));
    }

    [Fact]
    public async Task ManualRedirectPreservesEscapedUrlAndFormContentType()
    {
        string url = "https://account.xiaomi.com/oauth2/authorize?redirect_uri=https%3A%2F%2Fweb.sanguosha.com%2Fcallback&scope=openid%20profile";
        var handler = new ManualResponseHandler();
        var host = new GmRequestHost(new HttpClient(handler));
        string request = System.Text.Json.JsonSerializer.Serialize(new { url, method = "POST", redirect = "manual", data = "key=value", headers = new System.Collections.Generic.Dictionary<string, string> { ["Content-Type"] = "application/x-www-form-urlencoded" } });
        using var result = System.Text.Json.JsonDocument.Parse(await host.ExecuteRequestAsync("manual", request));
        Assert.Equal(url, result.RootElement.GetProperty("finalUrl").GetString());
        Assert.Equal("application/x-www-form-urlencoded", handler.ContentType);
        Assert.Equal(302, result.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task DefaultTransportRejectsUntrustedTlsCertificate()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var certificateRequest = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=localhost", key, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var certificate = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = Task.Run(async () =>
        {
            try
            {
                using var socket = await listener.AcceptTcpClientAsync(deadline.Token);
                using var ssl = new System.Net.Security.SslStream(socket.GetStream());
                await ssl.AuthenticateAsServerAsync(new System.Net.Security.SslServerAuthenticationOptions { ServerCertificate = certificate }, deadline.Token);
            }
            catch (Exception ex) when (ex is System.Security.Authentication.AuthenticationException or IOException or OperationCanceledException) { }
        });
        var host = new GmRequestHost();
        using var result = System.Text.Json.JsonDocument.Parse(await host.ExecuteRequestAsync("untrusted-tls", System.Text.Json.JsonSerializer.Serialize(new { url = $"https://localhost:{port}/", timeout = 5000 }), new() { "localhost" }));
        Assert.Equal("error", result.RootElement.GetProperty("kind").GetString());
        await server;
    }

    private sealed class ManualResponseHandler : HttpMessageHandler
    {
        public string? ContentType;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ContentType = request.Content?.Headers.ContentType?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found) { RequestMessage = request, Content = new StringContent(""), Headers = { Location = new Uri("https://account.xiaomi.com/next") } });
        }
    }

    private sealed class AssetRedirectHandler(string target) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(target) } });
    }

    private sealed class TlsFailureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("TLS certificate validation failed", new System.Security.Authentication.AuthenticationException());
    }

    private sealed class RedirectHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
            {
                Headers = { Location = new Uri("https://malicious.example/redirect") }
            });
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("network should not be reached");
    }

    private sealed class AssetResponseHandler : HttpMessageHandler
    {
        public Uri? Referrer { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Referrer = request.Headers.Referrer;
            var content = new ByteArrayContent(new byte[] { 1, 2, 3 });
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            response.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromMinutes(5) };
            return Task.FromResult(response);
        }
    }
}
