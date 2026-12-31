using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common.Presentation;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Services;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Common.Models;
using Jinnangdai.Common.Runtime;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class HeroPerformanceAndProfileTests
{
    [Theory]
    [InlineData(4UL * 1024 * 1024 * 1024, 8, true)]
    [InlineData(8UL * 1024 * 1024 * 1024, 16, true)]
    [InlineData(16UL * 1024 * 1024 * 1024, 2, true)]
    [InlineData(16UL * 1024 * 1024 * 1024, 8, false)]
    [InlineData(null, 2, true)]
    [InlineData(null, 8, false)]
    public void LowResourceProfileUsesMemoryAndProcessorLimits(ulong? memory, int processors, bool expected)
    {
        Assert.Equal(expected, Jinnangdai.Common.Diagnostics.LowResourcePolicy.IsLowResource(memory, processors));
    }

    [Fact]
    public async Task PluginSummaryRefreshDoesNotCopyLargeScriptBodies()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-summary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "large.js");
            File.WriteAllText(source, "// ==UserScript==\n// @name large\n// @version 1.0\n// ==/UserScript==\n/*" + new string('x', 2 * 1024 * 1024) + "*/");
            var store = new PluginStore(Path.Combine(root, "store"));
            await store.InstallAsync(source);
            store.ListSummaries();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++) Assert.Single(store.ListSummaries());
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 128 * 1024, "Metadata refresh copied script payloads");
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void BundlesAreSharedAcrossSlotsAndInvalidatedWithComponentMetadata()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-bundle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "payload"));
        try
        {
            File.WriteAllText(Path.Combine(root, "payload", "jinnangdai.runtime.js"), "window.fixture = true;");
            var injector = new ScriptInjector(root, Path.Combine(root, "runtime"), Path.Combine(root, "plugins"));
            var snapshot = injector.CaptureComponents();
            var plugins = Array.Empty<PluginMeta>();
            string first = injector.BuildGameEnhancementsScript(1, "guanfu", plugins, snapshot: snapshot);
            Assert.Same(first, injector.BuildGameEnhancementsScript(8, "guanfu", plugins, snapshot: snapshot));
            string changed = injector.BuildGameEnhancementsScript(8, "guanfu", plugins, snapshot: snapshot with { RuntimeSource = "cache", RuntimeVersion = "99.0.0" });
            Assert.NotSame(first, changed);
            Assert.Contains("99.0.0", changed);
            injector.InvalidateBundles();
            Assert.NotSame(first, injector.BuildGameEnhancementsScript(1, "guanfu", plugins, snapshot: snapshot));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void LegacyProfileIsDetectedWithoutCopyingBrowserData()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-profile-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "containers", "slot_2"));
            var policy = new BrowserProfilePolicy(root);
            Assert.Equal("slot-2", BrowserProfilePolicy.ProfileName(2));
            Assert.Equal("login-sheet", BrowserProfilePolicy.LoginProfileName);
            Assert.True(policy.HasLegacyData(2));
            Assert.True(policy.TryAcknowledgeLegacyTransition(2));
            Assert.True(File.Exists(Path.Combine(root, "browser-profiles", "slot-2.transition")));
            Assert.True(Directory.Exists(Path.Combine(root, "containers", "slot_2")));
            Assert.False(Directory.Exists(Path.Combine(root, "browser-profiles", "slot-2", "Default")));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void ScriptBundleCacheEvictsLeastRecentlyUsedEntries()
    {
        var cache = new ScriptBundleCache(capacity: 2, maximumBytes: 1024);
        int builds = 0;
        cache.GetOrAdd("a", () => "A" + ++builds);
        cache.GetOrAdd("b", () => "B" + ++builds);
        cache.GetOrAdd("a", () => "A" + ++builds);
        cache.GetOrAdd("c", () => "C" + ++builds);
        Assert.Equal(2, cache.Count);
        string value = cache.GetOrAdd("b", () => "B" + ++builds);
        Assert.Equal("B4", value);
    }

    [Fact]
    public void AssetFilterRejectsAuthenticatedAndDynamicRequests()
    {
        Assert.True(SharedAssetCache.IsSharedAsset(new Uri("https://cdn.sanguosha.com/game/main.wasm")));
        Assert.False(SharedAssetCache.IsSharedAsset(new Uri("https://cdn.sanguosha.com/api/session.json")));
        Assert.False(SharedAssetCache.IsSharedAsset(new Uri("https://cdn.sanguosha.com/game/main.wasm?token=secret")));
        Assert.False(SharedAssetCache.IsSharedAsset(new Uri("http://cdn.sanguosha.com/game/main.wasm")));
    }

    [Fact]
    public void HeroPaletteContainsRequiredSemanticTokens()
    {
        Assert.Equal("#856018", HeroThemeTokens.Light.Accent);
        Assert.Equal("#D8B46A", HeroThemeTokens.Dark.Accent);
        Assert.Equal(14, HeroThemeTokens.CardRadius);
        Assert.Equal(36, HeroThemeTokens.ControlHeight);
    }

    [Fact]
    public void BundleCacheEnforcesByteBudgetAndExplicitInvalidation()
    {
        var cache = new ScriptBundleCache(16, maximumBytes: 8);
        cache.GetOrAdd("a", () => "1234");
        cache.GetOrAdd("b", () => "5678");
        Assert.Equal(1, cache.Count);
        cache.GetOrAdd("large", () => "123456789");
        Assert.Equal(1, cache.Count);
        cache.Clear();
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void LargeGeneratedBundlesSpillToSessionTmpAndAreReusedWithoutLongTermRetention()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-bundle-disk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string? sessionRoot = null;
        SessionCacheManager? session = null;
        try
        {
            session = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
            sessionRoot = session.RootPath;
            var first = new ScriptBundleCache();
            first.ConfigureSessionCache(session);
            int builds = 0;
            string source = "window.fixture = true;/*" + new string('x', 3 * 1024 * 1024) + "*/";

            string created = first.GetOrAdd("stable-key", () => { builds++; return source; });
            Assert.Equal(source, created);
            Assert.Equal(1, builds);
            Assert.Equal(1, first.DiskWrites);
            Assert.Equal(0, first.Count);
            Assert.Equal(0, first.InMemoryBytes);
            string bundleFile = Assert.Single(Directory.EnumerateFiles(sessionRoot, "bundle-*.cache"));
            Assert.True(new FileInfo(bundleFile).Length <= session.CapacityBytes);

            var second = new ScriptBundleCache();
            second.ConfigureSessionCache(session);
            string reused = second.GetOrAdd("stable-key", () => throw new Xunit.Sdk.XunitException("disk hit unexpectedly rebuilt the bundle"));
            Assert.Equal(source, reused);
            Assert.Equal(1, second.DiskReads);
            Assert.Equal(0, second.InMemoryBytes);

            File.WriteAllText(bundleFile, "corrupt-cache");
            Assert.False(session.TryReadGeneratedBundle(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stable-key"))).ToLowerInvariant(), out _));
            Assert.False(File.Exists(bundleFile));

            second.Clear();
            Assert.Empty(Directory.EnumerateFiles(sessionRoot, "bundle-*.cache"));
            session.Dispose(); session = null;
            Assert.False(Directory.Exists(sessionRoot));
        }
        finally
        {
            session?.Dispose();
            try { Directory.Delete(root, true); } catch { }
        }
    }

    [Fact]
    public void RejectedResponseStreamIsReleasedWithoutEvictingActiveResponse()
    {
        using var owner = new ResponseStreamRegistry();
        using var accepted = new MemoryStream([1]);
        using var excess = new MemoryStream([2]);
        var response = owner.TryTrack(accepted, 1)!;
        Assert.NotNull(response);
        Assert.Null(owner.TryTrack(excess, 1));
        Assert.False(excess.CanRead);
        Assert.Equal(1, response.ReadByte());
        Assert.Equal(-1, response.ReadByte());
        Assert.Equal(0, owner.Count);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    public void BrowserArgumentsHonorEffectiveGpuMode(bool compatibility, bool preference, bool expected)
    {
        Assert.Equal(expected, BrowserProfilePolicy.UseHardwareAcceleration(compatibility, preference));
        Assert.Equal(expected ? BrowserProfilePolicy.OnlineBrowserArguments : "--disable-gpu", BrowserProfilePolicy.GetBrowserArguments(compatibility, preference));
    }

    [Fact]
    public void LowResourcePolicySelectsSoftwareRenderingWithoutChangingStoredPreference()
    {
        Assert.False(BrowserProfilePolicy.UseHardwareAcceleration(false, true, lowResourceDevice: true));
        Assert.True(BrowserProfilePolicy.UseHardwareAcceleration(false, true, lowResourceDevice: false));
        Assert.False(BrowserProfilePolicy.UseHardwareAcceleration(false, false, lowResourceDevice: false));
        Assert.Equal("--disable-gpu " + BrowserProfilePolicy.OnlineBrowserArguments,
            BrowserProfilePolicy.GetBrowserArguments(false, true, lowResourceDevice: true));
    }

    [Fact]
    public void ResponseStreamsCloseAtEofOrWhenTabCloses()
    {
        using var owner = new ResponseStreamRegistry();
        var source = new MemoryStream([1, 2]);
        var response = owner.Track(source);
        Assert.Equal(1, owner.Count);
        byte[] buffer = new byte[8];
        Assert.Equal(2, response.Read(buffer, 0, buffer.Length));
        Assert.Equal(0, response.Read(buffer, 0, buffer.Length));
        Assert.False(source.CanRead);
        Assert.Equal(0, owner.Count);
        var abandoned = new MemoryStream([3]);
        owner.Track(abandoned);
        owner.Dispose();
        Assert.False(abandoned.CanRead);
        Assert.Equal(0, owner.Count);
    }

    [Fact]
    public async Task DiskCachePruneRemovesExpiredAndOldestEntriesWithinBudget()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-budget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var cache = new SharedAssetCache(root, maximumDiskBytes: 5);
            await Task.Delay(100); // Allow the constructor's background maintenance to finish.
            string Write(string name, bool expired, int age)
            {
                string path = cache.GetCachePath(new Uri("https://cdn.sanguosha.com/" + name + ".png"));
                byte[] content = [1, 2, 3, 4];
                File.WriteAllBytes(path, content);
                File.WriteAllText(path + ".meta", JsonSerializer.Serialize(new { Bytes = 4L, Sha256 = Convert.ToHexString(SHA256.HashData(content)), Expires = DateTimeOffset.UtcNow.AddHours(expired ? -1 : 1), ContentType = "image/png" }));
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-age));
                return path;
            }
            string expired = Write("expired", true, 10), old = Write("old", false, 5), newest = Write("new", false, 0);
            await cache.PruneAsync();
            Assert.False(File.Exists(expired));
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(newest));
            using var hit = (await cache.OpenCachedAsync(new Uri("https://cdn.sanguosha.com/new.png")))!.Content;
            Assert.Equal(4, hit.Length);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("Classic")]
    [InlineData("HeroUI")]
    [InlineData("unknown")]
    public void LegacyStyleNormalizesToHeroUi(string value)
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-style-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new { UiStyle = value }));
            Assert.Equal("HeroUI", new SettingsService(path).Current.UiStyle);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ProfileNamesRejectInvalidSlots(int slot)
        => Assert.Throws<ArgumentOutOfRangeException>(() => BrowserProfilePolicy.ProfileName(slot));
}
