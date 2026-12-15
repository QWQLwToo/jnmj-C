using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

[CollectionDefinition("Global diagnostic and process fixtures", DisableParallelization = true)]
public sealed class GlobalDiagnosticAndProcessFixtureCollection { }

[Collection("Global diagnostic and process fixtures")]
public class BuiltInPluginUpdateTests
{
    [Theory]
    [InlineData(1768, 1142, 1768, 994, 0, 74)]
    [InlineData(1280, 720, 1280, 720, 0, 0)]
    [InlineData(900, 900, 900, 506, 0, 197)]
    public void ViewportFitMaximizesWithoutCropping(double width, double height, double expectedWidth, double expectedHeight, double left, double top)
    {
        var result = GameViewportFit.Calculate(width, height);
        Assert.Equal(expectedWidth, result.Width);
        Assert.Equal(expectedHeight, result.Height);
        Assert.Equal(left, result.Left);
        Assert.Equal(top, result.Top);
        Assert.True(result.Width <= width && result.Height <= height);
        Assert.Equal(16d / 9d, result.Width / result.Height, 2);
    }

    [Theory]
    [InlineData(0, 720)]
    [InlineData(1280, 0)]
    [InlineData(-1, 720)]
    public void ViewportFitRejectsInvalidDimensions(double width, double height)
    {
        var result = GameViewportFit.Calculate(width, height);
        Assert.Equal(0, result.Width);
        Assert.Equal(0, result.Height);
        Assert.Equal(0, result.Scale);
    }

    [Fact]
    public void ViewportFitRejectsNonFiniteDimensions()
    {
        var result = GameViewportFit.Calculate(double.NaN, 720);
        Assert.Equal(0, result.Width);
        Assert.Equal(0, result.Height);
        Assert.Equal(0, result.Scale);
    }

    [Fact]
    public void ViewportFitUsesSuppliedSourceAspectRatio()
    {
        var result = GameViewportFit.Calculate(1200, 700, 1000, 700);
        Assert.Equal(1000, result.Width);
        Assert.Equal(700, result.Height);
        Assert.Equal(100, result.Left);
        Assert.Equal(0, result.Top);
        Assert.Equal(10d / 7d, result.Width / result.Height, 2);
    }

    [Theory]
    [InlineData(0.1, 0.25)]
    [InlineData(0.75, 0.75)]
    [InlineData(1.5, 1.5)]
    public void ViewportFitNormalizesUserScale(double value, double expected)
    {
        Assert.Equal(expected, GameViewportFit.NormalizeScale(value));
    }

    [Fact]
    public void ViewportFitAppliesUserScaleAfterMaximumFit()
    {
        var result = GameViewportFit.Calculate(1600, 900, viewportScale: 0.5);
        Assert.Equal(800, result.Width);
        Assert.Equal(450, result.Height);
        Assert.Equal(400, result.Left);
        Assert.Equal(225, result.Top);
    }

    [Fact]
    public async Task VerifiedUpdatesAreStagedWithoutPluginReloadEvent()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-builtins-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime = true;");
            string runtimeHash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 打小抄一将成名\n// @version 99.0.0\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==\nwindow.dxc=true;";
            using var client = new HttpClient(new UpdateHandler(runtime, runtimeHash, dxc));
            var runtimeStore = new RuntimePayloadStore(Path.Combine(root, "runtime"));
            var pluginStore = new BuiltInPluginPayloadStore(Path.Combine(root, "plugins"));
            var service = new BuiltInPluginUpdateService(client, runtimeStore, pluginStore);
            int reloadEvents = 0;
            long eventCursor = DiagnosticLog.OutputSequence;
            void OnReload() => reloadEvents++;
            SettingsService.Instance.PluginsStateChanged += OnReload;
            try { Assert.Equal(OperationResult.Success, await service.CheckWithResultAsync(manual: true)); }
            finally { SettingsService.Instance.PluginsStateChanged -= OnReload; }

