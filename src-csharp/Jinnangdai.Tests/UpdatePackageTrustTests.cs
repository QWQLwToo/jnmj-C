using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Updater;
using Xunit;

namespace Jinnangdai.Tests;

public class UpdatePackageTrustTests
{
    [Theory]
    [InlineData("")] [InlineData("sha256:bad")] [InlineData("sha512:123")]
    public async Task MissingOrInvalidDigestNeverStartsDownload(string digest)
    {
        var handler = new ReleaseHandler(digest); using var client = new HttpClient(handler);
        var updater = new OverwriteUpdater(gitHubService: new GitHubUpdateService(client));
        var result = await updater.CheckUpdateAsync(); Assert.True(result.HasUpdate); Assert.Empty(result.Sha256);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.DownloadAndStageUpdateAsync(result.DownloadUrl, result.Sha256));
        Assert.Equal(1, handler.Requests);
    }
    [Fact]
    public async Task GithubDigestReachesShellWithoutChangingItsValue()
    {
        string hash = new('a', 64);
        using var client = new HttpClient(new ReleaseHandler("sha256:" + hash));
        var result = await new OverwriteUpdater(gitHubService: new GitHubUpdateService(client)).CheckUpdateAsync();
        Assert.Equal(hash.ToUpperInvariant(), result.Sha256);
    }
    [Fact]
    public void HashAndUnsignedPublisherFailClosed()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "controlled fixture, not an executable");
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            UpdatePackageTrust.VerifyHash(path, hash);
            Assert.Throws<InvalidDataException>(() => UpdatePackageTrust.VerifyHash(path, new string('0', 64)));
            Assert.Throws<InvalidDataException>(() => UpdatePackageTrust.VerifyHash(path, ""));
            Assert.Throws<InvalidDataException>(() => UpdatePackageTrust.VerifyPublisher(path, path));
        }
        finally { File.Delete(path); }
    }
    [Fact]
    public void ApplyCannotBypassStagingWithArbitraryInstaller()
    {
        Assert.Throws<InvalidOperationException>(() => new OverwriteUpdater().ApplyOverwriteUpdateAndRestart("C:/fixture.exe"));
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ActualDownloadRejectsHashMismatchAndUnsignedPackageAndCleansItsOwnStage(bool correctHash)
    {
        string install = Path.Combine(Path.GetTempPath(), "jnd-trust-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(install); File.WriteAllText(Path.Combine(install,"Jinnangdai.Client.exe"),"unsigned fixture");
        byte[] content = System.Text.Encoding.UTF8.GetBytes("unsigned fixture package");
        using var client = new HttpClient(new BytesHandler(content));
        var updater = new OverwriteUpdater(install, new GitHubUpdateService(client));
        string stage = (string)typeof(OverwriteUpdater).GetField("_stagingDir",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(updater)!;
        Assert.StartsWith(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LocalRoot, stage);
        try
        {
            string hash = correctHash ? Convert.ToHexString(SHA256.HashData(content)) : new string('0',64);
            for(int retry=0;retry<2;retry++)
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => updater.DownloadAndStageUpdateAsync("https://github.com/controlled/setup.exe",hash));
                Assert.Empty(Directory.EnumerateFiles(stage,"*",SearchOption.AllDirectories));
                Assert.Throws<InvalidOperationException>(() => updater.ApplyOverwriteUpdateAndRestart());
            }
        }
        finally { Directory.Delete(install,true); if(Directory.Exists(stage))Directory.Delete(stage,true); }
    }
    [Fact]
    public async Task StageRetirementDeletesOnlyThisSessionAndPreservesHandoff()
    {
        var updater = new OverwriteUpdater();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        string stage = (string)typeof(OverwriteUpdater).GetField("_stagingDir", flags)!.GetValue(updater)!;
        string neighbor = stage + "-other-session";
        Directory.CreateDirectory(stage); Directory.CreateDirectory(neighbor);
        File.WriteAllText(Path.Combine(stage, "owned.partial"), "controlled temporary fixture");
        File.WriteAllText(Path.Combine(neighbor, "keep.txt"), "unrelated controlled fixture");
        try
        {
            typeof(OverwriteUpdater).GetField("_handedOff", flags)!.SetValue(updater, true);
            await ((IClientUpdateBackend)updater).DiscardAsync();
            Assert.True(File.Exists(Path.Combine(stage, "owned.partial")));
            typeof(OverwriteUpdater).GetField("_handedOff", flags)!.SetValue(updater, false);
            await ((IClientUpdateBackend)updater).DiscardAsync();
            Assert.False(Directory.Exists(stage)); Assert.True(File.Exists(Path.Combine(neighbor, "keep.txt")));
            await ((IClientUpdateBackend)updater).DiscardAsync();
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            Directory.Delete(neighbor, true);
        }
    }
    private sealed class BytesHandler(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }
    private sealed class ReleaseHandler(string digest) : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new[] {
                new { tag_name = "v99.0.0", assets = new[] { new { name = "Jinnangdai_Setup_v99.0.0.exe", size = 100,
                    browser_download_url = "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v99.0.0/Jinnangdai_Setup_v99.0.0.exe", digest } } }
            })) });
        }
    }
}
