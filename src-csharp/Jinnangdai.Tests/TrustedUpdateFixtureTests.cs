using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Updater;
using Xunit;

namespace Jinnangdai.Tests;

// Opt-in Windows integration inputs. Copy existing signed binaries only; never
// create/import certificates, execute the fixtures, or call InstallAsync.
public sealed class TrustedUpdateFixtureFactAttribute : FactAttribute
{
    public TrustedUpdateFixtureFactAttribute()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Environment.GetEnvironmentVariable("JND_TEST_TRUSTED_BINARY")) ||
            !File.Exists(Environment.GetEnvironmentVariable("JND_TEST_DIFFERENT_PUBLISHER_BINARY")))
            Skip = "Requires explicit existing trusted embedded-signed binary paths in JND_TEST_TRUSTED_BINARY and JND_TEST_DIFFERENT_PUBLISHER_BINARY. No trust-policy bypass.";
    }
}

public class TrustedUpdateFixtureTests
{
    [TrustedUpdateFixtureFact]
    public async Task ActualSignedDownloadReachesReadyWithRealBytesButNeverInstalls()
    {
        string source = Environment.GetEnvironmentVariable("JND_TEST_TRUSTED_BINARY")!;
        string install = Path.Combine(Path.GetTempPath(), "jnd-signed-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(install);
        File.Copy(source, Path.Combine(install, "Jinnangdai.Client.exe"));
        byte[] bytes = File.ReadAllBytes(source); string hash = Convert.ToHexString(SHA256.HashData(bytes));
        var handler = new FixtureHandler(bytes, hash); using var client = new HttpClient(handler);
        var updater = new OverwriteUpdater(install, new GitHubUpdateService(client));
        var session = new ClientUpdateSession(updater);
        string stage = (string)typeof(OverwriteUpdater).GetField("_stagingDir", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(updater)!;
        var snapshots = new System.Collections.Concurrent.ConcurrentQueue<ClientUpdateSnapshot>();
        session.Changed += () => snapshots.Enqueue(session.Snapshot);
        try
        {
            await session.CheckAsync(0); Assert.Equal("available", session.Snapshot.Phase);
            Assert.Equal(hash, session.Snapshot.Offer!.Sha256);
            long revision = session.Snapshot.Revision;
            var first = session.DownloadAsync(revision);
            var duplicate = session.DownloadAsync(revision);
            await Task.WhenAll(first, duplicate);
            Assert.Equal("ready", session.Snapshot.Phase); Assert.Equal(100, session.Snapshot.Progress);
            Assert.Equal(bytes.LongLength, session.Snapshot.DownloadedBytes);
            Assert.Equal(1, handler.Checks); Assert.Equal(1, handler.Downloads);
            Assert.Contains(snapshots, s => s.Phase == "verifying" && s.DownloadedBytes == bytes.LongLength);
            string staged = Assert.Single(Directory.EnumerateFiles(stage));
            UpdatePackageTrust.VerifyHash(staged, hash);
            UpdatePackageTrust.VerifyPublisher(staged, Path.Combine(install, "Jinnangdai.Client.exe"));
            Assert.DoesNotContain(snapshots, s => s.Phase is "installing" or "handed-off");
            await session.StopAsync(); Assert.Equal("stopped", session.Snapshot.Phase);
        }
        finally
        {
            await session.StopAsync();
            Directory.Delete(install, true); if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    [TrustedUpdateFixtureFact]
    public void DifferentTrustedEmbeddedSignerIsRejectedAndTamperingFailsClosed()
    {
        string source = Environment.GetEnvironmentVariable("JND_TEST_TRUSTED_BINARY")!;
        string other = Environment.GetEnvironmentVariable("JND_TEST_DIFFERENT_PUBLISHER_BINARY")!;
        // Both must pass the production WinVerifyTrust policy before this can
        // count as a publisher mismatch test (not just an unsigned rejection).
        UpdatePackageTrust.VerifyAuthenticode(source); UpdatePackageTrust.VerifyAuthenticode(other);
        var error = Assert.Throws<InvalidDataException>(() => UpdatePackageTrust.VerifyPublisher(other, source));
        Assert.Contains("发布者", error.Message);
        string candidate = Path.Combine(Path.GetTempPath(), "jnd-tamper-fixture-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            File.Copy(source, candidate);
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(candidate)));
            using (var stream = new FileStream(candidate, FileMode.Open, FileAccess.Write))
            { stream.Position = 1024; stream.Write(new byte[64]); }
            Assert.Throws<InvalidDataException>(() => UpdatePackageTrust.VerifyHash(candidate, hash));
            Assert.Throws<InvalidDataException>(() => UpdatePackageTrust.VerifyPublisher(candidate, source));
        }
        finally { File.Delete(candidate); }
    }

    private sealed class FixtureHandler(byte[] bytes, string hash) : HttpMessageHandler
    {
        internal int Checks, Downloads;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            HttpContent content;
            if (request.RequestUri!.Host == "api.github.com")
            {
                Checks++;
                content = new StringContent(JsonSerializer.Serialize(new[] { new { tag_name = "v99.0.0", assets = new[] {
                    new { name = "Jinnangdai_Setup_v99.0.0.exe", size = bytes.Length,
                        browser_download_url = "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v99.0.0/Jinnangdai_Setup_v99.0.0.exe",
                        digest = "sha256:" + hash } } } }));
            }
            else
            {
                Assert.Equal("github.com", request.RequestUri.Host); Downloads++;
                content = new ByteArrayContent(bytes);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
