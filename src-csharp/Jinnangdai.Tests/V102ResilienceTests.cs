using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Installation;
using Jinnangdai.Common.Security;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V102ResilienceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "jnd-v102-" + Guid.NewGuid().ToString("N"));
    public V102ResilienceTests() => Directory.CreateDirectory(_directory);
    public void Dispose() => Directory.Delete(_directory, true);

    [Theory]
    [InlineData("{}", true)]
    [InlineData("{\"HardwareAccelerationEnabled\":false,\"StaggeredTabLoadingEnabled\":false,\"BackgroundMemoryOptimizationEnabled\":false}", false)]
    public void PerformanceDefaultsAndExplicitChoicesSurviveReload(string json, bool expected)
    {
        string path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, json);
        var settings = new SettingsService(path);
        Assert.Equal(expected, settings.Current.HardwareAccelerationEnabled);
        Assert.Equal(expected, settings.Current.StaggeredTabLoadingEnabled);
        Assert.Equal(expected, settings.Current.BackgroundMemoryOptimizationEnabled);
        settings.SetHardwareAcceleration(!expected);
        settings.SetStaggeredTabLoading(!expected);
        settings.SetBackgroundMemoryOptimization(!expected);
        var reloaded = new SettingsService(path);
        Assert.Equal(!expected, reloaded.Current.HardwareAccelerationEnabled);
        Assert.Equal(!expected, reloaded.Current.StaggeredTabLoadingEnabled);
        Assert.Equal(!expected, reloaded.Current.BackgroundMemoryOptimizationEnabled);
        // Do not leave global application schedulers disabled for other tests.
        settings.SetStaggeredTabLoading(true);
    }

    [Fact]
    public async Task SchedulerPrioritizesSelectedTabAndCancelsClosedTab()
    {
        var scheduler = new TabWorkScheduler();
        using var held = await scheduler.EnterAsync(() => false, default);
        var background = scheduler.EnterAsync(() => false, default);
        using var closed = new CancellationTokenSource();
        var cancelled = scheduler.EnterAsync(() => true, closed.Token);
        var foreground = scheduler.EnterAsync(() => true, default);
        closed.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.False(background.IsCompleted);
        held.Dispose();
        using (await foreground.WaitAsync(TimeSpan.FromSeconds(3))) Assert.False(background.IsCompleted);
        using var last = await background.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task DisablingSchedulerReleasesPendingJobsWithoutReleasingRunningLease()
    {
        var scheduler = new TabWorkScheduler();
        using var running = await scheduler.EnterAsync(() => false, default);
        var queued = scheduler.EnterAsync(() => false, default);
        scheduler.SetEnabled(false);
        using var bypass = await queued.WaitAsync(TimeSpan.FromSeconds(3));
        scheduler.SetEnabled(true);
        var next = scheduler.EnterAsync(() => false, default);
        Assert.False(next.IsCompleted);
        running.Dispose();
        using var final = await next.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void RecoveryHasSingleFlightBackoffAndRollingLimit()
    {
        var policy = new TabRecoveryPolicy();
        var now = DateTimeOffset.UtcNow;
        Assert.True(policy.TryBegin(now, out var first));
        Assert.Equal(TimeSpan.FromSeconds(1), first);
        Assert.False(policy.TryBegin(now, out _));
        policy.Complete();
        Assert.True(policy.TryBegin(now.AddSeconds(1), out var second));
        Assert.Equal(TimeSpan.FromSeconds(3), second);
        policy.Complete();
        Assert.False(policy.TryBegin(now.AddSeconds(299), out _));
        Assert.True(policy.TryBegin(now.AddMinutes(6), out var afterWindow));
        Assert.Equal(TimeSpan.FromSeconds(1), afterWindow);
    }

    [Fact]
    public void SlotResetCannotReuseAnotherLiveWindowProfile()
    {
        var settings = new SettingsService(Path.Combine(_directory, "settings.json"));
        int windowA = settings.GetNextSlot(), windowB = settings.GetNextSlot();
        settings.ReleaseSlot(windowA);
        settings.ResetSlotCounter();
        Assert.Equal(windowA, settings.GetNextSlot());
        Assert.NotEqual(windowB, settings.GetNextSlot());
    }

    [Fact]
    public void BackgroundCompatibilityIsExactIdempotentAndLeavesErrorFallbacksAlone()
    {
        string source = "({" + RuntimeCompatibilityPolicy.Contract + ",ASSET_TIMEOUT_MS:2e4}); fail('SPINE_ERROR');";
        string compatible = RuntimeCompatibilityPolicy.Prepare(source);
        Assert.Contains("FALLBACK_FPS:0", compatible);
        Assert.EndsWith(",ASSET_TIMEOUT_MS:2e4}); fail('SPINE_ERROR');", compatible);
        Assert.Equal(compatible, RuntimeCompatibilityPolicy.Prepare(compatible));
        Assert.Equal(source + source, RuntimeCompatibilityPolicy.Prepare(source + source));
        string future = source.Replace("DESIGN_WIDTH:876", "DESIGN_WIDTH:900");
        Assert.Equal(future, RuntimeCompatibilityPolicy.Prepare(future));
    }

    [Fact]
    public void BundledResourcesAreValidAssemblyAndDecryptWithoutSourceFiles()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Jinnangdai.Resources.dll");
        Assert.Equal("Jinnangdai.Resources", System.Reflection.AssemblyName.GetAssemblyName(path).Name);
        var payload = PayloadArchiveHelper.DecryptAndLoadPayload(ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory, "Payload"));
        Assert.True(payload["jinnangdai.runtime.js"].Length > 1_000_000);
        Assert.Contains("jinnangdai-runtime-version: 1.8.4", payload["jinnangdai.runtime.js"]);
        Assert.Contains(BackgroundBridgeScript.V30FrameContract, payload["jinnangdai.runtime.js"]);
        Assert.Equal(BackgroundBridgeScript.Prepare(payload["jinnangdai.runtime.js"]), RuntimeCompatibilityPolicy.Prepare(payload["jinnangdai.runtime.js"]));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "csharp-components.lock.json"))) root = root.Parent;
        Assert.NotNull(root);
        using (var componentLock = JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, "csharp-components.lock.json"))))
        {
            foreach (var component in componentLock.RootElement.GetProperty("components").EnumerateArray())
            {
                string fileName = Path.GetFileName(component.GetProperty("file").GetString()!);
                byte[] embeddedBytes = Encoding.UTF8.GetBytes(payload[fileName]);
                Assert.Equal(component.GetProperty("bytes").GetInt32(), embeddedBytes.Length);
                Assert.Equal(component.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(embeddedBytes)).ToLowerInvariant());
            }
        }
        Assert.Contains("unified-login.user.js", payload.Keys);
        Assert.DoesNotContain("installJinnangdaiUpdateCore", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        Assert.True(ResourceAssemblyLoader.ReadCore(AppContext.BaseDirectory).Length > 10000);
        Assert.Throws<InvalidDataException>(() => new ScriptInjector(_directory));
    }

    [Fact]
    public void RuntimeSnapshotsInvalidateWhenCacheIsCommittedOrCorrupted()
    {
        var store = new RuntimePayloadStore(_directory);
        JsonElement Record(string version)
        {
            string code = "window.version='" + version + "'";
            return JsonSerializer.SerializeToElement(new { schema = 1, version, code, bytes = Encoding.UTF8.GetByteCount(code), sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))) });
        }
        store.Commit(Record("2.0.0"));
        var first = store.Load()!.Value;
        Assert.True(first.Equals(store.Load()!.Value));
        store.Commit(Record("2.0.1"));
        Assert.Equal("2.0.1", store.Load()!.Value.GetProperty("version").GetString());
        File.WriteAllText(Path.Combine(_directory, "current.json"), "invalid");
        Assert.Equal("2.0.0", store.Load()!.Value.GetProperty("version").GetString());
    }

    [Theory]
    [InlineData("MainWindow.xaml")]
    [InlineData("src/Main.cs")]
    [InlineData("script.js")]
    [InlineData("Jinnangdai.Tests.dll")]
    [InlineData("Jinnangdai.Packager.exe")]
    [InlineData("payload.dat")]
    [InlineData("languages.dat")]
    [InlineData("Jinnangdai.Core.bin")]
    [InlineData("random.json")]
    [InlineData("Microsoft.UI.pri")]
    [InlineData("Views/MainWindow.xbf")]
    [InlineData("Microsoft.UI.Xaml.winmd")]
    [InlineData("zh-CN/Microsoft.ui.xaml.dll.mui")]
    [InlineData("en/Microsoft.UI.Xaml.resources.dll")]
    [InlineData("zh-Hans/Jinnangdai.resources.dll")]
    public void RuntimeManifestRejectsSourceToolsAndLoosePayloads(string path) => Assert.False(ReleasePackage.IsRuntimeFile(path));

    [Fact]
    public void ManifestDetectsExtraFilesTamperingAndProtectsUnknownTargetFiles()
    {
        string[] names = ["Jinnangdai.exe", "Jinnangdai.Client.exe", "Jinnangdai.Resources.dll", "Jinnangdai.Common.dll", "Jinnangdai.Client.runtimeconfig.json", "Jinnangdai.Client.deps.json", "Microsoft.UI.Xaml/Controls.dll"];
        foreach (string name in names)
        {
            string path = Path.Combine(_directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "fixture");
        }
        ReleasePackage.WriteManifest(_directory);
        ReleasePackage.Validate(_directory);
        File.AppendAllText(Path.Combine(_directory, "Jinnangdai.Resources.dll"), "corrupt");
        Assert.Throws<InvalidDataException>(() => ReleasePackage.Validate(_directory));
        File.WriteAllText(Path.Combine(_directory, "project.cs"), "user source");
        Assert.Throws<InvalidDataException>(() => ReleasePackage.WriteManifest(_directory));
        Assert.Throws<InvalidDataException>(() => ReleasePackage.PreflightTarget(_directory));
        Assert.Equal("user source", File.ReadAllText(Path.Combine(_directory, "project.cs")));
    }

    [Fact]
    public void NativeResourceArchiveAuthenticatesAndRejectsPlainSource()
    {
        string source = Path.Combine(_directory, "native");
        Directory.CreateDirectory(Path.Combine(source, "Views"));
        Directory.CreateDirectory(Path.Combine(source, "en"));
        Directory.CreateDirectory(Path.Combine(source, "zh-CN"));
        File.WriteAllText(Path.Combine(source, "Views/MainWindow.xbf"), "compiled fixture");
        File.WriteAllText(Path.Combine(source, "en/Library.resources.dll"), "English satellite");
        File.WriteAllText(Path.Combine(source, "zh-CN/Library.dll.mui"), "Chinese native language");
        File.WriteAllText(Path.Combine(source, "client.pri"), "binary resource fixture");
        File.WriteAllText(Path.Combine(source, "MainWindow.xaml"), "must not be packed");
        string archive = Path.Combine(_directory, "native.bin");
        RuntimeResourceArchive.Pack(source, archive, removeSource: true);
        Assert.False(Directory.Exists(Path.Combine(source, "en")));
        Assert.False(Directory.Exists(Path.Combine(source, "zh-CN")));
        Assert.True(File.Exists(Path.Combine(source, "MainWindow.xaml")));
        byte[] encrypted = File.ReadAllBytes(archive);
        Assert.DoesNotContain("compiled fixture", Encoding.UTF8.GetString(encrypted));
        string target = Path.Combine(_directory, "cache");
        RuntimeResourceArchive.Extract(encrypted, target);
        Assert.Equal("compiled fixture", File.ReadAllText(Path.Combine(target, "Views/MainWindow.xbf")));
        Assert.Equal("English satellite", File.ReadAllText(Path.Combine(target, "en/Library.resources.dll")));
        Assert.Equal("Chinese native language", File.ReadAllText(Path.Combine(target, "zh-CN/Library.dll.mui")));
        Assert.False(File.Exists(Path.Combine(target, "MainWindow.xaml")));
        encrypted[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => RuntimeResourceArchive.Extract(encrypted, target));
        Assert.Throws<InvalidDataException>(() => RuntimeResourceArchive.ReadFromAssembly(archive));
    }

    [Fact]
    public void ClosedProfileRestoreKeepsIdentityWithoutReusingLiveSlot()
    {
        var settings = new SettingsService(Path.Combine(_directory, "settings.json"));
        int slot = settings.GetNextSlot();
        settings.RememberClosedTab(new() { Slot = slot, EntryId = "4399" });
        Assert.Empty(settings.GetClosedTabs());
        settings.ReleaseSlot(slot);
        Assert.Single(settings.GetClosedTabs());
        Assert.Equal(slot, settings.GetNextSlot(slot));
        Assert.NotEqual(slot, settings.GetNextSlot(slot));
    }

    [Fact]
    public void DiagnosticsRedactsCredentialsAndUrls()
    {
        string message = "https://test.example/path?token=secret\nCookie: credential=value; other=hidden\n{\"password\":\"secret password\",\"token\":\"token value\"}\naccount=user123";
        string result = DiagnosticLog.Redact(message);
        Assert.DoesNotContain("test.example", result);
        Assert.DoesNotContain("credential", result);
        Assert.DoesNotContain("secret password", result);
        Assert.DoesNotContain("token value", result);
        Assert.DoesNotContain("user123", result);
        string escaped = DiagnosticLog.Redact("{\"password\":\"before\\\"after secret\",\"account\":\"name\"}");
        Assert.DoesNotContain("after secret", escaped);
        Assert.DoesNotContain("before", escaped);
    }

    [Fact]
    public async Task SharedAssetDownloadIsDeduplicatedWithIndependentReaderStreams()
    {
        var handler = new SlowAssetHandler();
        using var client = new HttpClient(handler);
        var cache = new SharedAssetCache(_directory, client);
        var uri = new Uri("https://web.sanguosha.com/res/shared.png");
        var first = cache.GetOrCreateAssetAsync(uri);
        var second = cache.GetOrCreateAssetAsync(uri);
        handler.Release.TrySetResult();
        var assets = await Task.WhenAll(first, second);
        Assert.Equal(1, handler.Count);
        Assert.All(assets, asset => Assert.NotNull(asset));
        using var a = assets[0]!.Content;
        using var b = assets[1]!.Content;
        Assert.NotSame(a, b);
        Assert.Equal(1, a.ReadByte());
        Assert.Equal(1, b.ReadByte());
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task CancellingOneAssetConsumerKeepsOtherTabsDownloadAlive()
    {
        var handler = new SlowAssetHandler();
        using var client = new HttpClient(handler);
        var cache = new SharedAssetCache(_directory, client);
        using var cancellation = new CancellationTokenSource();
        var uri = new Uri("https://web.sanguosha.com/res/shared.png");
        var closingTab = cache.GetOrCreateAssetAsync(uri, cancellationToken: cancellation.Token);
        var liveTab = cache.GetOrCreateAssetAsync(uri);
        cancellation.Cancel();
        Assert.Null(await closingTab);
        handler.Release.TrySetResult();
        var asset = await liveTab;
        Assert.NotNull(asset);
        asset!.Content.Dispose();
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task ClosingRequestHostCancelsPendingHttpWork()
    {
        var handler = new SlowAssetHandler();
        var requests = new GmRequestHost(new HttpClient(handler));
        var pending = requests.ExecuteRequestAsync("tab:top:1", "{\"url\":\"https://web.sanguosha.com/res/test.png\"}");
        requests.Dispose();
        using var result = JsonDocument.Parse(await pending.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Equal("abort", result.RootElement.GetProperty("kind").GetString());
        requests.Dispose();
    }

    [Theory]
    [InlineData("private")]
    [InlineData("no-store")]
    [InlineData("cookie")]
    public async Task PrivateResponsesNeverEnterSharedAccountCache(string header)
    {
        using var client = new HttpClient(new PrivateAssetHandler(header));
        var cache = new SharedAssetCache(_directory, client);
        var uri = new Uri("https://web.sanguosha.com/res/private.png");
        Assert.Null(await cache.GetOrCreateAssetAsync(uri));
        Assert.False(File.Exists(cache.GetCachePath(uri)));
        Assert.False(SharedAssetCache.IsSharedAsset(new Uri(uri + "?token=credential")));
    }

    private sealed class PrivateAssetHandler(string header) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            if (header == "cookie") response.Headers.TryAddWithoutValidation("Set-Cookie", "session=private");
            else response.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { Private = header == "private", NoStore = header == "no-store" };
            return Task.FromResult(response);
        }
    }

    private sealed class SlowAssetHandler : HttpMessageHandler
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Count;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Count);
            await Release.Task.WaitAsync(token);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            response.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromMinutes(5) };
            return response;
        }
    }
}