            AssertUpdateEvents(eventCursor, "success", "success");

            Assert.Equal("99.0.0", runtimeStore.Load()!.Value.GetProperty("version").GetString());
            Assert.Equal("99.0.0", pluginStore.LoadNewest("daxiaochao")!.Version);
            Assert.Contains("等待", service.Status);
            Assert.DoesNotContain("正在运行 99.0.0", service.Status);
            service.RegisterDocument("old-tab");
            service.RegisterDocument("new-tab");
            Assert.False(service.ReportRuntimeVersion("stale-token", "jinnangdai", "99.0.0"));
            Assert.False(service.ReportRuntimeVersion("new-tab", "unknown", "99.0.0"));
            Assert.False(service.ReportRuntimeVersion("new-tab", "jinnangdai", "invalid"));
            Assert.True(service.ReportRuntimeVersion("old-tab", "jinnangdai", "1.7.1"));
            Assert.True(service.ReportRuntimeVersion("new-tab", "jinnangdai", "99.0.0"));
            Assert.Contains("1 个页面仍运行旧版本", service.Status);
            service.ForgetDocument("old-tab");
            Assert.False(service.ReportRuntimeVersion("old-tab", "jinnangdai", "1.7.1"));
            Assert.Contains("正在运行 99.0.0，已是最新", service.Status);
            Assert.DoesNotContain("锦囊袋：99.0.0 已下载待应用", service.Status);
            Assert.Equal(0, reloadEvents);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ThrowingLatestStateSubscriberDoesNotTurnSuccessfulChecksIntoFailures()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-builtins-subscriber-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 1.8.1\nwindow.runtime=true;");
            string runtimeHash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 三国杀小抄\n// @version 1.21.0\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==\nwindow.dxc=true;";
            using var client = new HttpClient(new UpdateHandler(runtime, runtimeHash, dxc, runtimeVersion: "1.8.1"));
            var service = new BuiltInPluginUpdateService(client, new RuntimePayloadStore(Path.Combine(root, "runtime")),
                new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")));
            service.StateChanged += () =>
            {
                if (service.ComponentSnapshots.Any(snapshot => snapshot.Phase == "latest"))
                    throw new InvalidOperationException("subscriber failure");
            };

            Assert.Equal(OperationResult.Success, await service.CheckWithResultAsync(manual: true));

            Assert.All(service.ComponentSnapshots, snapshot => Assert.Equal("latest", snapshot.Phase));
            Assert.DoesNotContain("暂存失败", service.Status);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task MetadataPreflightReportsAvailableVersionsWithoutDownloadingPayloads()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-builtins-preflight-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime=true;");
            string runtimeHash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 三国杀打小抄\n// @version 99.0.0\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==\nwindow.dxc=true;";
            var handler = new UpdateHandler(runtime, runtimeHash, dxc);
            using var client = new HttpClient(handler);
            var runtimeStore = new RuntimePayloadStore(Path.Combine(root, "runtime"));
            var pluginStore = new BuiltInPluginPayloadStore(Path.Combine(root, "plugins"));
            var service = new BuiltInPluginUpdateService(client, runtimeStore, pluginStore);

            Assert.Equal(OperationResult.Success, await service.CheckMetadataAsync().WaitAsync(TimeSpan.FromSeconds(5)));

            var snapshots = service.ComponentSnapshots.ToDictionary(item => item.Component);
            Assert.Equal("99.0.0", snapshots["jinnangdai"].LatestVersion);
            Assert.Equal("available", snapshots["jinnangdai"].Phase);
            Assert.Equal("99.0.0", snapshots["daxiaochao"].LatestVersion);
            Assert.Equal("available", snapshots["daxiaochao"].Phase);
            Assert.Equal(0, handler.PayloadRequests);
            Assert.Null(runtimeStore.Load());
            Assert.Null(pluginStore.LoadNewest("daxiaochao"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task RuntimePreflightRejectsPayloadRequiringANewerClient()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-builtins-minimum-client-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime=true;");
            string runtimeHash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 三国杀小抄\n// @version 99.0.0\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==\nwindow.dxc=true;";
            var handler = new UpdateHandler(runtime, runtimeHash, dxc, minimumShell: "99.0.0");
            using var client = new HttpClient(handler);
            var runtimeStore = new RuntimePayloadStore(Path.Combine(root, "runtime"));
            var service = new BuiltInPluginUpdateService(client, runtimeStore,
                new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")));

            Assert.Equal(OperationResult.Success, await service.CheckMetadataAsync().WaitAsync(TimeSpan.FromSeconds(5)));

            var runtimeSnapshot = service.ComponentSnapshots.Single(item => item.Component == "jinnangdai");
            Assert.Equal("incompatible", runtimeSnapshot.Phase);
            Assert.Contains("99.0.0", runtimeSnapshot.Error);
            Assert.Equal(0, handler.PayloadRequests);
            Assert.Null(runtimeStore.Load());
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("1.0.5", "available")]
    [InlineData("1.2.0", "incompatible")]
    public async Task RuntimePreflightUsesClientVersionForCompatibility(string minimumVersion, string expectedPhase)
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-builtins-shell-compatibility-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime=true;");
            string runtimeHash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 三国杀小抄\n// @version 99.0.0\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==\nwindow.dxc=true;";
            var handler = new UpdateHandler(runtime, runtimeHash, dxc, minimumShell: minimumVersion);
            using var client = new HttpClient(handler);
            var runtimeStore = new RuntimePayloadStore(Path.Combine(root, "runtime"));
            var service = new BuiltInPluginUpdateService(client, runtimeStore,
                new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")));

            Assert.Equal("1.0.5", Jinnangdai.Common.ClientVersionInfo.RawVersion);
            Assert.Equal("1.0.5", Jinnangdai.Common.ClientVersionInfo.RuntimeShellCompatibilityVersion);
            Assert.Equal(OperationResult.Success, await service.CheckMetadataAsync().WaitAsync(TimeSpan.FromSeconds(5)));

            var runtimeSnapshot = service.ComponentSnapshots.Single(item => item.Component == "jinnangdai");
            Assert.Equal(expectedPhase, runtimeSnapshot.Phase);
            Assert.Equal(0, handler.PayloadRequests);
            Assert.Null(runtimeStore.Load());
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false, "SHA-256")]
    [InlineData(true, "不受信任")]
    public async Task InvalidDigestAndRedirectAreRejected(bool redirect, string expectedError)
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-update-reject-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime=true;");
            string hash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 三国杀打小抄\n// @version 1.19.5\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==";
            using var client = new HttpClient(new UpdateHandler(runtime, hash, dxc, corruptDigest: !redirect, redirectRuntimeMetadata: redirect));
            var runtimeStore = new RuntimePayloadStore(Path.Combine(root, "runtime"));
            var service = new BuiltInPluginUpdateService(client, runtimeStore, new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")));
            long eventCursor = DiagnosticLog.OutputSequence;
            Assert.Equal(OperationResult.Failure, await service.CheckWithResultAsync(manual: true));
            AssertUpdateEvents(eventCursor, "failure", "success");
            Assert.Null(runtimeStore.Load());
            Assert.Contains(expectedError, service.Status);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task UnknownRuntimeIsStagedAfterSourceLengthAndDigestVerification()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-update-incompatible-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime=true;");
            string hash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            string dxc = "// ==UserScript==\n// @name 三国杀打小抄\n// @version 1.21.0\n// @downloadURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js\n// @updateURL https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js\n// ==/UserScript==";
            using var client = new HttpClient(new UpdateHandler(runtime, hash, dxc));
            var runtimeStore = new RuntimePayloadStore(Path.Combine(root, "runtime"));
            var service = new BuiltInPluginUpdateService(client, runtimeStore,
                new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")), _ => false);
            long eventCursor = DiagnosticLog.OutputSequence;
            Assert.Equal(OperationResult.Success, await service.CheckWithResultAsync(manual: true));
            AssertUpdateEvents(eventCursor, "success", "success");
            Assert.Equal("99.0.0", runtimeStore.Load()!.Value.GetProperty("version").GetString());
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void BundledRuntimeIsAcceptedByBackportedShellAdapter()
    {
        var payload = Jinnangdai.Common.Security.ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory, "Payload");
        var components = Jinnangdai.Common.Security.PayloadArchiveHelper.DecryptAndLoadPayload(payload);
        Assert.True(BackgroundBridgeScript.SupportsHostBackgroundAdapter(components["jinnangdai.runtime.js"]));
    }

    [Fact]
    public async Task ContainedCancellationReturnsCancelledAndReleasesCheckGate()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-update-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var cancellation = new CancellationTokenSource();
            using var client = new HttpClient(new CancelUpdateHandler(cancellation));
            var service = new BuiltInPluginUpdateService(client, new RuntimePayloadStore(Path.Combine(root, "runtime")),
                new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")));
            long eventCursor = DiagnosticLog.OutputSequence;
            Assert.Equal(OperationResult.Cancelled, await service.CheckWithResultAsync(manual: true, cancellation.Token));
            AssertUpdateEvents(eventCursor, "cancelled", "cancelled");
            Assert.Contains("已取消", service.Status);
            // The subsequent contained HTTP failure must run, not stay behind
            // the previous invocation's gate or inherit its cancelled state.
            Assert.Equal(OperationResult.Failure, await service.CheckWithResultAsync(manual: true).WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class CancelUpdateHandler(CancellationTokenSource cancellation) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }

    [Fact]
    public async Task CancellationOfSecondComponentDoesNotCompleteFirstComponentTwice()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-update-partial-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] runtime = Encoding.UTF8.GetBytes("// jinnangdai-runtime-version: 99.0.0\nwindow.runtime=true;");
            string hash = Convert.ToHexString(SHA256.HashData(runtime)).ToLowerInvariant();
            using var cancellation = new CancellationTokenSource();
            using var client = new HttpClient(new CancelSecondComponentHandler(cancellation, new UpdateHandler(runtime, hash, "")));
            var service = new BuiltInPluginUpdateService(client, new RuntimePayloadStore(Path.Combine(root, "runtime")),
                new BuiltInPluginPayloadStore(Path.Combine(root, "plugins")));
            long eventCursor = DiagnosticLog.OutputSequence;
            Assert.Equal(OperationResult.Cancelled, await service.CheckWithResultAsync(manual: true, cancellation.Token));
            AssertUpdateEvents(eventCursor, "success", "cancelled");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class CancelSecondComponentHandler(CancellationTokenSource cancellation, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("daxiaochao.meta.js", StringComparison.Ordinal)) cancellation.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return base.SendAsync(request, cancellationToken);
        }
    }

    private static void AssertUpdateEvents(long cursor, string runtimeResult, string pluginResult)
    {
        var events = DiagnosticLog.ReadEvents(cursor, 2000).Where(entry => entry.Action == "update.check").ToArray();
        Assert.Equal(4, events.Length);
        Assert.Equal(2, events.Select(entry => entry.OperationId).Distinct().Count());
        foreach (var (source, result) in new[] { ("jinnangdai", runtimeResult), ("daxiaochao", pluginResult) })
        {
            var component = events.Where(entry => entry.Source == source).ToArray();
            Assert.Equal(new[] { "accepted", result }, component.Select(entry => entry.Result));
            Assert.Single(component.Select(entry => entry.OperationId).Distinct());
        }
        var output = DiagnosticLog.ReadOutput(cursor, 2000).Entries.Where(entry => entry.Operation?.Action == "update.check").ToArray();
        Assert.Equal(2, output.Count(entry => entry.Operation!.Count));
    }

    [Fact]
    public void StagedPluginFallsBackToLastKnownGoodAndRejectsUntrustedSource()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-plugin-store-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new BuiltInPluginPayloadStore(root);
            string source = "https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.user.js";
            store.Commit("daxiaochao", "1.0.0", source, Encoding.UTF8.GetBytes("// one"));
            store.Commit("daxiaochao", "1.1.0", source, Encoding.UTF8.GetBytes("// two"));
            File.WriteAllText(Path.Combine(root, "daxiaochao", "current.json"), "broken");
            Assert.Equal("1.0.0", store.LoadNewest("daxiaochao")!.Version);
            Assert.Throws<InvalidDataException>(() => store.Commit("daxiaochao", "1.2.0", "https://evil.example/x.user.js", Encoding.UTF8.GetBytes("// bad")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task LocalPluginInstallIsTransactionalAndKeepsPreviousScriptOnIndexFailure()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-plugin-install-" + Guid.NewGuid().ToString("N"));
        string source = Path.Combine(root, "sample.user.js");
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(source, Script("1.0.0", "window.value='old';"));
            var store = new PluginStore(Path.Combine(root, "store"));
            await store.InstallAsync(source);
            File.WriteAllText(source, Script("2.0.0", "window.value='new';"));
            string index = Path.Combine(root, "store", "index.json");
            File.Delete(index);
            Directory.CreateDirectory(index);
            Exception? error = await Record.ExceptionAsync(() => store.InstallAsync(source));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Contains("window.value='old'", store.GetStartupRecords()["sample"].Code);
        }
        finally { Directory.Delete(root, true); }
    }

    private static string Script(string version, string code) => $"// ==UserScript==\n// @name Sample\n// @version {version}\n// @match https://game.4399iw2.com/*\n// ==/UserScript==\n{code}";

    private sealed class UpdateHandler(byte[] runtime, string runtimeHash, string daxiaochao, bool corruptDigest = false, bool redirectRuntimeMetadata = false, string? minimumShell = null, string runtimeVersion = "99.0.0") : HttpMessageHandler
    {
        private int _payloadRequests;
        internal int PayloadRequests => Volatile.Read(ref _payloadRequests);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.AbsoluteUri;
            HttpResponseMessage response;
            if (url.EndsWith("jinnangdai.version.json", StringComparison.Ordinal))
            {
                if (redirectRuntimeMetadata)
                {
                    response = new HttpResponseMessage(HttpStatusCode.Redirect);
                    response.Headers.Location = new Uri("https://evil.example/metadata.json");
                }
                else
                {
                    string digest = corruptDigest ? new string('0', 64) : runtimeHash;
                    string metadata = $"{{\"version\":\"{runtimeVersion}\",\"runtime\":{{\"url\":\"https://sh-sgs.net/script/runtime/jinnangdai-{runtimeVersion}.js\",\"sha256\":\"{digest}\",\"bytes\":{runtime.Length}}}}}";
                    if (minimumShell != null) metadata = metadata[..^1] + ",\"minimum\":{\"shell\":\"" + minimumShell + "\"}}";
                    response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(metadata, Encoding.UTF8, "application/json") };
                }
            }
            else if (url.Contains($"jinnangdai-{runtimeVersion}.js", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _payloadRequests);
                response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(runtime) };
            }
            else if (url.EndsWith("daxiaochao.meta.js", StringComparison.Ordinal))
                response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(daxiaochao.Split("window.dxc", 2)[0], Encoding.UTF8) };
            else if (url.EndsWith("daxiaochao.user.js", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _payloadRequests);
                response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(daxiaochao, Encoding.UTF8) };
            }
            else response = new HttpResponseMessage(HttpStatusCode.NotFound);
            return Task.FromResult(response);
        }
    }
}
