using Xunit;

namespace Jinnangdai.Tests;

// Source contract guards for the optional-surface policy. Actual WebView/first
// paint and intent-open behavior are checked by the isolated native runs.
public sealed class StartupSurfaceContractTests
{
    private static string Source(string name)
    {
        using var stream = typeof(StartupSurfaceContractTests).Assembly.GetManifestResourceStream("StartupContracts." + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void StartupDefersOptionalSurfacesUntilAfterHandoff()
    {
        string source = Source("App.xaml.cs");
        Assert.DoesNotContain("PrepareStartupSettingsAsync(context.CancellationToken)", source);
        Assert.DoesNotContain("PrepareStartupTerminalAsync(context.CancellationToken)", source);
        Assert.DoesNotContain("HeroOverlayWindow.PrepareStartupAsync(main)", source);
        Assert.Contains("await main.PrepareStartupMainAsync().WaitAsync(context.CancellationToken)", source);
        Assert.DoesNotContain("PreflightCredentialAccess(context.CancellationToken)", source);
        Assert.Contains("component-updates", source);
        Assert.Contains("new(\"settings-surface\"", source);
        Assert.Contains("new(\"terminal-surface\"", source);
    }

    [Fact]
    public void StartupHandoffShowsMainWindowInTheWindowsSwitcher()
    {
        string source = Source("MainWindow.StartupLifecycle.cs");
        Assert.Contains("AppWindow.IsShownInSwitchers = true", source);
        Assert.Contains("AppWindow.Show(true)", source);
        Assert.Contains("!AppWindow.IsVisible || !AppWindow.IsShownInSwitchers", source);
    }

    [Fact]
    public void PointerOrKeyboardIntentAndExplicitOpenStillReachSettings()
    {
        string source = Source("MainWindow.HeroUI.cs");
        Assert.Contains("case \"dock.prepare-settings\": OpenSettingsWindow(prepareOnly: true)", source);
        Assert.Contains("case \"dock.settings\": BtnSettings_Click", source);
        Assert.Contains("PrepareHeroTerminalAsync", source);
    }

    [Fact]
    public void SplashHostStateTriggersTheSharedFirstPaintHandshake()
    {
        string source = Source("StartupSplash.cs");
        Assert.Contains("type = \"state\"", source);
        Assert.Contains("startup = new", source);
        Assert.Contains("splash = new", source);
        Assert.Contains("var modules = _modules.Select(module => new", source);
        Assert.Contains("generation = _generation", source);
        Assert.Contains("readyWhen = PhaseName(module.ReadyWhen)", source);
        Assert.Contains("internal void ApplyInitializedTheme()", source);
        Assert.Contains("new(\"splash\", \"System\")", source);
        Assert.DoesNotContain("AppThemeService.Register(this);", source.Split("internal void ApplyInitializedTheme()", 2)[0]);

        string app = Source("App.xaml.cs");
        int coreInitialization = app.IndexOf("_initializeCore?.Invoke()", StringComparison.Ordinal);
        int themeInitialization = app.IndexOf("splash.ApplyInitializedTheme()", StringComparison.Ordinal);
        Assert.True(coreInitialization >= 0 && themeInitialization > coreInitialization,
            "Theme and SettingsService binding must wait until Core initialization completes.");
    }

    [Fact]
    public void SettingsRefreshMarshalsWindowAccessThroughItsUiDispatcher()
    {
        using var heroStream = typeof(StartupSurfaceContractTests).Assembly.GetManifestResourceStream("ThemeContracts.SettingsWindow.HeroUI.cs")!;
        using var heroReader = new StreamReader(heroStream);
        string hero = heroReader.ReadToEnd();
        Assert.Contains("_heroDispatcherQueue ??= DispatcherQueue", hero);
        Assert.Contains("return dispatcher.TryEnqueue(() =>", hero);
        Assert.Contains("TryEnqueueHeroUi(() => { if (AppWindow.IsVisible)", hero);

        using var settingsStream = typeof(StartupSurfaceContractTests).Assembly.GetManifestResourceStream("ThemeContracts.SettingsWindow.xaml.cs")!;
        using var settingsReader = new StreamReader(settingsStream);
        string settings = settingsReader.ReadToEnd();
        string updateHandler = settings.Split("private void OnBuiltInUpdateStateChanged()", 2)[1]
            .Split("public void NavigateToSection", 2)[0];
        Assert.Contains("TryEnqueueHeroUi(() =>", updateHandler);
        Assert.DoesNotContain("DispatcherQueue.TryEnqueue", updateHandler);
    }
}
