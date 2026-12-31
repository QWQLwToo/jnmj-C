using Jinnangdai.Core.Caching;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class BackgroundMediaPublisherTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PublishesOnlyValidatedFilesAndRevokesTheLastDocumentLease(bool hardLinks)
    {
        using var fixture = new Fixture();
        using var imported = await fixture.Import();
        await using var publisher = new BackgroundMediaPublisher(fixture.Store, hardLinks);
        string document = new('a', 32);
        using var first = await publisher.PublishAsync(document, imported.Asset.Id);
        using var duplicate = await publisher.PublishAsync(document, imported.Asset.Id);
        string folder = Path.Combine(publisher.Folder, document, imported.Asset.Id);
        Assert.Equal(first.MediaUrl, duplicate.MediaUrl);
        Assert.Equal(publisher.Host, new Uri(first.MediaUrl).Host);
        Assert.Equal(new[] { "display.png", "poster.png" }, Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToArray());
        Assert.Equal(File.ReadAllBytes(fixture.Source), await File.ReadAllBytesAsync(Path.Combine(folder, "display.png")));
        first.Dispose();
        Assert.True(Directory.Exists(folder));
        duplicate.Dispose();
        Assert.False(Directory.Exists(folder));
        duplicate.Dispose();
        using var replacement = await publisher.PublishAsync(document, imported.Asset.Id);
        Assert.True(Directory.Exists(folder));
        await publisher.DisposeAsync();
        Assert.False(Directory.Exists(publisher.Folder));
        Assert.True(File.Exists(fixture.Store.PosterPath(imported.Asset.Id)));
    }

    [Fact]
    public async Task ControllersAndDocumentsHaveIndependentMediaCapabilities()
    {
        using var fixture = new Fixture();
        using var imported = await fixture.Import();
        await using var first = new BackgroundMediaPublisher(fixture.Store);
        await using var second = new BackgroundMediaPublisher(fixture.Store);
        using var a = await first.PublishAsync(new string('a', 32), imported.Asset.Id);
        using var b = await first.PublishAsync(new string('b', 32), imported.Asset.Id);
        using var other = await second.PublishAsync(new string('a', 32), imported.Asset.Id);
        Assert.NotEqual(a.MediaUrl, b.MediaUrl);
        Assert.NotEqual(a.MediaUrl, other.MediaUrl);
        Assert.NotEqual(first.Folder, second.Folder);
        a.Dispose();
        Assert.True(Directory.Exists(Path.Combine(first.Folder, new string('b', 32), imported.Asset.Id)));
        await first.DisposeAsync();
        Assert.True(Directory.Exists(second.Folder));
    }

    [Fact]
    public async Task RejectsEscapingPathsCancelledRequestsAndClosedPublishers()
    {
        using var fixture = new Fixture();
        using var imported = await fixture.Import();
        await using var publisher = new BackgroundMediaPublisher(fixture.Store);
        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublishAsync("../outside", imported.Asset.Id));
        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublishAsync(new string('a', 32), "../outside"));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => publisher.PublishAsync(new string('a', 32), imported.Asset.Id, cancelled.Token));
        Assert.Single(Directory.GetFiles(publisher.Folder));
        await publisher.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => publisher.PublishAsync(new string('a', 32), imported.Asset.Id));
    }

    [Fact]
    public async Task RetainsSourceUntilTheBrowserPublicationCloses()
    {
        using var fixture = new Fixture();
        var imported = await fixture.Import();
        await using var publisher = new BackgroundMediaPublisher(fixture.Store);
        using var lease = await publisher.PublishAsync(new string('a', 32), imported.Asset.Id);
        imported.Dispose();
        fixture.Store.Cleanup();
        Assert.NotNull(fixture.Store.Read(imported.Asset.Id));
        lease.Dispose();
        await publisher.DisposeAsync();
        fixture.Store.Cleanup();
        Assert.Null(fixture.Store.Read(imported.Asset.Id));
    }

    [Fact]
    public async Task ClosingDuringQueuedPublicationDoesNotLeaveOwnedFilesOrPins()
    {
        using var fixture = new Fixture();
        using var imported = await fixture.Import();
        await using var publisher = new BackgroundMediaPublisher(fixture.Store, false);
        var requests = Enumerable.Range(1, 12).Select(i => publisher.PublishAsync(i.ToString("x32"), imported.Asset.Id)).ToArray();
        var closing = publisher.DisposeAsync().AsTask();
        foreach (var request in requests)
        {
            try { (await request).Dispose(); }
            catch (ObjectDisposedException) { }
        }
        await closing;
        Assert.False(Directory.Exists(publisher.Folder));
    }

    [Fact]
    public async Task RejectsCorruptedAssetsWithoutExposingTheirManifest()
    {
        using var fixture = new Fixture();
        using var imported = await fixture.Import();
        await using var publisher = new BackgroundMediaPublisher(fixture.Store);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(fixture.Store.PosterPath(imported.Asset.Id))!, "asset.json"), "{}");
        await Assert.ThrowsAsync<InvalidDataException>(() => publisher.PublishAsync(new string('a', 32), imported.Asset.Id));
        Assert.Empty(Directory.GetDirectories(publisher.Folder));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-publisher-test-" + Guid.NewGuid().ToString("N"));
        internal BackgroundMediaStore Store { get; }
        internal string Source { get; }
        internal Fixture()
        {
            Directory.CreateDirectory(_root);
            Store = new(Path.Combine(_root, "media"));
            Source = Path.Combine(_root, "source.png");
            File.WriteAllBytes(Source, [137, 80, 78, 71, 13, 10, 26, 10, 0, 1, 2, 3]);
        }
        internal Task<BackgroundMediaImport> Import() => Store.ImportAsync(Source, (input, staging, _) =>
        {
            File.Copy(input, Path.Combine(staging, "display.png"));
            File.Copy(input, Path.Combine(staging, "poster.png"));
            return Task.FromResult(new BackgroundMediaInfo("image", "image/png", 64, 36));
        });
        public void Dispose() => Directory.Delete(_root, true);
    }
}
