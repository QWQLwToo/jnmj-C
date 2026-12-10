using System.Net;
using System.Security.Cryptography;
using System.Text;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

[Collection("Channel transport resources")]
public sealed class PublicGithubReleaseMirrorTests
{
    private const string DownloadUrl = "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/fixture.zip";

    [Theory]
    [InlineData(DownloadUrl, true)]
    [InlineData("https://github.com/other/project/releases/download/v1/fixture.zip", false)]
    [InlineData("https://github.com/Clarrycy/jinnangmiaoji/issues/1", false)]
    [InlineData("https://api.github.com/repos/Clarrycy/jinnangmiaoji/releases", false)]
    [InlineData("https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/fixture.zip?token=secret", false)]
    [InlineData("https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/fixture.zip/extra", false)]
    public void MirrorIsLimitedToThisPublicClientReleaseAsset(string value, bool expected)
    {
        bool result = PublicGithubReleaseMirror.TryCreate(new Uri(value), out var mirror);
        Assert.Equal(expected, result);
        if (expected)
        {
            Assert.Equal(PublicGithubReleaseMirror.Host, mirror.Host);
            Assert.True(PublicGithubReleaseMirror.IsGatewayUri(mirror));
        }
    }

    [Theory]
    [InlineData("http://gh-proxy.org/https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/a.zip")]
    [InlineData("https://other-proxy.org/https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/a.zip")]
    [InlineData("https://gh-proxy.org/https://github.com/other/repo/releases/download/v1/a.zip")]
    [InlineData("https://gh-proxy.org/https://github.com/Clarrycy/jinnangmiaoji/issues/1")]
    [InlineData("https://gh-proxy.org/https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/a.zip?token=secret")]
    public void GatewayUrlMustRetainTheExactHttpsReleaseScope(string value) =>
        Assert.False(PublicGithubReleaseMirror.IsGatewayUri(new Uri(value)));

