using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Services;
using Jinnangdai.Common.Models;
using Jinnangdai.Shell.Updater;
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

    [Theory]
    [InlineData("v1.0.5.1", 1)]
    [InlineData("v1.0.5.1Beta2", 1)]
    public void AppVersion_Parse_PreservesRevision(string raw, int revision)
    {
        var parsed = AppVersion.Parse(raw);
        Assert.Equal(revision, parsed.Revision);
        Assert.Equal(raw, parsed.ToString());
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

    [Theory]
    [InlineData("v1.0.5.1", "v1.0.5.0", 1)]
    [InlineData("v1.0.5.0", "v1.0.5", 0)]
    [InlineData("v1.0.5.01", "v1.0.5.1", 0)]
    public void AppVersion_RevisionComparisonIsConsistentWithEquality(string left, string right, int sign)
    {
        var first = AppVersion.Parse(left);
        var second = AppVersion.Parse(right);
        Assert.Equal(sign, Math.Sign(first.CompareTo(second)));
        Assert.Equal(sign == 0, first.Equals(second));
    }

    [Fact]
    public void AppVersion_RevisionAndPrereleaseOrderAreStable()
    {
        Assert.True(AppVersion.Parse("v1.0.5.1Beta") > AppVersion.Parse("v1.0.5.0"));
        Assert.Equal(AppVersion.Parse("v1.0.5.0"), AppVersion.Parse("v1.0.5"));
        Assert.Equal(0, AppVersion.Parse("v1.0.5.0").CompareTo(AppVersion.Parse("v1.0.5")));
    }

    [Fact]
    public void Win7UpdateSelectionRequiresTheDedicatedWin7Installer()
    {
        using var release = JsonDocument.Parse("""
        {"assets":[
          {"name":"Jinnangdai_Setup_v1.0.6.exe","browser_download_url":"https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.6/Jinnangdai_Setup_v1.0.6.exe","size":100},
          {"name":"Jinnangdai_Win7_Setup_v1.0.6.exe","browser_download_url":"https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.6/Jinnangdai_Win7_Setup_v1.0.6.exe","size":100}
        ]}
        """);
        Assert.True(GitHubUpdateService.TrySelectAsset(release.RootElement, AppVersion.Parse("v1.0.6"), out var asset, out bool installer, windows7: true));
        Assert.Equal("Jinnangdai_Win7_Setup_v1.0.6.exe", asset.GetProperty("name").GetString());
        Assert.True(installer);
        Assert.Equal("Jinnangdai_Win7_Setup_v1.0.6.exe", GitHubUpdateService.GetRequiredAssetName(AppVersion.Parse("v1.0.6"), true));
    }

    [Fact]
    public void Win7UpdateSelectionDoesNotFallbackToTheUnsupportedModernPackage()
    {
        using var release = JsonDocument.Parse("""
        {"assets":[{"name":"Jinnangdai_Setup_v1.0.6.exe","browser_download_url":"https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.6/Jinnangdai_Setup_v1.0.6.exe","size":100}]}
        """);
        Assert.False(GitHubUpdateService.TrySelectAsset(release.RootElement, AppVersion.Parse("v1.0.6"), out _, out _, windows7: true));
    }

    [Fact]
    public void ModernUpdateSelectionDoesNotChooseTheWin7Package()
    {
        using var release = JsonDocument.Parse("""
        {"assets":[{"name":"Jinnangdai_Win7_Setup_v1.0.6.exe","browser_download_url":"https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.6/Jinnangdai_Win7_Setup_v1.0.6.exe","size":100}]}
        """);
        Assert.False(GitHubUpdateService.TrySelectAsset(release.RootElement, AppVersion.Parse("v1.0.6"), out _, out _, windows7: false));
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
        Assert.True(stable.CanUpdateTo(newStable, ReleaseChannel.Stable));
        Assert.False(stable.CanUpdateTo(newBeta, ReleaseChannel.Stable));
        Assert.False(stable.CanUpdateTo(newDev, ReleaseChannel.Stable));
        Assert.True(stable.CanUpdateTo(newBeta, ReleaseChannel.Beta));

        // 2. Beta 渠道只接收更高的 Beta。
        Assert.True(beta.CanUpdateTo(newBeta, ReleaseChannel.Beta));
        Assert.False(beta.CanUpdateTo(newStable, ReleaseChannel.Beta));
        Assert.False(beta.CanUpdateTo(newDev, ReleaseChannel.Beta));

        // 3. Dev 渠道只接收更高的 Dev。
        Assert.True(dev.CanUpdateTo(newDev, ReleaseChannel.Dev));
        Assert.False(dev.CanUpdateTo(newBeta, ReleaseChannel.Dev));
        Assert.False(dev.CanUpdateTo(newStable, ReleaseChannel.Dev));
    }

    [Theory]
    [InlineData("release v1.0.1")]
    [InlineData("v1.0.1 trailing-text")]
    [InlineData("v1.0.x")]
    public void AppVersion_TryParse_RejectsNonCanonicalVersionTags(string raw)
    {
        Assert.False(AppVersion.TryParse(raw, out _));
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

        var result = await svc.CheckForUpdatesAsync("v1.0.0Beta", ClientUpdateChannel.Beta);

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.1Beta", result.LatestVersion);
        Assert.Equal("v1.0.1Beta", result.ReleaseTitle);
        Assert.True(result.IsInstaller);
        Assert.Contains("Jinnangdai_Setup_v1.0.1Beta.exe", result.DownloadUrl);
        Assert.Equal(12345678, result.FileSize);
    }

    [Fact]
    public async Task GitHubUpdateService_CheckForUpdates_BetaChannelOnlyOffersBetaAndPrefersInstaller()
    {
        string mockJson = """
        [
          {
            "tag_name": "v1.0.3",
            "name": "v1.0.3",
            "prerelease": false,
            "draft": false,
            "assets": []
          },
          {
            "tag_name": "v1.0.2Beta",
            "name": "v1.0.2Beta",
            "prerelease": true,
            "draft": false,
            "assets": [
              {
                "name": "Jinnangdai_Portable_v1.0.2Beta.zip",
                "browser_download_url": "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.2Beta/Jinnangdai_Portable_v1.0.2Beta.zip",
                "size": 23456789
              },
              {
                "name": "Jinnangdai_Setup_v1.0.2Beta.exe",
                "browser_download_url": "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.2Beta/Jinnangdai_Setup_v1.0.2Beta.exe",
                "size": 12345678
              }
            ]
          },
          {
            "tag_name": "v1.0.0Beta",
            "name": "v1.0.0Beta",
            "prerelease": false,
            "draft": false,
            "assets": []
          }
        ]
        """;

        using var client = new HttpClient(new MockHttpMessageHandler(mockJson));
        var svc = new GitHubUpdateService(client);

        var result = await svc.CheckForUpdatesAsync("v1.0.0Beta", ClientUpdateChannel.Beta);

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.2Beta", result.LatestVersion);
        Assert.True(result.IsPreRelease);
        Assert.True(result.IsInstaller);
        Assert.Equal("Jinnangdai_Setup_v1.0.2Beta.exe", result.AssetName);
        Assert.Contains("Jinnangdai_Setup_v1.0.2Beta.exe", result.DownloadUrl);
    }

    [Fact]
    public async Task GitHubUpdateService_CheckForUpdates_DoesNotOfferSameVersionOrPreviewToStable()
    {
        string mockJson = """
        [
          {
            "tag_name": "v1.0.2Beta",
            "name": "v1.0.2Beta",
            "prerelease": true,
            "draft": false,
            "assets": []
          },
          {
            "tag_name": "v1.0.1",
            "name": "v1.0.1",
            "prerelease": false,
            "draft": false,
            "assets": []
          }
        ]
        """;

        using var client = new HttpClient(new MockHttpMessageHandler(mockJson));
        var svc = new GitHubUpdateService(client);

        var result = await svc.CheckForUpdatesAsync("v1.0.1", ClientUpdateChannel.Stable);

        Assert.False(result.HasUpdate);
        Assert.Equal("v1.0.1", result.LatestVersion);
        Assert.Empty(result.DownloadUrl);
    }

    [Fact]
    public async Task GitHubUpdateService_CheckForUpdates_DevChannelOnlyOffersDevTags()
    {
        string mockJson = """
        [
          { "tag_name": "v1.0.5", "name": "v1.0.5", "draft": false, "assets": [] },
          { "tag_name": "v1.0.4Beta", "name": "v1.0.4Beta", "draft": false, "assets": [] },
          {
            "tag_name": "v1.0.3Dev",
            "name": "v1.0.3Dev",
            "draft": false,
            "assets": [
              {
                "name": "Jinnangdai_Setup_v1.0.3Dev.exe",
                "browser_download_url": "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.3Dev/Jinnangdai_Setup_v1.0.3Dev.exe",
                "size": 100
              }
            ]
          }
        ]
        """;

        using var client = new HttpClient(new MockHttpMessageHandler(mockJson));
        var svc = new GitHubUpdateService(client);

        var result = await svc.CheckForUpdatesAsync("v1.0.1", ClientUpdateChannel.Dev);

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.3Dev", result.LatestVersion);
        Assert.True(result.IsPreRelease);
        Assert.Contains("Jinnangdai_Setup_v1.0.3Dev.exe", result.DownloadUrl);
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

public class UpdateChannelRegressionTests
{
    [Theory]
    [InlineData(ClientUpdateChannel.Stable, "v1.0.20")]
    [InlineData(ClientUpdateChannel.Beta, "v1.0.12Beta")]
    [InlineData(ClientUpdateChannel.Dev, "v1.0.11Dev")]
    public async Task SelectedChannelFindsItsHighestVersionRegardlessOfReleaseOrder(ClientUpdateChannel channel, string expected)
    {
        using var client = Client(Release("v1.0.9Beta"), Release("v1.0.11Dev"), Release("v1.0.12Beta"),
            Release("v1.0.20"), Release("v1.0.10"), Release("v1.0.9Dev"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1", channel);

        Assert.True(result.HasUpdate);
        Assert.Equal(expected, result.LatestVersion);
        Assert.Null(result.ErrorMessage);
    }

    [Theory]
    [InlineData("v1.0.2Beta", ClientUpdateChannel.Beta, "v1.0.3")]
    [InlineData("v1.0.2Beta", ClientUpdateChannel.Beta, "v1.0.3Dev")]
    [InlineData("v1.0.2Dev", ClientUpdateChannel.Dev, "v1.0.3Beta")]
    [InlineData("v1.0.2Dev", ClientUpdateChannel.Dev, "v1.0.3")]
    [InlineData("v1.0.2", ClientUpdateChannel.Stable, "v1.0.3Beta")]
    [InlineData("v1.0.2", ClientUpdateChannel.Stable, "v1.0.3Dev")]
    public async Task EachChannelRejectsOtherChannels(string current, ClientUpdateChannel channel, string offered)
    {
        using var client = Client(Release(offered));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync(current, channel);

        Assert.False(result.HasUpdate);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task UnspecifiedChannelDefaultsToStableEvenWhenCurrentBuildIsBeta()
    {
        using var client = Client(Release("v1.0.2"), Release("v1.0.3Beta"), Release("v1.0.4Dev"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1Beta");

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.2", result.LatestVersion);
    }

    [Theory]
    [InlineData("v1.0.2Beta", ClientUpdateChannel.Beta, "v1.0.2Beta")]
    [InlineData("v1.0.2Dev", ClientUpdateChannel.Dev, "v1.0.1Dev")]
    [InlineData("v1.0.3Dev", ClientUpdateChannel.Stable, "v1.0.2")]
    [InlineData("v1.0.2", ClientUpdateChannel.Beta, "v1.0.2Beta")]
    public async Task SameVersionsAndDowngradesAreNeverOffered(string current, ClientUpdateChannel channel, string offered)
    {
        using var client = Client(Release(offered));
        Assert.False((await new GitHubUpdateService(client).CheckForUpdatesAsync(current, channel)).HasUpdate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("v1.0.9rc1")]
    [InlineData("v1.0.9Beta-extra")]
    [InlineData("v2147483648.0.9")]
    public void InvalidVersionsDoNotFallBackToConfiguredVersion(string? input)
    {
        Assert.False(AppVersion.TryParse(input, out _));
    }

    [Theory]
    [InlineData("v1.0.9", "v1.0.10")]
    [InlineData("v1.0.2Beta2", "v1.0.2Beta10")]
    [InlineData("v1.0.2Dev", "v1.0.2Dev1")]
    public void VersionPartsCompareNumerically(string older, string newer)
    {
        Assert.True(AppVersion.Parse(newer) > AppVersion.Parse(older));
    }

    [Fact]
    public async Task DraftsBadTagsAndStableTagsMarkedAsPrereleaseAreSkipped()
    {
        using var client = Client(Release("v1.0.10", draft: true), Release("v1.0.9rc1"),
            Release("", title: "v1.0.8"), Release("v1.0.7", prerelease: true), Release("v1.0.2"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1");

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.2", result.LatestVersion);
    }

    [Fact]
    public async Task TagDefinesPreviewChannelEvenWhenGithubPrereleaseFlagIsFalse()
    {
        using var client = Client(Release("v1.0.2Beta", prerelease: false, title: "v1.0.99"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1Beta", ClientUpdateChannel.Beta);

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.2Beta", result.LatestVersion);
        Assert.True(result.IsPreRelease);
    }

    [Fact]
    public async Task ReleasesWithoutPackagesDoNotMaskAnOlderUsableUpdate()
    {
        using var client = Client(Release("v1.0.3", includePackage: false), Release("v1.0.2"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1");

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.2", result.LatestVersion);
    }

    [Theory]
    [InlineData("dotnet-runtime.exe", null, 100)]
    [InlineData("Jinnangdai_Setup_v1.0.9.exe", null, 100)]
    [InlineData("Jinnangdai_Setup_v1.0.2.exe", "https://example.com/setup.exe", 100)]
    [InlineData("Jinnangdai_Setup_v1.0.2.exe", null, 0)]
    public async Task InvalidPackagesReturnAnActionableError(string name, string? url, long size)
    {
        using var client = Client(Release("v1.0.2", assetName: name, downloadUrl: url, size: size));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1");

        Assert.False(result.HasUpdate);
        Assert.Empty(result.DownloadUrl);
        Assert.Contains("安装包", result.ErrorMessage);
    }

    [Fact]
    public async Task PortablePackageIsUsedWhenInstallerIsAbsent()
    {
        using var client = Client(Release("v1.0.2", assetName: "Jinnangdai_Portable_v1.0.2.zip"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1");

        Assert.True(result.HasUpdate);
        Assert.False(result.IsInstaller);
        Assert.Equal("Jinnangdai_Portable_v1.0.2.zip", result.AssetName);
    }

    [Theory]
    [InlineData("v1.0.2", ClientUpdateChannel.Stable, "锦囊妙计_Setup_v1.0.2.exe", true)]
    [InlineData("v1.0.2", ClientUpdateChannel.Stable, "锦囊妙计_免安装_v1.0.2.zip", false)]
    [InlineData("v1.0.2Beta", ClientUpdateChannel.Beta, "锦囊妙计_Setup_v1.0.2Beta.exe", true)]
    [InlineData("v1.0.2Dev", ClientUpdateChannel.Dev, "锦囊妙计_免安装_v1.0.2Dev.zip", false)]
    public async Task ProductNamedPackagesAreRecognizedInEachChannel(string tag, ClientUpdateChannel channel, string name, bool installer)
    {
        using var client = Client(Release(tag, assetName: name,
            downloadUrl: $"https://github.com/Clarrycy/jinnangmiaoji/releases/download/{tag}/{Uri.EscapeDataString(name)}"));
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1", channel);
        Assert.True(result.HasUpdate);
        Assert.Equal(name, result.AssetName);
        Assert.Equal(installer, result.IsInstaller);
    }

    [Theory]
    [InlineData("锦囊妙计_免安装_v1.0.2.zip", "Jinnangdai_Setup_v1.0.2.exe", "Jinnangdai_Setup_v1.0.2.exe")]
    [InlineData("Jinnangdai_Setup_v1.0.2.exe", "锦囊妙计_Setup_v1.0.2.exe", "Jinnangdai_Setup_v1.0.2.exe")]
    [InlineData("锦囊妙计_Setup_v1.0.2.exe", "Jinnangdai_Setup_v1.0.2.exe", "Jinnangdai_Setup_v1.0.2.exe")]
    [InlineData("Jinnangdai_Portable_v1.0.2.zip", "锦囊妙计_免安装_v1.0.2.zip", "Jinnangdai_Portable_v1.0.2.zip")]
    [InlineData("锦囊妙计_免安装_v1.0.2.zip", "Jinnangdai_Portable_v1.0.2.zip", "Jinnangdai_Portable_v1.0.2.zip")]
    [InlineData("Jinnangdai_Portable_v1.0.2.zip", "锦囊妙计_Setup_v1.0.2.exe", "锦囊妙计_Setup_v1.0.2.exe")]
    public async Task InstallerPriorityAndEnglishNamePriorityAreIndependentOfAttachmentOrder(string first, string second, string expected)
    {
        var release = new
        {
            tag_name = "v1.0.2",
            assets = new[] { first, second }.Select(name => new
            {
                name,
                browser_download_url = "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.2/" + Uri.EscapeDataString(name),
                size = 100
            }).ToArray()
        };
        using var client = Client(release);
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1");
        Assert.True(result.HasUpdate);
        Assert.Equal(expected, result.AssetName);
    }

    [Fact]
    public async Task LaterPagesAreSearchedAndDoNotDependOnPublicationOrder()
    {
        var handler = new PageHandler((request, index) =>
        {
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            Assert.Contains($"page={index}", request.RequestUri.Query);
            var response = JsonResponse(index == 1 ? new[] { Release("v1.0.99Beta") } : new[] { Release("v1.0.2") });
            if (index == 1) response.Headers.Add("Link", "<https://api.github.com/repos/Clarrycy/jinnangmiaoji/releases?page=2>; rel=\"next\"");
            return response;
        });
        using var client = new HttpClient(handler);
        var result = await new GitHubUpdateService(client).CheckForUpdatesAsync("v1.0.1");

        Assert.True(result.HasUpdate);
        Assert.Equal("v1.0.2", result.LatestVersion);
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task ShellUpdaterPreservesGithubErrorsWithoutConsultingLegacyCdn()
    {
        var handler = new PageHandler((request, _) =>
        {
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        using var client = new HttpClient(handler);
        var updater = new OverwriteUpdater(gitHubService: new GitHubUpdateService(client));
        var result = await updater.CheckUpdateAsync(ClientUpdateChannel.Beta);

        Assert.False(result.HasUpdate);
        Assert.NotEmpty(result.ErrorMessage!);
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task ShellUpdaterUsesSelectedPreviewChannel()
    {
        using var client = Client(Release("v2.0.0"), Release("v2.0.0Beta"), Release("v2.0.0Dev"));
        var updater = new OverwriteUpdater(gitHubService: new GitHubUpdateService(client));
        var result = await updater.CheckUpdateAsync(ClientUpdateChannel.Dev);

        Assert.True(result.HasUpdate);
        Assert.Equal("v2.0.0Dev", result.LatestVersion);
        Assert.True(result.IsInstaller);
    }

    private static object Release(string tag, bool draft = false, bool prerelease = false, bool includePackage = true,
        string? assetName = null, string? downloadUrl = null, long size = 100, string? title = null)
    {
        assetName ??= $"Jinnangdai_Setup_{tag}.exe";
        return new
        {
            tag_name = tag,
            name = title ?? tag,
            draft,
            prerelease,
            assets = includePackage ? new[] { new
            {
                name = assetName,
                browser_download_url = downloadUrl ?? $"https://github.com/Clarrycy/jinnangmiaoji/releases/download/{tag}/{assetName}",
                size
            } } : Array.Empty<object>()
        };
    }

    private static HttpClient Client(params object[] releases) => new(new PageHandler((_, _) => JsonResponse(releases)));

    private static HttpResponseMessage JsonResponse(object[] releases) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(releases), Encoding.UTF8, "application/json")
    };

    private sealed class PageHandler(Func<HttpRequestMessage, int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request, ++Requests));
        }
    }
}
