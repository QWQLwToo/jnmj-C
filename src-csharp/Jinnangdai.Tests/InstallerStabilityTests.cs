using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Common.Runtime;
using Jinnangdai.SetupHost;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class InstallerStabilityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-setup-tests-" + Guid.NewGuid().ToString("N"));
    public InstallerStabilityTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, recursive: true);
    private string FilePath(string relative) => Path.Combine(_root, relative);

    [Fact]
    public void SdkAndLoaderFilesDoNotCountAsBundledBrowser()
    {
        File.WriteAllText(FilePath("Microsoft.Web.WebView2.Core.dll"), "SDK");
        File.WriteAllText(FilePath("WebView2Loader.dll"), "loader");
        File.WriteAllText(FilePath("release-manifest.json"), "{\"Schema\":1,\"Files\":[]}");
        Assert.Null(WebViewRuntimeSelection.ResolvePackagedFolder(_root));
    }

    private void Bundle(bool x64 = true, bool includeResources = true)
    {
        Directory.CreateDirectory(FilePath("browser"));
        var executable = new byte[128];
        executable[0] = 0x4d; executable[1] = 0x5a; executable[0x3c] = 64;
        executable[64] = 0x50; executable[65] = 0x45;
        executable[68] = x64 ? (byte)0x64 : (byte)0x4c;
        executable[69] = x64 ? (byte)0x86 : (byte)0x01;
        File.WriteAllBytes(FilePath("browser/msedgewebview2.exe"), executable);
        File.WriteAllText(FilePath("browser/icudtl.dat"), "icu");
        File.WriteAllText(FilePath("browser/v8_context_snapshot.bin"), "snapshot");
        if (includeResources) File.WriteAllText(FilePath("browser/resources.pak"), "resources");
        var files = Directory.GetFiles(FilePath("browser")).Select(p => new
        { Path = Path.GetRelativePath(_root, p).Replace('\\', '/'), Bytes = new FileInfo(p).Length, Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))) });
        File.WriteAllText(FilePath("release-manifest.json"), JsonSerializer.Serialize(new { Schema = 1, WebView2RuntimeFolder = "browser", Files = files }));
    }

    [Fact]
    public void DeclaredCompleteX64BundleIsSelectedBySharedResolver()
    {
        Bundle();
        Assert.Equal(FilePath("browser"), WebViewRuntimeSelection.ResolvePackagedFolder(_root));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void IncompleteOrWrongArchitectureBundleIsNotAccepted(bool x64, bool resources)
    {
        Bundle(x64, resources);
        Assert.Throws<InvalidDataException>(() => WebViewRuntimeSelection.ResolvePackagedFolder(_root));
    }

    [Fact]
    public void ChangedBundledFilesFailBeforeNativeLoading()
    {
        Bundle();
        File.AppendAllText(FilePath("browser/icudtl.dat"), "changed");
        Assert.Throws<InvalidDataException>(() => WebViewRuntimeSelection.ResolvePackagedFolder(_root));
    }

    [Theory]
    [InlineData("../outside.bin")]
    [InlineData("C:/outside.bin")]
    [InlineData("browser/../outside.bin")]
    [InlineData("browser//file.bin")]
    [InlineData("browser/file.bin:stream")]
    public void MaintenanceRejectsUnsafePaths(string path) =>
        Assert.Throws<InvalidDataException>(() => WebViewRuntimeSelection.SafeChild(_root, path));

    [Fact]
    public void LegacyRetirementPreservesUnknownFilesAndIsRepeatable()
    {
        string asset = FilePath("client/Views/old.xbf");
        Directory.CreateDirectory(Path.GetDirectoryName(asset)!);
        File.WriteAllText(asset, "known resource");
        File.WriteAllText(FilePath("client/user.bin"), "user data");
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(asset)));
        File.WriteAllText(FilePath("maintenance.json"), JsonSerializer.Serialize(new { Schema = 1, RetiredFiles = new Dictionary<string, string> { ["Views/old.xbf"] = hash } }));
        Assert.Equal(1, InstallerMaintenance.RetireLegacyAssets(FilePath("client"), FilePath("maintenance.json"), FilePath("backups")));
        Assert.False(File.Exists(asset));
        Assert.Equal("user data", File.ReadAllText(FilePath("client/user.bin")));
        Assert.Single(Directory.GetFiles(FilePath("backups"), "old.xbf", SearchOption.AllDirectories));
        Assert.Equal(0, InstallerMaintenance.RetireLegacyAssets(FilePath("client"), FilePath("maintenance.json"), FilePath("backups")));
    }

    [Fact]
    public void ChangedResourceBlocksBeforeAnyLegacyResourceMoves()
    {
        Directory.CreateDirectory(FilePath("client"));
        File.WriteAllText(FilePath("client/a.xbf"), "a");
        File.WriteAllText(FilePath("client/b.xbf"), "changed");
        var entries = new Dictionary<string, string> { ["a.xbf"] = Convert.ToHexString(SHA256.HashData("a"u8)), ["b.xbf"] = new('0', 64) };
        File.WriteAllText(FilePath("maintenance.json"), JsonSerializer.Serialize(new { Schema = 1, RetiredFiles = entries }));
        Assert.Throws<InvalidDataException>(() => InstallerMaintenance.RetireLegacyAssets(FilePath("client"), FilePath("maintenance.json"), FilePath("backups")));
        Assert.True(File.Exists(FilePath("client/a.xbf")));
        Assert.False(Directory.Exists(FilePath("backups")));
    }

    [Fact]
    public void CancelledMaintenanceDoesNotMoveResources()
    {
        File.WriteAllText(FilePath("maintenance.json"), "{\"Schema\":1,\"RetiredFiles\":{\"a.xbf\":\"" + new string('0', 64) + "\"}}");
        Assert.Throws<OperationCanceledException>(() => InstallerMaintenance.RetireLegacyAssets(_root, FilePath("maintenance.json"), FilePath("backups"), new CancellationToken(true)));
    }

    [Theory]
    [InlineData(0, "ok")]
    [InlineData(3010, "restart")]
    [InlineData(1641, "restart")]
    [InlineData(1602, "cancel")]
    [InlineData(1223, "cancel")]
    [InlineData(1618, "busy")]
    [InlineData(1603, "error")]
    [InlineData(unchecked((int)0x800704c7), "cancel")]
    [InlineData(unchecked((int)0x80070642), "cancel")]
    [InlineData(unchecked((int)0x80070652), "busy")]
    [InlineData(unchecked((int)0x80070643), "error")]
    public void DependencyInstallerExitCodesHaveDistinctOutcomes(int code, string expected) =>
        Assert.Equal(expected, InstallerMaintenance.DependencyExitStatus(code));

    [Fact]
    public void ProcessOwnershipDoesNotMatchSiblingInstallations()
    {
        Assert.True(InstallerMaintenance.OwnsExecutable(FilePath("app"), FilePath("app/Jinnangdai.exe")));
        Assert.False(InstallerMaintenance.OwnsExecutable(FilePath("app"), FilePath("app-other/Jinnangdai.exe")));
        Assert.False(InstallerMaintenance.OwnsExecutable(FilePath("app"), FilePath("app/other.exe")));
    }

    [Fact]
    public void ResultValuesCannotInjectAnotherIniStatus()
    {
        SetupOperations.WriteResult(FilePath("result.ini"), new Dictionary<string, string> { ["status"] = "error", ["message"] = "bad\r\nstatus=ok" });
        Assert.Contains("message=bad  status=ok", File.ReadAllText(FilePath("result.ini")));
        Assert.Single(File.ReadAllLines(FilePath("result.ini")), p => p.StartsWith("status="));
    }

    [Fact]
    public void InvalidDownloadHashPreventsExecutingAnyInstaller()
    {
        File.WriteAllBytes(FilePath("download.exe"), new byte[2048]);
        Assert.Throws<InvalidDataException>(() => SetupOperations.VerifyMicrosoftInstaller(FilePath("download.exe"), new string('0', 128)));
    }

    [Theory]
    [InlineData("CN=.NET, O=Microsoft Corporation, L=Redmond, S=Washington, C=US", true)]
    [InlineData("CN=Microsoft Corporation, O=Microsoft Corporation, C=US", true)]
    [InlineData("CN=Microsoft Corporation, O=Other Corporation", false)]
    [InlineData("CN=.NET, O=Microsoft Corporation Example", false)]
    [InlineData("CN=Microsoft Corporation", false)]
    [InlineData("CN=\"Example, O=Microsoft Corporation\", O=Other Corporation", false)]
    [InlineData("CN=.NET, O=Microsoft Corporation, O=Other Corporation", false)]
    public void MicrosoftPublisherUsesCertificateOrganizationInsteadOfProductName(string subject, bool expected) =>
        Assert.Equal(expected, SetupOperations.HasMicrosoftPublisher(new X500DistinguishedName(subject)));

    [Fact]
    public async Task CompletedDownloadIsAtomicAndReportsBytes()
    {
        await using var server = new TestServer(async (stream, token) =>
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 7\r\nConnection: close\r\n\r\npayload"u8.ToArray(), token));
        long count = 0;
        await SetupOperations.DownloadInstallerAsync(server.Url, FilePath("download.exe"), (received, _) => count = received, allowLoopbackForTests: true);
        Assert.Equal(7, count);
        Assert.Equal("payload", File.ReadAllText(FilePath("download.exe")));
        Assert.False(File.Exists(FilePath("download.exe.partial")));
    }

    [Fact]
    public async Task InactiveDownloadTimesOutAndRemovesPartialFile()
    {
        await using var server = new TestServer(async (stream, token) =>
        {
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\na"u8.ToArray(), token);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        });
        await Assert.ThrowsAsync<TimeoutException>(() => SetupOperations.DownloadInstallerAsync(server.Url, FilePath("download.exe"), (_, _) => { },
            inactivityTimeout: TimeSpan.FromMilliseconds(300), allowLoopbackForTests: true));
        Assert.False(File.Exists(FilePath("download.exe")));
        Assert.False(File.Exists(FilePath("download.exe.partial")));
    }

    [Fact]
    public async Task CancellingDownloadRetainsPreviousCompleteFile()
    {
        File.WriteAllText(FilePath("download.exe"), "previous");
        using var cancellation = new CancellationTokenSource();
        await using var server = new TestServer(async (stream, token) =>
        {
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\na"u8.ToArray(), token);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SetupOperations.DownloadInstallerAsync(server.Url, FilePath("download.exe"),
            (received, _) => { if (received > 0) cancellation.Cancel(); }, cancellationToken: cancellation.Token, allowLoopbackForTests: true));
        Assert.Equal("previous", File.ReadAllText(FilePath("download.exe")));
        Assert.False(File.Exists(FilePath("download.exe.partial")));
    }

    [Fact]
    public async Task DownloaderRejectsUntrustedUrlsBeforeMakingRequests()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => SetupOperations.DownloadInstallerAsync(new Uri("http://127.0.0.1:1/installer"), FilePath("download.exe"), (_, _) => { }));
    }

    [Fact]
    public async Task DownloadTotalDeadlineDoesNotLeavePartialFiles()
    {
        await using var server = new TestServer(async (stream, token) =>
        {
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\na"u8.ToArray(), token);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SetupOperations.DownloadInstallerAsync(server.Url, FilePath("download.exe"), (_, _) => { },
            totalTimeout: TimeSpan.FromMilliseconds(300), allowLoopbackForTests: true));
        Assert.False(File.Exists(FilePath("download.exe.partial")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcessWatchdogOnlyTerminatesWorkersWhenRequested(bool terminate)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "/d", "/c", "ping -n 30 127.0.0.1 >nul" } })!;
        try
        {
            Assert.Null(await SetupOperations.WaitForProcessAsync(process, TimeSpan.FromMilliseconds(150), terminate));
            Assert.Equal(terminate, process.HasExited);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }

    private sealed class TestServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Task _work;
        public Uri Url { get; }
        public TestServer(Func<NetworkStream, CancellationToken, Task> respond)
        {
            _listener.Start();
            Url = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/installer");
            _work = Task.Run(async () =>
            {
                using var client = await _listener.AcceptTcpClientAsync(_cancellation.Token);
                await using var stream = client.GetStream();
                var buffer = new byte[4096];
                await stream.ReadAsync(buffer, _cancellation.Token);
                await respond(stream, _cancellation.Token);
            });
        }
        public async ValueTask DisposeAsync()
        {
            _cancellation.Cancel();
            try { await _work; } catch (OperationCanceledException) { } catch (IOException) { }
            finally { _listener.Stop(); _cancellation.Dispose(); }
        }
    }
}
