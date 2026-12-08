using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class BattleBackgroundTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "jnd-background-test-" + Guid.NewGuid().ToString("N"));
    private readonly BackgroundMediaStore _store;
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/c9sAAAAASUVORK5CYII=");
    public BattleBackgroundTests() { Directory.CreateDirectory(_directory); _store = new(Path.Combine(_directory, "media")); }
    private Task<BackgroundMediaImport> Import(string extension = ".png")
    {
        string source = Path.Combine(_directory, Guid.NewGuid().ToString("N") + extension);
        File.WriteAllBytes(source, extension == ".mp4" ? new byte[] { 0,0,0,16,102,116,121,112,105,115,111,109,0,0,0,0 } : Png);
        return _store.ImportAsync(source, Probe);
    }
    private static async Task<BackgroundMediaInfo> Probe(string input, string directory, CancellationToken token)
    {
        await File.WriteAllBytesAsync(Path.Combine(directory, "poster.png"), Png, token);
        if (input.EndsWith(".mp4", StringComparison.Ordinal)) return new("video", "video/mp4", 1920, 1080, 5);
        await File.WriteAllBytesAsync(Path.Combine(directory, "display.png"), Png, token);
        return new("image", "image/png", 1, 1);
    }

    [Theory]
    [InlineData(".png")]
    [InlineData(".mp4")]
    public async Task ImportsOwnCopiesAndKeepsSourceUnchanged(string extension)
    {
        using var imported = await Import(extension);
        var asset = imported.Asset;
        Assert.Equal(asset, _store.Read(asset.Id));
        Assert.Single(Directory.GetFiles(_directory, "*" + extension));
        Assert.True(File.Exists(_store.PosterPath(asset.Id)));
        _store.Cleanup();
        Assert.NotNull(_store.Read(asset.Id));
        imported.Dispose(); imported.Dispose();
        _store.Cleanup();
        Assert.Null(_store.Read(asset.Id));
    }

    [Fact]
    public async Task CleanupRetainsCommittedHistoryDraftAndLiveResponse()
    {
        using var first = await Import(); _store.Retain(first.Asset.Id); first.Dispose();
        using var second = await Import(); _store.Retain(second.Asset.Id); second.Dispose();
        using var third = await Import();
        _store.Cleanup();
        Assert.NotNull(_store.Read(first.Asset.Id)); Assert.NotNull(_store.Read(second.Asset.Id)); Assert.NotNull(_store.Read(third.Asset.Id));
        using var response = Open(first.Asset.Id, null);
        _store.Retain(third.Asset.Id); _store.Retain(third.Asset.Id); third.Dispose();
        _store.Cleanup();
        Assert.NotNull(_store.Read(first.Asset.Id));
        response.Dispose();
        _store.Cleanup();
        Assert.Null(_store.Read(first.Asset.Id));
        Assert.NotNull(_store.Read(second.Asset.Id)); Assert.NotNull(_store.Read(third.Asset.Id));
    }

    [Theory]
    [InlineData(".mp4", BackgroundMediaStore.VideoLimit + 1)]
    [InlineData(".png", BackgroundMediaStore.ImageLimit + 1)]
    public async Task OversizedMediaFailsBeforeProbeAndCleansStaging(string extension, long length)
    {
        string source = Path.Combine(_directory, "oversize" + extension);
        using (var sparse = new FileStream(source, FileMode.CreateNew)) sparse.SetLength(length);
        bool called = false;
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.ImportAsync(source, (_, _, _) => { called = true; throw new Exception(); }));
        Assert.False(called);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory, "media")));
    }

    [Fact]
    public async Task LobbyAndBattleRetainTheirOwnSelectedAndPreviousAssets()
    {
        using var battle = await Import(); using var lobby = await Import(); using var replacement = await Import();
        _store.Retain(battle.Asset.Id); _store.RetainFor("lobby", lobby.Asset.Id);
        battle.Dispose(); lobby.Dispose(); replacement.Dispose();
        _store.Cleanup(new[] { replacement.Asset.Id }); Assert.NotNull(_store.Read(replacement.Asset.Id));
        _store.Cleanup(); Assert.Null(_store.Read(replacement.Asset.Id)); Assert.NotNull(_store.Read(battle.Asset.Id)); Assert.NotNull(_store.Read(lobby.Asset.Id));
        _store.Retain(null); _store.RetainFor("battle", null, null); _store.Cleanup();
        Assert.NotNull(_store.Read(lobby.Asset.Id));
    }

    [Fact]
    public async Task CancelledOrInvalidProbeNeverCommitsAnAsset()
    {
        string source = Path.Combine(_directory, "test.png"); File.WriteAllBytes(source, Png);
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.ImportAsync(source, async (input, dir, token) =>
        {
            var media = await Probe(input, dir, token); cancellation.Cancel(); return media;
        }, cancellation.Token));
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.ImportAsync(source, async (input, dir, token) =>
        {
            await Probe(input, dir, token); return new("video", "video/mp4", 1, 1, 1);
        }));
        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory, "media")));
    }

    [Theory]
    [InlineData(".png", "not a png")]
    [InlineData(".exe", "not allowed")]
    public async Task InvalidFormatFailsWithoutProbe(string extension, string contents)
    {
        string source = Path.Combine(_directory, "invalid" + extension); File.WriteAllText(source, contents);
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.ImportAsync(source, (_, _, _) => throw new Exception("probe must not run")));
    }

    private BackgroundMediaResponse Open(string asset, string? range, string method = "GET", bool authorized = true, string suffix = "media") =>
        BackgroundMediaResponse.Open(_store, $"https://{BackgroundMediaStore.Host}/{new string('a',32)}/{asset}/{suffix}", method, range, _ => authorized, "https://game.example");

    [Theory]
    [InlineData(null, 200, 0, 15)]
    [InlineData("bytes=2-5", 206, 2, 5)]
    [InlineData("bytes=12-", 206, 12, 15)]
    [InlineData("bytes=-4", 206, 12, 15)]
    [InlineData("bytes=0-999", 206, 0, 15)]
    public async Task RangeResponseHasCorrectBytesAndCanSeek(string? range, int status, int start, int end)
    {
        using var imported = await Import(".mp4");
        using var response = Open(imported.Asset.Id, range);
        Assert.Equal(status, response.Status);
        Assert.Contains("Access-Control-Allow-Origin: https://game.example", response.Headers);
        Assert.Contains("Content-Length: " + (end-start+1), response.Headers);
        using var copy = new MemoryStream(); await response.Content!.CopyToAsync(copy);
        string path = Path.Combine(_directory, imported.Asset.Name);
        Assert.Equal(File.ReadAllBytes(path)[start..(end+1)], copy.ToArray());
        response.Content.Seek(0, SeekOrigin.Begin);
        Assert.Equal(File.ReadAllBytes(path)[start], response.Content.ReadByte());
        Assert.Throws<IOException>(() => response.Content.Seek(-1, SeekOrigin.Begin));
    }

    [Theory]
    [InlineData("bytes=16-17")]
    [InlineData("bytes=5-2")]
    [InlineData("bytes=0-1,4-5")]
    [InlineData("bytes=-0")]
    [InlineData("bytes=92233720368547758070-")]
    public async Task InvalidRangeReturns416AndHeadDoesNotLeakPins(string range)
    {
        using var imported = await Import(".mp4");
        using var response = Open(imported.Asset.Id, range);
        Assert.Equal(416, response.Status); Assert.Null(response.Content);
        using var head = Open(imported.Asset.Id, null, "HEAD");
        Assert.Equal(200, head.Status); Assert.Null(head.Content);
        imported.Dispose(); _store.Cleanup(); Assert.Null(_store.Read(imported.Asset.Id));
    }

    [Fact]
    public async Task ResourcesRequireLiveDocumentAndRejectCorruptedManifest()
    {
        using var imported = await Import();
        using var denied = Open(imported.Asset.Id, null, authorized:false);
        Assert.Equal(403, denied.Status);
        using var method = Open(imported.Asset.Id, null, "POST"); Assert.Equal(405, method.Status);
        string folder = Path.GetDirectoryName(_store.PosterPath(imported.Asset.Id))!;
        File.WriteAllText(Path.Combine(folder, "asset.json"), JsonSerializer.Serialize(imported.Asset with { FileName = "../../settings.json" }));
        using var corrupt = Open(imported.Asset.Id, null);
        Assert.Equal(404, corrupt.Status); Assert.Null(corrupt.Content);
    }

    [Theory]
    [InlineData("https://game.example/play", null, true)]
    [InlineData("https://game.example/play", "https://game.example", true)]
    [InlineData("https://game.example/play", "https://game.example:444", false)]
    [InlineData("https://game.example/play", "https://other.example", false)]
    [InlineData("https://game.example/play", "null", false)]
    [InlineData("https://game.example/play", "https://game.example/forged", false)]
    [InlineData("file:///test", null, false)]
    [InlineData("https://web.sanguosha.com/10/pc/index.php", "https://web.sanguosha.com", true)]
    [InlineData("https://game.4399iw2.com/yxxsgs/pc/index.php", "https://game.4399iw2.com", true)]
    [InlineData("https://app1107877410.qqopenapp.com/pc/qqLobby_index.php", "https://app1107877410.qqopenapp.com", true)]
    [InlineData("https://wan.baidu.com/game?gameId=19793616", "https://wan.baidu.com", true)]
    [InlineData("https://sgsszn.wan.360.cn/game_login.php", "https://sgsszn.wan.360.cn", true)]
    [InlineData("https://game.4399iw2.com/yxxsgs/pc/index.php", "https://my.4399.com", false)]
    [InlineData("https://app1107877410.qqopenapp.com/pc/qqLobby_index.php", "https://qqgame.qq.com", false)]
    public void CorsOnlyAuthorizesTheOwningGameOrigin(string page, string? origin, bool expected) => Assert.Equal(expected, BackgroundMediaAccess.AllowsOrigin(page, origin));

    [Fact]
    public void SettingsPersistOnceAndRollBackWhenSaveIsBlocked()
    {
        string path = Path.Combine(_directory, "settings.json"); var settings = new SettingsService(path);
        int changes = 0; settings.BattleBackgroundChanged += _ => changes++;
        string id = new('a',32);
        Assert.True(settings.SetBattleBackground(true, id));
        Assert.True(settings.SetBattleBackground(true, id));
        Assert.Equal(1, changes); Assert.Equal(1, settings.Current.BattleBackground.Revision);
        Assert.Equal(settings.Current.BattleBackground, new SettingsService(path).Current.BattleBackground);
        var old = settings.Current.BattleBackground;
        File.Delete(path); Directory.CreateDirectory(path);
        Assert.False(settings.SetBattleBackground(false, id));
        Assert.Equal(old, settings.Current.BattleBackground); Assert.Equal(1, changes);
        Assert.Throws<ArgumentException>(() => settings.SetBattleBackground(true, "../escape"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"Enabled\":true,\"AssetId\":\"../escape\",\"Revision\":-1}")]
    public void InvalidSettingsNormalizeToDisabled(string background)
    {
        string path = Path.Combine(_directory, "invalid-settings.json"); File.WriteAllText(path, "{\"BattleBackground\":" + background + "}");
        var settings = new SettingsService(path);
        Assert.False(settings.Current.BattleBackground.Enabled); Assert.Null(settings.Current.BattleBackground.AssetId);
        Assert.True(settings.Current.BattleBackground.Revision >= 0);
    }

    [Fact]
    public void RuntimeReportsAreBoundedCoalescedAndForgotten()
    {
        int changes = 0; _store.StateChanged += () => changes++;
        _store.Report("a", "page", "ready", ""); _store.Report("a", "page", "ready", ""); Assert.Equal(1, changes);
        _store.Forget("a"); _store.Forget("a"); Assert.Equal(2, changes);
        for (int i=0; i<1000; i++) _store.Report(i.ToString(), "page", new string('s',90), new string('d',220));
        Assert.Equal(256, _store.Reports.Length); Assert.All(_store.Reports, r => { Assert.Equal(80,r.State.Length); Assert.Equal(200,r.Detail.Length); });
    }

    [Fact]
    public async Task WindowsImageProbeNormalizesAndBoundsOwnedPixelsWithoutUi()
    {
        // A locally generated BMP exercises the real Windows decoder/encoder
        // without starting a window, browser, user profile or external process.
        const int width = 3000, height = 1000, row = width * 3;
        string input = Path.Combine(_directory, "large.bmp");
        using (var file = new BinaryWriter(File.Create(input)))
        {
            file.Write((ushort)0x4d42); file.Write(54 + row*height); file.Write(0); file.Write(54);
            file.Write(40); file.Write(width); file.Write(height); file.Write((ushort)1); file.Write((ushort)24);
            file.Write(0); file.Write(row*height); file.Write(0); file.Write(0); file.Write(0); file.Write(0);
            file.Write(new byte[row*height]);
        }
        using var imported = await _store.ImportAsync(input, Jinnangdai.Shell.Helpers.BackgroundMediaProbe.ProbeAsync);
        Assert.Equal("image/png", imported.Asset.Media.ContentType);
        Assert.Equal((uint)2560, imported.Asset.Media.Width); Assert.Equal((uint)853, imported.Asset.Media.Height);
        var poster = await Windows.Storage.StorageFile.GetFileFromPathAsync(_store.PosterPath(imported.Asset.Id));
        using var stream = await poster.OpenReadAsync();
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        Assert.Equal((uint)640, decoder.PixelWidth); Assert.True(decoder.PixelHeight <= 360);
    }
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
