using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V103PersistenceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "jnd-v103-" + Guid.NewGuid().ToString("N"));
    public V103PersistenceTests() => Directory.CreateDirectory(_directory);
    public void Dispose() => Directory.Delete(_directory, true);
    private MarketplaceInstallStore Market() => new(Path.Combine(_directory, "market.json"));

    [Fact]
    public void MarketDisableRetainsInstallationAndCannotBeOverwrittenByOldCatalog()
    {
        var market = Market();
        market.UpdateCatalog("1.8.4", new Dictionary<string, MarketplaceCatalogEntry>
        { ["test"] = new("插件", "2.0", "描述", true) });
        market.SetInstalled("test", true);
        var disabled = market.SetEnabled("test", false);
        Assert.True(disabled.Plugins["test"].Installed);
        Assert.False(MarketplaceBridgeScript.InstallationFlags(disabled)["test"]);
        Assert.False(Market().Read().Plugins["test"].Enabled);
        market.UpdateCatalog("1.8.1", new Dictionary<string, MarketplaceCatalogEntry> { ["test"] = new("旧插件", Installed: true) });
        Assert.Equal("2.0", market.Read().Plugins["test"].Version);
        Assert.False(market.Read().Plugins["test"].Enabled);
        Assert.Throws<InvalidOperationException>(() => market.SetInstalled("test", false, disabled.Revision - 1));
        market.SetInstalled("test", false, market.Read().Revision);
        market.Migrate("old-tab", new Dictionary<string, bool> { ["test"] = true });
        Assert.False(Market().Read().Plugins["test"].Installed);
    }

    [Fact]
    public void StartupSavesRetainUnopenedSlotsAcrossWindowChanges()
    {
        string path = Path.Combine(_directory, "settings.json");
        var service = new SettingsService(path);
        service.Update(s => s.Restore = true);
        service.SaveWindowSession("old", [new() { Slot = 1, UserId = "one" }, new() { Slot = 2, UserId = "two" }], 2);
        service = new SettingsService(path);
        var restore = service.ClaimStartupSession();
        service.SaveWindowSession("first", [restore[0]], 1);
        service.SaveWindowSession("other", [new() { Slot = 3 }], 3);
        service.CloseWindowSession("other");
        Assert.Equal("two", new SettingsService(path).FindSession(2)?.UserId);
        service.SaveWindowSession("first", restore, 2);
        service.SaveWindowSession("first", [restore[0]], 1);
        Assert.Null(new SettingsService(path).FindSession(2));
    }

    [Fact]
    public void AccountPreferencesPreserveImportsAndRejectStaleWindowWrites()
    {
        var store = new AccountPreferenceStore(_directory);
        string key = AccountPreferenceStore.AccountKey("guanfu", "123");
        var original = store.Merge(key, 1, 10, null, new()
        {
            ["dxc/AUTO_RECEIVE_SWITCH"] = JsonSerializer.SerializeToElement(true),
            ["jnd/voicePhrases"] = JsonSerializer.SerializeToElement(false),
            ["jnd/authToken"] = JsonSerializer.SerializeToElement("private"),
            ["pin/test"] = JsonSerializer.SerializeToElement(false)
        });
        Assert.Equal(3, original.Values.Count);
        var second = store.Merge(key, 2, 20, null, new());
        Assert.Equal(original.Revision, second.Revision);
        var changed = store.Merge(key, 2, 20, second.Revision, new()
        {
            ["dxc/AUTO_RECEIVE_SWITCH"] = JsonSerializer.SerializeToElement(false)
        });
        var stale = store.Merge(key, 1, 10, original.Revision, new()
        {
            ["dxc/AUTO_RECEIVE_SWITCH"] = JsonSerializer.SerializeToElement(true),
            ["jnd/voicePhrases"] = JsonSerializer.SerializeToElement(true)
        });
        Assert.False(stale.Values["dxc/AUTO_RECEIVE_SWITCH"].GetBoolean());
        Assert.True(stale.Values["jnd/voicePhrases"].GetBoolean());
        Assert.True(stale.Revision > changed.Revision);
        var reopened = new AccountPreferenceStore(_directory);
        Assert.Equal(stale.Revision, reopened.Merge(key, 1, 30, null, original.Values).Revision);
        Assert.Empty(reopened.Merge(AccountPreferenceStore.AccountKey("4399", "123"), 3, 10, null, new()).Values);
        Assert.Empty(reopened.Merge(AccountPreferenceStore.AccountKey("guanfu", "456"), 4, 10, null, new()).Values);
    }

    [Theory]
    [InlineData("payment/qr.png")]
    [InlineData("recharge/order.png")]
    [InlineData("ui.png?signature=private")]
    [InlineData("ui.png?ticket=private")]
    public void ChannelPaymentAssetsBypassSharedCache(string path)
    {
        Assert.False(SharedAssetCache.IsSharedAsset(new Uri("https://web.sanguosha.com/" + path)));
    }

    [Fact]
    public void AccountPreferencesRetryAndKeepTheNewestVerifiedLegacyFields()
    {
        var store = new AccountPreferenceStore(_directory);
        string key = AccountPreferenceStore.AccountKey("4399", "123");
        string path = Path.Combine(_directory, key + ".json");
        var first = store.Merge(key, 1, 20, null, new() { ["jnd/voicePhrases"] = JsonSerializer.SerializeToElement(false) });
        var older = store.Merge(key, 2, 10, null, new()
        {
            ["jnd/voicePhrases"] = JsonSerializer.SerializeToElement(true),
            ["dxc/SKIP_JIESUAN_SWITCH"] = JsonSerializer.SerializeToElement(true)
        });
        Assert.False(older.Values["jnd/voicePhrases"].GetBoolean());
        Assert.True(older.Values["dxc/SKIP_JIESUAN_SWITCH"].GetBoolean());
        Assert.True(older.Revision > first.Revision);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => store.Merge(key, 1, 20, older.Revision,
                new() { ["jnd/voicePhrases"] = JsonSerializer.SerializeToElement(true) }));
        var retried = store.Merge(key, 1, 20, older.Revision, new());
        Assert.True(retried.Values["jnd/voicePhrases"].GetBoolean());
        Assert.Equal(retried.Revision, new AccountPreferenceStore(_directory).Merge(key, 1, 20, null, new()).Revision);
    }

    [Fact]
    public void SettingsReloadShowsActualSavedTimeAndDefaultsHaveNoSaveTime()
    {
        string path = Path.Combine(_directory, "settings.json");
        var service = new SettingsService(path);
        Assert.Equal("defaults", service.Persistence.Phase);
        Assert.Null(service.Persistence.SavedAt);
        service.Update(s => s.UiThemeMode = "Dark");
        var savedAt = new DateTime(2026, 12, 1, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, savedAt);
        var loaded = new SettingsService(path);
        Assert.Equal("Dark", loaded.Current.UiThemeMode);
        Assert.Equal("loaded", loaded.Persistence.Phase);
        Assert.Equal(new DateTimeOffset(savedAt), loaded.Persistence.SavedAt);
    }

    [Fact]
    public void LegacyAccountsMergeOnlyInstallationFlagsAndUninstallWins()
    {
        var market = Market();
        market.Migrate("slot1:official", new Dictionary<string, bool> { ["one"] = true, ["other"] = false });
        market.SetInstalled("one", false);
        market.Migrate("slot2:4399", new Dictionary<string, bool> { ["one"] = true, ["two"] = true });
        var saved = Market().Read();
        Assert.False(saved.Plugins["one"].Installed);
        Assert.True(saved.Plugins["one"].Explicit);
        Assert.True(saved.Plugins["two"].Installed);
        Assert.False(saved.Plugins.ContainsKey("other"));
        market.SetInstalled("one", true);
        Assert.True(Market().Read().Plugins["one"].Installed);
    }

    [Fact]
    public void MigratedProfileDoesNotReapplyItsOldFlags()
    {
        var market = Market();
        market.Migrate("slot1", new Dictionary<string, bool> { ["one"] = true });
        long revision = market.Read().Revision;
        market.Migrate("slot1", new Dictionary<string, bool> { ["later"] = true });
        Assert.Equal(revision, Market().Read().Revision);
        Assert.False(Market().Read().Plugins.ContainsKey("later"));
    }

    [Fact]
    public void RemovedUpstreamModuleKeepsInstallationAndOldPageCannotDowngradeCatalog()
    {
        var market = Market();
        market.UpdateCatalog("1.7.3", new Dictionary<string, string> { ["one"] = "插件一" });
        market.SetInstalled("one", true);
        market.UpdateCatalog("1.7.4", new Dictionary<string, string>());
        market.UpdateCatalog("1.7.3", new Dictionary<string, string> { ["one"] = "旧目录" });
        var plugin = Market().Read().Plugins["one"];
        Assert.True(plugin.Installed);
        Assert.False(plugin.Available);
        Assert.Equal("插件一", plugin.Name);
    }

    [Fact]
    public async Task IndependentStoresSerializeConcurrentInstallsAndExplicitUninstalls()
    {
        await Task.WhenAll(Enumerable.Range(0, 32).Select(i => Task.Run(() => Market().SetInstalled("plugin" + i, true))));
        await Task.WhenAll(Enumerable.Range(0, 16).Select(i => Task.Run(() => Market().SetInstalled("plugin" + i, false))));
        var snapshot = Market().Read();
        Assert.Equal(48, snapshot.Revision);
        Assert.Equal(16, snapshot.Plugins.Values.Count(p => p.Installed));
        Assert.All(snapshot.Plugins.Values, p => Assert.True(p.Explicit));
    }

    [Fact]
    public void SaveFailurePreservesGoodStateAndMigrationCanRetry()
    {
        var market = Market();
        market.SetInstalled("one", true);
        File.Delete(Path.Combine(_directory, "market.json.bak"));
        Directory.CreateDirectory(Path.Combine(_directory, "market.json.bak"));
        var error = Xunit.Record.Exception(() => market.Migrate("slot2", new Dictionary<string, bool> { ["two"] = true }));
        Assert.True(error is IOException or UnauthorizedAccessException);
        var previous = market.Read();
        Assert.True(previous.Plugins["one"].Installed);
        Assert.DoesNotContain("slot2", previous.MigratedProfiles);
        Directory.Delete(Path.Combine(_directory, "market.json.bak"));
        market.Migrate("slot2", new Dictionary<string, bool> { ["two"] = true });
        Assert.True(Market().Read().Plugins["two"].Installed);
    }

    [Fact]
    public void CorruptPrimaryUsesBackupAndTwoCorruptCopiesNeverSilentlyReset()
    {
        var market = Market();
        market.SetInstalled("one", false);
        market.SetInstalled("two", true);
        File.WriteAllText(Path.Combine(_directory, "market.json"), "invalid");
        Assert.False(Market().Read().Plugins["one"].Installed);
        File.WriteAllText(Path.Combine(_directory, "market.json.bak"), "invalid");
        Assert.Throws<InvalidDataException>(() => Market().Read());
        Assert.Throws<InvalidDataException>(() => Market().SetInstalled("three", true));
    }

    [Theory]
    [InlineData("../one")]
    [InlineData("")]
    [InlineData("one\nsecret")]
    public void InvalidMarketIdentifiersAreRejected(string id) => Assert.Throws<InvalidDataException>(() => Market().SetInstalled(id, true));

    [Fact]
    public void SessionRestoresActualProfilesOnceAndRespectsRestoreOff()
    {
        string path = Path.Combine(_directory, "settings.json");
        var first = new SettingsService(path);
        int one = first.GetNextSlot(), two = first.GetNextSlot();
        first.SaveWindowSession("window", [new() { Slot = one, EntryId = "guanfu" }, new() { Slot = two, EntryId = "4399" }], two);
        first.CloseWindowSession("window");
        var restart = new SettingsService(path);
        var session = restart.ClaimStartupSession();
        Assert.Equal(new[] { one, two }, session.Select(t => t.Slot));
        Assert.Equal(two, restart.Current.LastSelectedSlot);
        Assert.Empty(restart.ClaimStartupSession());
        Assert.Equal(one, restart.GetNextSlot(one));
        Assert.NotEqual(one, restart.GetNextSlot(one));
        restart.Update(s => s.Restore = false);
        Assert.Empty(new SettingsService(path).ClaimStartupSession());
    }

    [Fact]
    public void ClosingOneWindowKeepsOtherSessionAndNextSlotNeverReusesSavedIdentity()
    {
        string path = Path.Combine(_directory, "settings.json");
        var settings = new SettingsService(path);
        settings.SaveWindowSession("a", [new() { Slot = 8 }], 8);
        settings.SaveWindowSession("b", [new() { Slot = 9 }], 9);
        settings.CloseWindowSession("a");
        Assert.Equal(9, Assert.Single(settings.Current.LastSessionTabs).Slot);
        Assert.Equal(9, settings.GetNextSlot(9));
        settings.CloseWindowSession("b");
        Assert.Equal(9, Assert.Single(new SettingsService(path).ClaimStartupSession()).Slot);
        Assert.True(new SettingsService(path).GetNextSlot() > 9);
    }

    [Theory]
    [InlineData("RenderProcessUnresponsive", PageFailureAction.Wait)]
    [InlineData("RenderProcessExited", PageFailureAction.Reload)]
    [InlineData("FrameRenderProcessExited", PageFailureAction.Reload)]
    [InlineData("BrowserProcessExited", PageFailureAction.Recreate)]
    [InlineData("GpuProcessExited", PageFailureAction.ObserveGpu)]
    [InlineData("Unknown", PageFailureAction.Ignore)]
    public void UnresponsivePageDoesNotConsumeCrashRecoveryBudget(string kind, PageFailureAction action)
        => Assert.Equal(action, TabRecoveryPolicy.Classify(kind));

    [Theory]
    [InlineData("1.8.0-beta.10", "1.8.0-beta.2", true)]
    [InlineData("1.8.0-beta.2", "1.8.0-beta.10", false)]
    [InlineData("1.8.0", "1.8.0-beta.10", true)]
    public void ComponentVersionsUseNumericPrereleaseIdentifiers(string candidate, string current, bool newer)
        => Assert.Equal(newer, RuntimePayloadStore.IsNewer(candidate, current));

    private static JsonElement Record(string version, string code)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(code);
        return JsonSerializer.SerializeToElement(new { schema = 1, version, code, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
    }

    [Fact]
    public void SlowOldDownloadCannotReplaceNewerRuntimeOrPlugin()
    {
        var runtime = new RuntimePayloadStore(Path.Combine(_directory, "runtime"));
        runtime.Commit(Record("2.0.0", "new")); runtime.Commit(Record("1.9.9", "old"));
        Assert.Equal("2.0.0", runtime.Load()!.Value.GetProperty("version").GetString());
        var plugins = new BuiltInPluginPayloadStore(Path.Combine(_directory, "plugins"));
        const string source = "https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js";
        plugins.Commit("daxiaochao", "2.0.0", source, Encoding.UTF8.GetBytes("new"));
        plugins.Commit("daxiaochao", "1.9.9", source, Encoding.UTF8.GetBytes("old"));
        Assert.Equal("2.0.0", plugins.LoadNewest("daxiaochao")!.Version);
    }

    [Fact]
    public void DocumentSnapshotStaysFixedWhenBackgroundDownloadCommits()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "payload"));
        File.WriteAllText(Path.Combine(_directory, "payload", "jinnangdai.runtime.js"), "// jinnangdai-runtime-version: 1.7.3\nwindow.seed=true;");
        File.WriteAllText(Path.Combine(_directory, "payload", "daxiaochao.user.js"), "// @version 1.20.0\nwindow.small=true;");
        File.WriteAllText(Path.Combine(_directory, "payload", "unified-login.user.js"), "");
        string runtimeDirectory = Path.Combine(_directory, "runtime");
        var store = new RuntimePayloadStore(runtimeDirectory);
        store.Commit(Record("2.0.0", "window.snapshotTwo=true;"));
        var injector = new ScriptInjector(_directory, runtimeDirectory, Path.Combine(_directory, "plugins"), runtimeCacheValidator: _ => true);
        var snapshot = injector.CaptureComponents();
        store.Commit(Record("3.0.0", "window.snapshotThree=true;"));
        string oldDocument = injector.BuildGameEnhancementsScript(1, "guanfu", [], snapshot: snapshot);
        Assert.Contains("window.snapshotTwo=true;", oldDocument);
        Assert.DoesNotContain("window.snapshotThree=true;", oldDocument);
        Assert.Equal("3.0.0", injector.CaptureComponents().RuntimeVersion);
        Assert.Contains("get currentRuntimeVersion()", injector.BuildBootstrapScript(1, "guanfu"));
    }

    [Fact]
    public void VerifiedUnknownCachedRuntimeRemainsUsable()
    {
        string payload = Path.Combine(_directory, "payload");
        Directory.CreateDirectory(payload);
        File.WriteAllText(Path.Combine(payload, "jinnangdai.runtime.js"), "// jinnangdai-runtime-version: 1.7.3\nwindow.seed=true;");
        File.WriteAllText(Path.Combine(payload, "daxiaochao.user.js"), "// @version 1.21.0\nwindow.small=true;");
        File.WriteAllText(Path.Combine(payload, "unified-login.user.js"), "window.login=true;");
        string runtimeDirectory = Path.Combine(_directory, "runtime");
        new RuntimePayloadStore(runtimeDirectory).Commit(Record("1.8.0", "// jinnangdai-runtime-version: 1.8.0\nwindow.unadapted=true;"));

        var injector = new ScriptInjector(_directory, runtimeDirectory, Path.Combine(_directory, "plugins"));
        var snapshot = injector.CaptureComponents();

        Assert.Equal("1.8.0", snapshot.RuntimeVersion);
        Assert.Equal("cache", snapshot.RuntimeSource);
        Assert.Contains("window.unadapted=true", snapshot.RuntimeCode);
    }

    [Fact]
    public void OlderRuntimeCacheDoesNotReplaceBundled181()
    {
        string payload = Path.Combine(_directory, "payload");
        Directory.CreateDirectory(payload);
        File.WriteAllText(Path.Combine(payload, "jinnangdai.runtime.js"), "// jinnangdai-runtime-version: 1.8.1\nwindow.bundled181=true;");
        File.WriteAllText(Path.Combine(payload, "daxiaochao.user.js"), "// @version 1.21.0\nwindow.small=true;");
        File.WriteAllText(Path.Combine(payload, "unified-login.user.js"), "window.login=true;");
        string runtimeDirectory = Path.Combine(_directory, "runtime");
        new RuntimePayloadStore(runtimeDirectory).Commit(Record("1.8.0", "// jinnangdai-runtime-version: 1.8.0\nwindow.stale180=true;"));

        var injector = new ScriptInjector(_directory, runtimeDirectory, Path.Combine(_directory, "plugins"));
        var snapshot = injector.CaptureComponents();

        Assert.Equal("1.8.1", injector.BundledRuntimeVersion);
        Assert.Equal("1.8.1", snapshot.RuntimeVersion);
        Assert.Equal("bundled", snapshot.RuntimeSource);
        Assert.Contains("window.bundled181=true", snapshot.RuntimeCode);
        Assert.DoesNotContain("window.stale180=true", snapshot.RuntimeCode);
    }

    [Theory]
    [InlineData("config.json")]
    [InlineData("manifest.txt")]
    [InlineData("pve/level.bin")]
    [InlineData("config/game.bin")]
    [InlineData("level/manifest.sgs")]
    [InlineData("voice.mp3")]
    public void ChangingFlowsAndMediaStayWithBrowser(string path)
        => Assert.False(SharedAssetCache.IsSharedAsset(new Uri("https://web.sanguosha.com/res/" + path)));

    [Theory]
    [InlineData("expired")]
    [InlineData("tampered")]
    [InlineData("truncated")]
    public async Task CachedAssetsRevalidateExpiryLengthAndHash(string fault)
    {
        var handler = new PublicAssetHandler();
        using var client = new HttpClient(handler);
        var cache = new SharedAssetCache(Path.Combine(_directory, "assets"), client);
        var uri = new Uri("https://web.sanguosha.com/res/ui.png");
        (await cache.GetOrCreateAssetAsync(uri))!.Content.Dispose();
        string path = cache.GetCachePath(uri);
        if (fault == "expired")
        {
            var metadata = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(path + ".meta"))!;
            metadata["Expires"] = JsonSerializer.SerializeToElement(DateTimeOffset.UtcNow.AddDays(-1));
            File.WriteAllText(path + ".meta", JsonSerializer.Serialize(metadata));
        }
        else File.WriteAllBytes(path, fault == "tampered" ? [3, 2, 1] : [1]);
        (await cache.GetOrCreateAssetAsync(uri))!.Content.Dispose();
        Assert.Equal(2, handler.Count);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task RepeatedCacheMissesAfterCompletedDownloadsStartFreshTransfers()
    {
        var handler = new PublicAssetHandler();
        using var client = new HttpClient(handler);
        var cache = new SharedAssetCache(Path.Combine(_directory, "assets"), client);
        var uri = new Uri("https://web.sanguosha.com/res/ui.png");
        string path = cache.GetCachePath(uri);
        for (int transfer = 1; transfer <= 64; transfer++)
        {
            using (var content = (await cache.GetOrCreateAssetAsync(uri))?.Content)
            {
                Assert.Equal(transfer, handler.Count);
                Assert.NotNull(content);
                Assert.Equal(1, content.ReadByte());
                Assert.Equal(2, content.ReadByte());
                Assert.Equal(3, content.ReadByte());
                Assert.Equal(-1, content.ReadByte());
            }
            File.WriteAllBytes(path, [1]);
        }
    }

    private sealed class PublicAssetHandler : HttpMessageHandler
    {
        public int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            response.Headers.CacheControl = new CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromMinutes(5) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(response);
        }
    }
}
