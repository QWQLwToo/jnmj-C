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

    [Fact]
    public async Task UnknownLengthReportsActualBytesWithoutPercentUntilComplete()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-unknown-" + Guid.NewGuid().ToString("N"));
        var observations = new TransferProgress();
        using var client = new HttpClient(new ContentHandler(new UnknownContent()));
        try
        {
            string file = await new GitHubUpdateService(client).DownloadAssetAsync("https://github.com/fixture.zip",dir,transferProgress:observations);
            Assert.Equal(3,new FileInfo(file).Length);
            Assert.Equal(-1,observations.Items[0].Percent); Assert.Null(observations.Items[0].TotalBytes);
            Assert.Equal(3,observations.Items[^1].Bytes); Assert.Equal(100,observations.Items[^1].Percent);
            Assert.Null(observations.Items[^1].TotalBytes);
        }
        finally { if(Directory.Exists(dir))Directory.Delete(dir,true); }
    }
    [Fact]
    public async Task CancellationCleansPartialAndPreservesPreviousFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir); string file = Path.Combine(dir,"fixture.zip"); File.WriteAllText(file,"previous");
        var stream = new BlockingStream(); var content = new StreamContent(stream); content.Headers.ContentLength = 100;
        using var client = new HttpClient(new ContentHandler(content)); using var cancel = new CancellationTokenSource();
        try
        {
            var task = new GitHubUpdateService(client).DownloadAssetAsync("https://github.com/fixture.zip",dir,cancellationToken:cancel.Token);
            await stream.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5)); cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>task);
            Assert.Equal("previous",File.ReadAllText(file)); Assert.Empty(Directory.GetFiles(dir,"*.partial"));
        }
        finally { Directory.Delete(dir,true); }
    }
    private sealed class TransferProgress : IProgress<UpdateDownloadProgress>
    {
        public List<UpdateDownloadProgress> Items = new();
        public void Report(UpdateDownloadProgress value) => Items.Add(value);
    }
    private sealed class ContentHandler(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=content });
    }
    private sealed class UnknownContent : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length=0;return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(new byte[]{1,2,3}).AsTask();
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new MemoryStream(new byte[]{1,2,3}));
    }
    private sealed class BlockingStream : MemoryStream
    {
        public TaskCompletionSource ReadStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token=default)
        { ReadStarted.TrySetResult(); await Task.Delay(Timeout.Infinite,token);return 0; }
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