    [Fact]
    public async Task OptedInMirrorIsUsedOnlyAfterOfficialNetworkFailureAndMustMatchOfficialDigest()
    {
        string folder = CreateTempDirectory();
        byte[] officialBytes = Encoding.UTF8.GetBytes("official-package");
        string digest = Convert.ToHexString(SHA256.HashData(officialBytes));
        var official = new FailingHandler();
        var mirror = new RecordingHandler(officialBytes);
        var directRetry = new RecordingHandler(Encoding.UTF8.GetBytes("wrong-retry"));
        try
        {
            var service = new GitHubUpdateService(new HttpClient(official), new HttpClient(directRetry),
                new HttpClient(mirror), enablePublicMirror: true);
            string path = await service.DownloadAssetAsync(DownloadUrl, folder, expectedSha256: digest,
                expectedLength: officialBytes.Length);

            Assert.Equal(officialBytes, await File.ReadAllBytesAsync(path));
            Assert.Equal(1, mirror.Calls);
            Assert.Equal(PublicGithubReleaseMirror.Host, mirror.LastUri!.Host);
            Assert.Contains("https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/fixture.zip", mirror.LastUri.AbsoluteUri);
            Assert.Equal(0, directRetry.Calls);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task MirrorIntegrityFailureLeavesNoPackageAndDoesNotInstallUnverifiedBytes()
    {
        string folder = CreateTempDirectory();
        var mirror = new RecordingHandler(Encoding.UTF8.GetBytes("tampered"));
        var direct = new RecordingHandler("direct");
        try
        {
            var service = new GitHubUpdateService(new HttpClient(new FailingHandler()), new HttpClient(direct),
                new HttpClient(mirror), enablePublicMirror: true);
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("official")));
            await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAssetAsync(DownloadUrl, folder,
                expectedSha256: digest));
            Assert.Empty(Directory.GetFiles(folder));
            Assert.Equal(1, mirror.Calls);
            Assert.Equal(0, direct.Calls);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Theory]
    [InlineData(false, true, DownloadUrl)]
    [InlineData(true, false, DownloadUrl)]
    [InlineData(true, true, "https://github.com/other/repo/releases/download/v1/fixture.zip")]
    public async Task OptOutMissingDigestAndOtherRepositoriesNeverContactPublicMirror(bool enabled, bool hasDigest, string url)
    {
        string folder = CreateTempDirectory();
        var mirror = new RecordingHandler("official");
        var direct = new RecordingHandler("official");
        try
        {
            string? digest = hasDigest ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("official"))) : null;
            var service = new GitHubUpdateService(new HttpClient(new FailingHandler()), new HttpClient(direct),
                new HttpClient(mirror), enabled);
            await service.DownloadAssetAsync(url, folder, expectedSha256: digest);
            Assert.Equal(0, mirror.Calls);
            Assert.Equal(1, direct.Calls);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task CancellationNeverStartsMirrorOrDirectRetry()
    {
        string folder = CreateTempDirectory();
        var mirror = new RecordingHandler("official");
        var direct = new RecordingHandler("official");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            var service = new GitHubUpdateService(new HttpClient(new FailingHandler()), new HttpClient(direct),
                new HttpClient(mirror), true);
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("official")));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DownloadAssetAsync(DownloadUrl, folder,
                expectedSha256: digest, cancellationToken: cancellation.Token));
            Assert.Equal(0, mirror.Calls);
            Assert.Equal(0, direct.Calls);
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task CancellationDuringMirrorClosesItsEventPairWithoutRetryOrPartialFile()
    {
        string folder = CreateTempDirectory();
        using var cancellation = new CancellationTokenSource();
        var mirror = new RecordingHandler("official") { OnResponse = cancellation.Cancel };
        var direct = new RecordingHandler("official");
        long cursor = DiagnosticLog.OutputSequence;
        try
        {
            var service = new GitHubUpdateService(new HttpClient(new FailingHandler()), new HttpClient(direct),
                new HttpClient(mirror), true);
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("official")));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DownloadAssetAsync(DownloadUrl, folder,
                expectedSha256: digest, cancellationToken: cancellation.Token));
            Assert.Equal(1, mirror.Calls);
            Assert.Equal(0, direct.Calls);
            Assert.Empty(Directory.GetFiles(folder));
            var events = DiagnosticLog.ReadEvents(cursor, 1000).Where(e => e.Action == "github.download").ToArray();
            var start = Assert.Single(events, e => e.Phase == "public-mirror" && e.Result == "accepted");
            var end = Assert.Single(events, e => e.OperationId == start.OperationId && e.Phase == "public-mirror" && e.Result != "accepted");
            Assert.Equal("request_cancelled", end.ErrorCode);
            Assert.Contains(events, e => e.OperationId == start.OperationId && e.Phase == "download-complete" && e.Result == "cancelled");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task DisablingDuringMirrorResponsePreventsLateCommitAndFallback()
    {
        string folder = CreateTempDirectory();
        bool enabled = true;
        var direct = new RecordingHandler("official");
        var mirror = new RecordingHandler("official") { OnResponse = () => enabled = false };
        try
        {
            var service = new GitHubUpdateService(new HttpClient(new FailingHandler()), new HttpClient(direct),
                new HttpClient(mirror), true, () => enabled);
            string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("official")));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DownloadAssetAsync(DownloadUrl, folder,
                expectedSha256: digest));
            Assert.Equal(0, direct.Calls);
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task FailedMirrorFallsBackToOriginalOfficialUrl()
    {
        string folder = CreateTempDirectory();
        byte[] officialBytes = Encoding.UTF8.GetBytes("official");
        string digest = Convert.ToHexString(SHA256.HashData(officialBytes));
        var fallback = new RecordingHandler(officialBytes);
        var mirror = new FailingHandler();
        try
        {
            var service = new GitHubUpdateService(new HttpClient(new FailingHandler()), new HttpClient(fallback),
                new HttpClient(mirror), enablePublicMirror: true);
            string path = await service.DownloadAssetAsync(DownloadUrl, folder, expectedSha256: digest,
                expectedLength: officialBytes.Length);
            Assert.Equal(officialBytes, await File.ReadAllBytesAsync(path));
            Assert.Equal(new Uri(DownloadUrl), fallback.LastUri);
            Assert.Equal(1, mirror.Calls);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static string CreateTempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-public-github-mirror-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("fixture network failure"));
        }
    }

    private sealed class RecordingHandler(byte[] bytes) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri? LastUri { get; private set; }
        public Action? OnResponse { get; init; }

        public RecordingHandler(string text) : this(Encoding.UTF8.GetBytes(text)) { }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            LastUri = request.RequestUri;
            OnResponse?.Invoke();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes),
                RequestMessage = request
            });
        }
    }
}
