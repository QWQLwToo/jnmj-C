using System;
using System.Linq;
using System.IO;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Logging;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class UpstreamSyncAndEnhancementTests
{
    [Fact]
    public void ReleasePipelinesBlockEngineeringFilesFromPortableAndInstaller()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "build-csharp.ps1"))) root = Directory.GetParent(root)?.FullName;
        Assert.NotNull(root);
        string build = File.ReadAllText(Path.Combine(root!, "build-csharp.ps1"));
        string installer = File.ReadAllText(Path.Combine(root!, "installer", "setup.iss"));
        Assert.Contains("--write-manifest", build);
        Assert.Contains("--validate-release", build);
        Assert.Contains("-t:Publish", build);
        Assert.Contains("#define MyAppBuildDir \"obj\"", installer);
        Assert.Contains("#include MyAppBuildDir + \"\\release-files.iss\"", installer);
        Assert.DoesNotContain("dist-win-x64\\*", installer);

    }

    [Fact]
    public void TestEntriesManager_UpdatedEntriesAndLandingTrimCss()
    {
        var entry4399 = EntriesManager.GetEntryById("4399");
        Assert.NotNull(entry4399);
        Assert.Equal("https://my.4399.com/yxsgs/", entry4399.EntryUrl);

        var entryBaidu = EntriesManager.GetEntryById("baidu");
        Assert.NotNull(entryBaidu);
        Assert.Equal("https://wan.baidu.com/gamedetail?gameId=19793616", entryBaidu.EntryUrl);
        Assert.True(EntriesManager.MatchesEntry("baidu", new Uri("https://wan.baidu.com/game?gameId=19793616")));
        Assert.False(EntriesManager.MatchesEntry("baidu", new Uri("https://wan.baidu.com/gamedetail?gameId=19793616")));

        var entry360 = EntriesManager.GetEntryById("360");
        Assert.NotNull(entry360);
        Assert.Equal("https://sgsszn.wan.360.cn/game_login.php", entry360.EntryUrl);
        Assert.True(EntriesManager.MatchesEntry("360", new Uri("https://sgsszn.wan.360.cn/game_login.php")));

        string sgsCss = EntriesManager.GetLandingTrimCss("web.sanguosha.com");
        Assert.Contains("sgsBgVideo", sgsCss);
        Assert.Contains(".down-banner", sgsCss);

        string ad4399Css = EntriesManager.GetLandingTrimCss("my.4399.com");
        Assert.Contains(".wg-ad", ad4399Css);

        Assert.True(EntriesManager.WebProviders.Count >= 7);
        Assert.Contains(EntriesManager.WebProviders, p => p.Id == "steam");
        Assert.Contains(EntriesManager.WebProviders, p => p.Id == "qq");
    }

    [Fact]
    public void TestQrCopyHelper_ReasonsAndSteps()
    {
        Assert.Equal("二维码已过期", QrCopyHelper.ResolveReason("QR_EXPIRED"));
        Assert.Equal("手机端已取消登录", QrCopyHelper.ResolveReason("OPPO_QR_CANCELED"));
        Assert.Equal("手机端已取消登录", QrCopyHelper.ResolveReason("LOGIN_CANCELLED"));
        Assert.Equal("手机端已取消登录", QrCopyHelper.ResolveReason("QQ_REJECTED_68"));
        Assert.Equal("账号未实名认证", QrCopyHelper.ResolveReason("VIVO_REAL_NAME_REQUIRED"));
        Assert.Equal("登录环境校验失败", QrCopyHelper.ResolveReason("OPPO_TE_UNAVAILABLE"));
        Assert.Equal("安全验证超时", QrCopyHelper.ResolveReason("OPPO_IDENTIFY_TIMEOUT"));
        Assert.Equal("无法连接 Steam", QrCopyHelper.ResolveReason("NETWORK_ERROR", "steam"));

        var oppoSteps = QrCopyHelper.GetSteps("oppo", "scan");
        Assert.Equal("打开 OPPO 应用商城", oppoSteps.Steps[0]);
        Assert.Equal("“我的账号” - 扫一扫", oppoSteps.Steps[1]);
        Assert.Equal("进入游戏", oppoSteps.Steps[2]);

        var biliSteps = QrCopyHelper.GetSteps("bilibili", "confirm");
        Assert.Equal("用手机 bilibili 扫码", biliSteps.Steps[0]);
        Assert.Equal("请在手机上确认登录", biliSteps.FooterText);
    }

    [Fact]
    public void TestGmRequestHost_SanitizeHeaderValueAndAllowedHosts()
    {
        // 模拟 OPPO 风控头混入的控制字节 (U+0014)
        string dirty = "euler-token" + (char)0x14 + (char)0x14 + "-valid-part\t";
        string sanitized = GmRequestHost.SanitizeHeaderValue(dirty);
        Assert.Equal("euler-token-valid-part\t", sanitized);
        Assert.DoesNotContain((char)0x14, sanitized);

        Assert.True(GmRequestHost.HostAllowed("web-login-api.sanguosha.com"));
        Assert.True(GmRequestHost.HostAllowed("10th-ly-login.sanguosha.com"));
        Assert.True(GmRequestHost.HostAllowed("steamcommunity.com"));
    }

    [Fact]
    public void TestLoginRecorder_RedactUrlAndRecord()
    {
        string raw = "https://web.sanguosha.com/api/login?token=super_secret_token_123&slot=1&app=sgs#frag";
        string redacted = LoginRecorder.RedactUrl(raw);
        Assert.Equal("https://web.sanguosha.com", redacted);
        Assert.DoesNotContain("super_secret_token_123", redacted);

        LoginRecorder.Record("req_test_1", "POST", raw, 200, new[] { "Authorization: Bearer xyz", "Content-Type: application/json" });
        var evidence = LoginRecorder.TakeEvidence();
        Assert.NotEmpty(evidence);
        var last = evidence.Single(item => item.ReqId == LoginRecorder.CorrelationId("req_test_1"));
        Assert.Equal("POST", last.Method);
        Assert.Contains("authorization", last.RequestHeaders);
        Assert.Equal(200, last.Status);
    }
}
