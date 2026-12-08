using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Models;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V104AppendTests
{
    [Fact]
    public void BundledSmallHelperIs121AndMatchesSourceAndLockedDigest()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "csharp-components.lock.json"))) root = root.Parent;
        Assert.NotNull(root);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "csharp-components.lock.json")));
        var component = manifest.RootElement.GetProperty("components").EnumerateArray().Single(c => c.GetProperty("component").GetString() == "daxiaochao");
        byte[] source = File.ReadAllBytes(Path.Combine(root.FullName, component.GetProperty("file").GetString()!));
        Assert.Equal("1.21.0", component.GetProperty("version").GetString());
        Assert.Equal(component.GetProperty("bytes").GetInt32(), source.Length);
        Assert.Equal(component.GetProperty("sha256").GetString(), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source)).ToLowerInvariant());
        string cache = Path.Combine(Path.GetTempPath(), "jnd-no-cache-" + Guid.NewGuid().ToString("N"));
        var injector = new ScriptInjector(AppContext.BaseDirectory, Path.Combine(cache, "runtime"), Path.Combine(cache, "plugins"), false);
        Assert.Equal("1.21.0", injector.BundledDaxiaochaoVersion);
        var snapshot = injector.CaptureComponents();
        Assert.Equal("1.21.0", snapshot.DaxiaochaoVersion);
        Assert.Equal(System.Text.Encoding.UTF8.GetString(source), snapshot.DaxiaochaoCode);
        Assert.Equal(component.GetProperty("sha256").GetString(), snapshot.DaxiaochaoHash);
    }

    [Fact]
    public void ProductionAndBUseDesignShellAndHistoricalARemainsAvailable()
    {
        Assert.True(new ClientLaunchContext().DesignShell);
        Assert.True(new ClientLaunchContext { TrialFlavor = "B" }.DesignShell);
        Assert.False(new ClientLaunchContext { TrialFlavor = "A" }.DesignShell);
    }

    [Theory]
    [InlineData("{}", GameViewportMode.SmartMatch)]
    [InlineData("{\"GameViewportMode\":99}", GameViewportMode.SmartMatch)]
    [InlineData("{\"GameViewportMode\":0}", GameViewportMode.Disabled)]
    [InlineData("{\"ExperimentalGameViewportFit\":false}", GameViewportMode.Disabled)]
    public void MissingModeUsesSmartMatchWhileExplicitPreferenceIsPreserved(string json, GameViewportMode mode)
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-append-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { string path = Path.Combine(root, "settings.json"); File.WriteAllText(path, json); Assert.Equal(mode, new SettingsService(path).Current.GameViewportMode); }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void FailedLobbySaveRollsBackAndRetryNotifiesTheLivePageExactlyOnce()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-append-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "settings.json"), battle = new string('a', 32), lobby = new string('b', 32);
        try
        {
            var settings = new SettingsService(path);
            Assert.True(settings.SetBattleBackground(true, battle));
            int notifications = 0; var phases = new List<string>();
            settings.LobbyBackgroundChanged += value => { notifications++; Assert.Equal(lobby, value.AssetId); };
            settings.PersistenceChanged += value => phases.Add(value.Phase);
            File.Move(path, path + ".old"); Directory.CreateDirectory(path);
            Assert.False(settings.SetLobbyBackground(true, lobby));
            Assert.False(settings.Current.LobbyBackground.Enabled); Assert.Equal(0, notifications);
            Assert.Contains(lobby, settings.BackgroundAssetsToRetain);
            Assert.Equal(new[] { "saving", "failed" }, phases);
            Assert.Contains("LobbyBackground", settings.Persistence.ChangedFields);
            Directory.Delete(path); Assert.True(settings.Save());
            Assert.Equal(1, notifications); Assert.Equal("saved", settings.Persistence.Phase); Assert.NotNull(settings.Persistence.SavedAt);
            var loaded = new SettingsService(path);
            Assert.Equal(lobby, loaded.Current.LobbyBackground.AssetId); Assert.Equal(battle, loaded.Current.BattleBackground.AssetId);
            Assert.True(settings.Save()); Assert.Equal(1, notifications);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void JournalIsBoundedAndRuntimeReportsAreIsolatedByPurpose()
    {
        var journal = new StatusJournal(2);
        journal.Add("save", "first"); journal.Add("save", "second"); journal.Add("runtime", "third", true);
        Assert.Equal(new[] { "second", "third" }, journal.Events.Select(e => e.Message));
        Assert.True(journal.Events[1].Error); Assert.Equal(3, journal.Revision);
        journal.Clear(); Assert.Empty(journal.Events); Assert.Equal(4, journal.Revision);
        var store = new BackgroundMediaStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        for (int i = 0; i < 300; i++) { store.Report(i.ToString(), "page", "battle", ""); store.Report(i.ToString(), "page", "lobby", "", "lobby"); }
        Assert.Equal(256, store.Reports.Count(r => r.Purpose == "battle"));
        Assert.Equal(256, store.Reports.Count(r => r.Purpose == "lobby"));
        store.Forget("0"); Assert.Equal(510, store.Reports.Length);
    }

    [Theory]
    [InlineData("scene")]
    [InlineData("stale")]
    [InlineData("failure")]
    [InlineData("video")]
    [InlineData("video-failure")]
    [InlineData("video-stale")]
    [InlineData("isolation")]
    [InlineData("transition")]
    [InlineData("rebuild")]
    [InlineData("render-chain")]
    [InlineData("video-scene")]
    [InlineData("video-frame")]
    [InlineData("video-no-frame")]
    [InlineData("video-texture-failure")]
    public async Task LobbyBackgroundWorksWithoutPluginsAndReleasesEveryOwnedResource(string mode)
    {
        using var fixture = GetType().Assembly.GetManifestResourceStream("Jinnangdai.Tests.Fixtures.lobby-background.cjs")!;
        using var reader = new StreamReader(fixture);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
        start.ArgumentList.Add("--unhandled-rejections=strict"); start.ArgumentList.Add("-e"); start.ArgumentList.Add(await reader.ReadToEndAsync());
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script = LobbyBackgroundBridgeScript.Install, mode })); process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }
}
