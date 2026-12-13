using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Caching;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class TemporaryAssetStreamTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "jnd-temporary-tests-" + Guid.NewGuid().ToString("N"));

    private SharedAssetCache CreateBlockedCache(HttpClient client)
    {
        Directory.CreateDirectory(_directory);
        string blocked = Path.Combine(_directory, "blocked-cache");
        File.WriteAllText(blocked, "A file prevents creation of the cache directory.");
        return new SharedAssetCache(blocked, client);
    }

    [Theory]
    [InlineData("sync", false)]
    [InlineData("async", false)]
    [InlineData("sync-async", false)]
    [InlineData("async-sync", false)]
    [InlineData("sync", true)]
    [InlineData("async", true)]
    [InlineData("sync-async", true)]
    [InlineData("async-sync", true)]
    public async Task DisposingTemporaryAssetRemovesOnlyItsOwnedFiles(string disposal, bool preserveOtherFile)
    {
        using var client = new HttpClient(new AssetHandler());
        var cache = CreateBlockedCache(client);
        await AssertTemporaryAssetDisposalAsync(cache, disposal, preserveOtherFile);
    }

    [Fact]
    public async Task ConcurrentTemporaryDownloadsCleanUpOnDisposal()
    {
        using var client = new HttpClient(new AssetHandler());
        var cache = CreateBlockedCache(client);
        string[] disposals = ["sync", "async", "sync-async", "async-sync"];
        var workers = new Task[8];
        for (int worker = 0; worker < workers.Length; worker++)
        {
            string disposal = disposals[worker % disposals.Length];
            workers[worker] = Task.Run(async () =>
            {
                for (int transfer = 0; transfer < 32; transfer++)
                    await AssertTemporaryAssetDisposalAsync(cache, disposal, preserveOtherFile: false);
            });
        }
        await Task.WhenAll(workers);
    }

    private async Task AssertTemporaryAssetDisposalAsync(SharedAssetCache cache, string disposal, bool preserveOtherFile)
    {
        var result = await cache.GetOrCreateAssetAsync(new Uri("https://web.sanguosha.com/res/" + Guid.NewGuid().ToString("N") + ".png"));
        Assert.NotNull(result);
        var stream = Assert.IsAssignableFrom<FileStream>(result.Content);
        string path = stream.Name;
        string folder = Path.GetDirectoryName(path)!;
        string otherPath = Path.Combine(folder, "unrelated.txt");
        try
        {
            if (preserveOtherFile) File.WriteAllText(otherPath, "Keep this file.");
            using var content = new MemoryStream();
            await stream.CopyToAsync(content);
            Assert.Equal(new byte[] { 1, 2, 3 }, content.ToArray());
            Assert.True(File.Exists(path + ".meta"));

            if (disposal.StartsWith("async", StringComparison.Ordinal)) await stream.DisposeAsync();
            else stream.Dispose();
            if (disposal == "sync-async") await stream.DisposeAsync();
            if (disposal == "async-sync") stream.Dispose();

            Assert.False(File.Exists(path));
            Assert.False(File.Exists(path + ".meta"));
            if (preserveOtherFile)
            {
                Assert.Equal("Keep this file.", File.ReadAllText(otherPath));
                Assert.True(Directory.Exists(folder));
            }
            else Assert.False(Directory.Exists(folder));
            Assert.True(File.Exists(Path.Combine(_directory, "blocked-cache")));
        }
        finally
        {
            await stream.DisposeAsync();
            if (preserveOtherFile)
            {
                File.Delete(otherPath);
                Directory.Delete(folder);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InterruptedTemporaryDownloadClosesStreamBeforeRemovingPartialFiles(bool cancel)
    {
        using var source = new InterruptedStream();
        using var client = new HttpClient(new AssetHandler(source));
        var cache = CreateBlockedCache(client);
        var uri = new Uri("https://web.sanguosha.com/res/" + Guid.NewGuid().ToString("N") + ".png");
        using var cancellation = new CancellationTokenSource();
        var pending = cache.GetOrCreateAssetAsync(uri, cancellationToken: cancellation.Token);
        try
        {
            await source.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
            string[] partials = Directory.GetFiles(Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, ".tmp", "asset-fallback"),
                Path.GetFileName(cache.GetCachePath(uri)) + ".*.tmp", SearchOption.AllDirectories);
            string folder = Path.GetDirectoryName(Assert.Single(partials))!;
            if (cancel) cancellation.Cancel();
            else source.Release.TrySetResult(true);

            Assert.Null(await pending.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(source.Closed);
            Assert.Equal(cancel, source.CancellationObserved);
            Assert.False(Directory.Exists(folder));
            Assert.True(File.Exists(Path.Combine(_directory, "blocked-cache")));
        }
        finally
        {
            cancellation.Cancel();
            source.Release.TrySetResult(true);
            await pending.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    private sealed class AssetHandler(Stream? source = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = source == null ? new ByteArrayContent(new byte[] { 1, 2, 3 }) : new StreamContent(source)
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            response.Headers.CacheControl = new CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromMinutes(5) };
            return Task.FromResult(response);
        }
    }

    private sealed class InterruptedStream : MemoryStream
    {
        public TaskCompletionSource<bool> Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Closed { get; private set; }
        public bool CancellationObserved { get; private set; }
        private bool _started;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_started)
            {
                _started = true;
                buffer.Span[0] = 1;
                return 1;
            }
            Waiting.TrySetResult(true);
            try { await Release.Task.WaitAsync(cancellationToken); }
            catch (OperationCanceledException) { CancellationObserved = true; throw; }
            throw new IOException("Simulated connection failure after a partial response.");
        }

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
