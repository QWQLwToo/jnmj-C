using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public class UpdateDownloadRecoveryTests
{
    [Fact]
    public async Task PartialDownloadPreservesPreviousFileAndCanRetry()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "setup.exe");
        File.WriteAllText(file, "previous");
        var handler = new DownloadHandler();
        var service = new GitHubUpdateService(new HttpClient(handler));
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAssetAsync("https://github.com/test/setup.exe", dir));
            Assert.Equal("previous", File.ReadAllText(file));
            Assert.Empty(Directory.GetFiles(dir, "*.partial"));
            handler.Complete = true;
            Assert.Equal(file, await service.DownloadAssetAsync("https://github.com/test/setup.exe", dir));
            Assert.Equal("new", File.ReadAllText(file));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("http://github.com/setup.exe", "setup.exe")]
    [InlineData("https://malicious.example/setup.exe", "setup.exe")]
    [InlineData("https://github.com/setup.exe", "../setup.exe")]
    public async Task InvalidDownloadTargetsAreRejected(string url, string file)
    {
        var service = new GitHubUpdateService(new HttpClient(new DownloadHandler()));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAssetAsync(url, Path.GetTempPath(), file));
    }

    [Fact]
    public async Task DownloadRedirectCannotLeaveAllowedHosts()
    {
        var service = new GitHubUpdateService(new HttpClient(new DownloadHandler { Redirect = true }));
        await Assert.ThrowsAsync<HttpRequestException>(() => service.DownloadAssetAsync("https://github.com/setup.exe", Path.GetTempPath()));
    }

    private sealed class DownloadHandler : HttpMessageHandler
    {
        public bool Complete, Redirect;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Redirect) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://malicious.example/setup.exe") } });
            var content = new StringContent("new");
            content.Headers.ContentLength = Complete ? 3 : 100;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
