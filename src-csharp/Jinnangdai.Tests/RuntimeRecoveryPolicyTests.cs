using Jinnangdai.Core.Navigation;
using Jinnangdai.Launcher;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class RuntimeRecoveryPolicyTests
{
    [Fact]
    public void AdsAreFilteredOnlyDuringGameStartupAndDoNotCatchGameOrLoginTraffic()
    {
        var now = DateTimeOffset.UtcNow;
        var session = new GameAdBlockSession();
        session.BeginDocument("https://web.sanguosha.com/10/pc/game/index.php", now, topLevel: true);
        Assert.True(session.IsActive(now.AddSeconds(1)));
        Assert.True(GameAdBlockPolicy.ShouldBlock("https://securepubads.g.doubleclick.net/tag.js", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://web.sanguosha.com/img/10th_tmp/yjcm_n_ban.png", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://cdn.sanguosha.com/effects/card-flip.webp", session.IsActive(now)));
        Assert.True(GameAdBlockPolicy.ShouldBlock("https://cdn.sanguosha.com/ads/banner.png", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://web.sanguosha.com/10/pc/index.php", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://cdn.sanguosha.com/res/main.min.js", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://cdn.sanguosha.com/api/login", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://web-login-api.sanguosha.com/login", session.IsActive(now)));
        Assert.False(GameAdBlockPolicy.IsGameDocument("https://web.sanguosha.com/10/pc/index.php"));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://securepubads.g.doubleclick.net/tag.js", session.IsActive(now), "https://web.sanguosha.com/10/pc/index.php"));
        Assert.False(GameAdBlockPolicy.ShouldBlock("https://securepubads.g.doubleclick.net/tag.js", false));
        session.BeginDocument("https://web.sanguosha.com/login/x/index", now.AddMinutes(3), topLevel: true);
        Assert.False(session.IsActive(now.AddMinutes(3)));
    }

    [Fact]
    public void AdDomRulesAreExplicitAndUseAMutationObserver()
    {
        string script = GameAdBlockPolicy.BuildDocumentScript();
        Assert.Contains("MutationObserver", script);
        Assert.Contains(GameAdBlockPolicy.AdSelectors, script);
        Assert.DoesNotContain("yjcm_n_ban.png", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("[class*=ad]", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LauncherPromptsForMissingDependenciesOrStartsClientWithArguments()
    {
        var environment = new FakeEnvironment { DotNet = false };
        Assert.Equal(1, LauncherPolicy.Run(environment, ["--debug", "game"]));
        Assert.Equal(".NET 8 运行时（x64）", environment.Prompt?.Component);
        Assert.Contains("安装对应的依赖环境", environment.Prompt!.Message);
        Assert.Equal("关闭", DependencyPrompt.CloseButton);
        Assert.Equal("https://aka.ms/dotnet-core-applaunch?framework=Microsoft.NETCore.App&framework_version=8.0.0&arch=x64&rid=win-x64", environment.Prompt.DownloadUrl);
        Assert.Equal(environment.Prompt.DownloadUrl, environment.OpenedUrl);
        Assert.Empty(environment.StartedArgs);

        environment = new FakeEnvironment();
        Assert.Equal(0, LauncherPolicy.Run(environment, ["--debug", "game"]));
        Assert.Equal(new[] { "--debug", "game" }, environment.StartedArgs);
        var closed = new FakeEnvironment { DotNet = false, Action = DependencyAction.Close };
        Assert.Equal(1, LauncherPolicy.Run(closed, []));
        Assert.Null(closed.OpenedUrl);
        var noWebView = new FakeEnvironment { WebView = false };
        Assert.Equal(1, LauncherPolicy.Run(noWebView, []));
        Assert.Equal("Microsoft Edge WebView2 运行时（x64）", noWebView.Prompt?.Component);
        var noClient = new FakeEnvironment { Client = false };
        Assert.Equal(2, LauncherPolicy.Run(noClient, []));
        Assert.Contains("Jinnangdai.Client.exe", noClient.Error);
    }

    [Fact]
    public void LauncherDisplaysUnsupportedWarningOn32BitWindowsBeforeCheckingDependencies()
    {
        if (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X86) return;
        var environment = new FakeEnvironment();
        Assert.Equal(3, LauncherPolicy.Run(environment, []));
        Assert.Contains("32 位", environment.Error);
        Assert.Empty(environment.StartedArgs);
    }

    private sealed class FakeEnvironment : ILauncherEnvironment
    {
        public bool DotNet { get; init; } = true;
        public bool WebView { get; init; } = true;
        public bool Client { get; init; } = true;
        public bool ClientExists => Client;
        public DependencyAction Action { get; init; } = DependencyAction.Download;
        public DependencyPrompt? Prompt { get; private set; }
        public string? OpenedUrl { get; private set; }
        public string Error { get; private set; } = "";
        public IReadOnlyList<string> StartedArgs { get; private set; } = [];
        public bool HasDotNet8X64() => DotNet;
        public bool HasWebView2() => WebView;
        public DependencyAction ShowDependency(DependencyPrompt prompt) { Prompt = prompt; return Action; }
        public void OpenDownload(string url) => OpenedUrl = url;
        public void StartClient(IReadOnlyList<string> args) => StartedArgs = args;
        public void ShowError(string message) => Error = message;
    }
}
