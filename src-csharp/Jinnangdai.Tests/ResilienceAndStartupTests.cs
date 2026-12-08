using System;
using System.IO;
using System.Linq;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class ResilienceAndStartupTests
{
    [Fact]
    public void TestStageBasedScriptDecouplingEliminatesStartupLag()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var injector = new ScriptInjector(baseDir, null, null, true);

        // 1. 测试首屏引导脚本 (用于登录页与初始 WebView2 创建)
        string bootstrapScript = injector.BuildBootstrapScript(1, "guanfu");



        // 首屏引导脚本必须极速轻量 (小于 600 KB，绝不可包含 7.36MB 的巨型运行时)
        Assert.NotEmpty(bootstrapScript);
        Assert.True(bootstrapScript.Length < 600_000, $"首屏脚本过大 ({bootstrapScript.Length} 字符)，将导致启动卡顿！");
        Assert.Contains("统一登录器", bootstrapScript);
        Assert.Contains("request-game-enhancements", bootstrapScript);
        Assert.DoesNotContain("installJinnangdaiUpdateCore", bootstrapScript);

        // 2. 测试游戏主页面专属增强脚本 (在正式进入游戏时按需异步单次注入主 Frame)
        string gameScript = injector.BuildGameEnhancementsScript(1, "guanfu", Enumerable.Empty<PluginMeta>());

        Assert.NotEmpty(gameScript);
        Assert.Contains("installJinnangdaiUpdateCore", gameScript);
        Assert.Contains("__JND_ENHANCEMENTS_APPLIED", gameScript);
        Assert.Contains("__JND_GAME_VIEWPORT_FIT_CONTROLLER", gameScript);
        Assert.Contains("const __jndViewportMode = \"Disabled\";", gameScript);

        string manualGameScript = injector.BuildGameEnhancementsScript(1, "guanfu", Enumerable.Empty<PluginMeta>(), GameViewportMode.Manual);
        Assert.Contains("const __jndViewportMode = \"Manual\";", manualGameScript);
        Assert.Contains("setMode(mode)", injector.BuildGameViewportModeScript(GameViewportMode.SmartMatch));
    }
}
