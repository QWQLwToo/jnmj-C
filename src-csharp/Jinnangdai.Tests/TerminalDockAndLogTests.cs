using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Presentation;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class TerminalDockAndLogTests
{
    [Theory]
    [InlineData(1, 260)]
    [InlineData(1.5, 390)]
    [InlineData(2, 520)]
    public void DockUsesOwnerWidthAndCurrentMonitorScale(double scale, int height)
    {
        var owner = new DockRectangle(-1800, 100, 900, 600);
        var placed = TerminalDockPlacement.Below(owner, new(-1920, 0, 1920, 1440), scale);
        Assert.Equal(new DockRectangle(-1800, 700, 900, height), placed);
        Assert.Equal(new DockRectangle(-1800, 100, 900, 600), owner);
    }

    [Fact]
    public void LimitedSpaceReducesDockAndInsufficientSpaceNeverChangesOwner()
    {
        var owner = new DockRectangle(100, 100, 900, 720);
        Assert.Equal(new DockRectangle(100, 820, 900, 180), TerminalDockPlacement.Below(owner, new(0, 0, 1920, 1000), 1));
        Assert.Null(TerminalDockPlacement.Below(owner, new(0, 0, 1920, 939), 1));
        Assert.Null(TerminalDockPlacement.Below(new(0, 0, 1920, 1080), new(0, 0, 1920, 1080), 1));
        Assert.Null(TerminalDockPlacement.Below(new(-10, 100, 900, 600), new(0, 0, 1920, 1080), 1));
        Assert.Null(TerminalDockPlacement.Below(owner, new(0, 0, 1920, 1080), double.NaN));
        Assert.Equal(new DockRectangle(100, 100, 900, 720), owner);
    }

    [Fact]
    public void PerformancePresentationUsesActualCountsAndMemoryWithoutInventingCpuPercent()
    {
        var output = Entry("performance", System.Text.Json.JsonSerializer.Serialize(new PerformanceSample(30000, 4, 8, 512 * 1048576L, 900 * 1048576L, 123, 100, 2, 1)));
        string message = RuntimeLogPresentation.Message(output, false);
        Assert.Contains("4 个卡槽", message); Assert.Contains("8 个进程", message); Assert.Contains("512", message);
        Assert.Contains("私有内存 900", message);
        Assert.Contains("恢复 2", message); Assert.Contains("异常 1", message); Assert.DoesNotContain("%", message);
        Assert.Equal(output.Message, RuntimeLogPresentation.Message(output, true));
        Assert.Contains("未完成", RuntimeLogPresentation.Message(Entry("performance", "partial"), false));
        Assert.Contains("不完整", RuntimeLogPresentation.Message(Entry("performance", "{}"), false));
    }

    [Fact]
    public void PerformancePresentationIdentifiesLargestBrowserProcessKind()
    {
        var sample = new PerformanceSample(30_000, 1, 3, 300, 200, 0, 0, 0, 0,
            MemoryByProcessKind: new Dictionary<string, ProcessMemorySample>
            {
                ["Renderer"] = new(1, 250L * 1048576, 150L * 1048576),
                ["GPU"] = new(1, 50L * 1048576, 50L * 1048576)
            });
        string message = RuntimeLogPresentation.Message(Entry("performance", System.Text.Json.JsonSerializer.Serialize(sample)), false);
        Assert.Contains("Renderer 250.0/150.0 MiB", message);
        Assert.Contains("进程类型（工作集/私有）", message);
    }

    [Fact]
    public void PageFailureAndBridgeSuccessDoNotClaimAuthenticatedGame()
    {
        string failure = RuntimeLogPresentation.Message(Entry("navigation-completed", "slot=4; elapsedMs=1500; success=False; error=Timeout"), false);
        Assert.Contains("加载失败", failure); Assert.Contains("Timeout", failure); Assert.Contains("重试", failure);
        string bridge = RuntimeLogPresentation.Message(Entry("login-bridge", "请求结束 · GET · host=example.com; status=200", DiagnosticLevel.Success), false);
        Assert.Contains("200", bridge); Assert.Contains("不代表账号已登录", bridge);
        Assert.Equal("背景与媒体", RuntimeLogPresentation.Group("background-state"));
        Assert.Equal("保存与权限", RuntimeLogPresentation.Group("permission"));
        Assert.Equal("性能与窗口", RuntimeLogPresentation.Group("ui-stall"));
        Assert.Equal("其他输出", RuntimeLogPresentation.Group("stderr"));
    }

    [Fact]
    public void BackgroundReportsKeepActualStateAndReasonWithoutInternalDocumentFields()
    {
        string message = RuntimeLogPresentation.Message(Entry("background-state", "大厅 · slot=4; revision=9; frame=True; state=大厅静态封面; detail=视频无法播放，已保留封面", DiagnosticLevel.Warning), false);
        Assert.Contains("大厅静态封面", message); Assert.Contains("视频无法播放", message);
        Assert.DoesNotContain("revision", message); Assert.DoesNotContain("frame", message);
        Assert.Contains("已是当前更新渠道的最新版本", RuntimeLogPresentation.Message(Entry("component-update", "daxiaochao · latest · 1.21.0"), false));
        Assert.Equal("组件 小抄：运行中 · 1.21.0", RuntimeLogPresentation.Message(Entry("plugin-runtime", "daxiaochao · 1.21.0 · running"), false));
    }

    private static RuntimeOutput Entry(string category, string message, DiagnosticLevel level = DiagnosticLevel.Info) => new(1, DateTimeOffset.Now, category, message, level);
}
