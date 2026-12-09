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
    public void StartupPreparesLocalSurfacesBeforeHandoff()
    {
        string source = Source("App.xaml.cs");
        Assert.Contains("PrepareStartupSettingsAsync(token)", source);
        Assert.Contains("PrepareStartupTerminalAsync(token)", source);
        Assert.DoesNotContain("new SettingsWindow", source);
        Assert.Contains("await main.PrepareStartupMainAsync().WaitAsync(token)", source);
        Assert.Contains("HeroOverlayWindow.PrepareStartupAsync(main)", source);
    }

    [Fact]
    public void PointerOrKeyboardIntentAndExplicitOpenStillReachSettings()
    {
        string source = Source("MainWindow.HeroUI.cs");
        Assert.Contains("case \"dock.prepare-settings\": OpenSettingsWindow(prepareOnly: true)", source);
        Assert.Contains("case \"dock.settings\": BtnSettings_Click", source);
        Assert.Contains("PrepareStartupTerminalAsync", source);
    }
}
