using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public class AppVersionAndGitHubUpdateTests
{
    [Theory]
    [InlineData("v1.0.0Beta", 1, 0, 0, ReleaseChannel.Beta, 0)]
    [InlineData("V1.0.0Beta2", 1, 0, 0, ReleaseChannel.Beta, 2)]
    [InlineData("1.2.3Dev", 1, 2, 3, ReleaseChannel.Dev, 0)]
    [InlineData("v2.1.0", 2, 1, 0, ReleaseChannel.Stable, 0)]
    [InlineData("26.0.33", 26, 0, 33, ReleaseChannel.Stable, 0)]
    public void AppVersion_Parse_RecognizesChannelsAndNumbers(
        string raw, int expectedMajor, int expectedMinor, int expectedPatch, ReleaseChannel expectedChannel, int expectedPreNum)
    {
        var ver = AppVersion.Parse(raw);
        Assert.Equal(expectedMajor, ver.Major);
        Assert.Equal(expectedMinor, ver.Minor);
        Assert.Equal(expectedPatch, ver.Patch);
        Assert.Equal(expectedChannel, ver.Channel);
        Assert.Equal(expectedPreNum, ver.PreReleaseNumber);
    }

    [Fact]
    public void AppVersion_CompareTo_OrdersCorrectly()
    {
        var dev = AppVersion.Parse("v1.0.0Dev");
        var beta1 = AppVersion.Parse("v1.0.0Beta");
        var beta2 = AppVersion.Parse("v1.0.0Beta2");
        var stable = AppVersion.Parse("v1.0.0");
        var nextDev = AppVersion.Parse("v1.0.1Dev");

        // Dev < Beta1 < Beta2 < Stable
        Assert.True(dev < beta1);
        Assert.True(beta1 < beta2);
        Assert.True(beta2 < stable);
        Assert.True(stable < nextDev);
        Assert.True(nextDev > beta2);
    }

    [Fact]
    public void AppVersion_CanUpdateTo_EnforcesChannelRules()
    {
        var stable = AppVersion.Parse("v1.0.0");
        var beta = AppVersion.Parse("v1.0.0Beta");
        var dev = AppVersion.Parse("v1.0.0Dev");

        var newBeta = AppVersion.Parse("v1.0.1Beta");
        var newStable = AppVersion.Parse("v1.0.1");
        var newDev = AppVersion.Parse("v1.0.1Dev");

        // 1. 稳定版(Stable)：只接收稳定版升级，不自动更新到 Beta 或 Dev
        Assert.True(stable.CanUpdateTo(newStable));
        Assert.False(stable.CanUpdateTo(newBeta));
        Assert.False(stable.CanUpdateTo(newDev));

        // 2. Beta 版：可接收更高的 Beta 或正式稳定版，不接收 Dev
        Assert.True(beta.CanUpdateTo(newBeta));
        Assert.True(beta.CanUpdateTo(newStable));
        Assert.False(beta.CanUpdateTo(newDev));

        // 3. Dev 版：可接收 Dev, Beta, 或 Stable
        Assert.True(dev.CanUpdateTo(newDev));
        Assert.True(dev.CanUpdateTo(newBeta));
        Assert.True(dev.CanUpdateTo(newStable));
    }

    [Fact]
    public async Task GitHubUpdateService_CheckForUpdates_FindsEligibleRelease()
    {
        // 构造模拟 GitHub Releases API 返回数据
        string mockJson = """
        [
          {
            "tag_name": "v1.0.1Beta",
            "name": "v1.0.1Beta",
            "body": "修复快捷扫码与多容器性能优化",
            "prerelease": true,
            "draft": false,
            "assets": [
              {
                "name": "Jinnangdai_Setup_v1.0.1Beta.exe",
                "browser_download_url": "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.1Beta/Jinnangdai_Setup_v1.0.1Beta.exe",
                "size": 12345678
              }
            ]
          },
          {
            "tag_name": "v1.0.0Beta",
            "name": "v1.0.0Beta",
            "body": "初始 Beta 发布",
            "prerelease": true,
            "draft": false,
            "assets": []
          }
        ]
        """;

        var fakeHandler = new MockHttpMessageHandler(mockJson);
        using var client = new HttpClient(fakeHandler);
        var svc = new GitHubUpdateService(client);

        var result = await svc.CheckForUpdatesAsync("v1.0.0Beta");

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.1Beta", result.LatestVersion);
        Assert.Equal("v1.0.1Beta", result.ReleaseTitle);
        Assert.True(result.IsInstaller);
        Assert.Contains("Jinnangdai_Setup_v1.0.1Beta.exe", result.DownloadUrl);
        Assert.Equal(12345678, result.FileSize);
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseContent;
        public MockHttpMessageHandler(string responseContent) => _responseContent = responseContent;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_responseContent, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
