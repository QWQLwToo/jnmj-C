using System.Reflection;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Common.Storage;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class LogicAuditRepairTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-audit-repair-" + Guid.NewGuid().ToString("N"));
    public LogicAuditRepairTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private string SettingsPath => Path.Combine(_root, "shell-settings.json");

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("[]")]
    public void UnrecoverableSettingsNeverOverwriteOriginalOrAllocateIdentity(string invalid)
    {
        File.WriteAllText(SettingsPath, invalid);
        var settings = new SettingsService(SettingsPath);
        int notifications = 0;
        settings.SettingsChanged += _ => notifications++;
        settings.SetDefaultEntry("4399");
        Assert.Equal(StorageHealth.Blocked, settings.ReadHealth);
        Assert.Throws<IOException>(() => settings.GetNextSlot());
        Assert.Equal(invalid, File.ReadAllText(SettingsPath));
        Assert.Equal("guanfu", settings.Current.LastEntry);
        Assert.Equal(0, notifications);
        Assert.NotNull(settings.LastPersistenceError);
    }

    [Fact]
    public void SettingsRecoverValidatedBackupAndPreserveDamagedPrimary()
    {
        var settings = new SettingsService(SettingsPath);
        settings.Update(s => { s.NextSlot = 73; s.LastEntry = "4399"; });
        File.WriteAllText(SettingsPath, "broken-primary");
        var recovered = new SettingsService(SettingsPath);
        Assert.Equal(StorageHealth.Recovered, recovered.ReadHealth);
        Assert.Equal(73, recovered.Current.NextSlot);
        Assert.Equal("4399", recovered.Current.LastEntry);
        Assert.Equal("broken-primary", File.ReadAllText(Assert.Single(Directory.GetFiles(_root, "*.corrupt-*"))));
        Assert.Equal(73, recovered.GetNextSlot());
    }

    [Fact]
    public void NewSlotsSkipDurableProfilesEvenIfCounterWasReset()
    {
        Directory.CreateDirectory(Path.Combine(_root, "browser-profiles", "EBWebView", "slot-1"));
        Directory.CreateDirectory(Path.Combine(_root, "containers", "slot_2"));
        var settings = new SettingsService(SettingsPath);
        Assert.Equal(3, settings.GetNextSlot());
        Assert.Equal(1, settings.GetNextSlot(1)); // Explicit restore owns that identity.
        Assert.NotEqual(1, settings.GetNextSlot(1));
    }

    [Fact]
    public void FailedSettingDoesNotPublishAndPendingSaveCanRetry()
    {
        var settings = new SettingsService(SettingsPath);
        settings.Save();
        File.Delete(SettingsPath + ".bak");
        Directory.CreateDirectory(SettingsPath + ".bak");
        int changes = 0; settings.DefaultEntryChanged += _ => changes++;
        settings.SetDefaultEntry("4399");
        Assert.Equal("guanfu", settings.Current.LastEntry);
        Assert.Equal(0, changes); Assert.NotNull(settings.LastPersistenceError);
        Directory.Delete(SettingsPath + ".bak");
        Assert.True(settings.Save());
        Assert.Equal("4399", settings.Current.LastEntry);
        Assert.Equal("4399", new SettingsService(SettingsPath).Current.LastEntry);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("")]
    public async Task DamagedGmStoreRejectsAsyncWriteWithoutDamagingOtherPlugin(string invalid)
    {
        string slot = Path.Combine(_root, "slot-1"); Directory.CreateDirectory(slot);
        string file = Path.Combine(slot, "custom-broken.json"); File.WriteAllText(file, invalid);
        var host = new GmStorageHost(_root); int notifications = 0; host.Changed += _ => notifications++;
        await Assert.ThrowsAsync<IOException>(() => host.SetValueAsync(1, "custom-broken", "new", 7));
        Assert.Equal(invalid, File.ReadAllText(file));
        Assert.Equal(StorageHealth.Blocked, host.GetHealth(1, "custom-broken"));
        Assert.Equal(0, notifications);
        await host.SetValueAsync(1, "custom-good", "key", 9);
        Assert.Equal(9, host.GetValue(1, "custom-good", "key", 0));
        Assert.Equal(1, notifications);
    }

    [Fact]
    public async Task GmWriteFailureDoesNotChangeCacheOrSendNotification()
    {
        var host = new GmStorageHost(_root);
        host.SetValue(1, "custom-one", "key", 1);
        string backup = Path.Combine(_root, "slot-1", "custom-one.json.bak");
        File.Delete(backup); Directory.CreateDirectory(backup);
        int changes = 0; host.Changed += _ => changes++;
        await Assert.ThrowsAnyAsync<Exception>(() => host.SetValueAsync(1, "custom-one", "key", 2));
        Assert.Equal(1, host.GetValue(1, "custom-one", "key", 0));
        Assert.Equal(0, changes);
        Directory.Delete(backup);
        await host.SetValueAsync(1, "custom-one", "key", 3);
        Assert.Equal(3, host.GetValue(1, "custom-one", "key", 0));
        Assert.Equal(1, changes);
    }

    [Fact]
    public void RetiredSlotDropsItsCacheAndReadsPersistedValuesOnReopen()
    {
        var host = new GmStorageHost(_root);
        host.SetValue(1, "custom-one", "key", 5);
        host.SetValue(2, "custom-one", "key", 7);

        host.ReleaseSlot(1);
        new GmStorageHost(_root).SetValue(1, "custom-one", "key", 6);
        Assert.Equal(6, ((JsonElement)host.GetValue(1, "custom-one", "key", null)!).GetInt32());
        Assert.Equal(7, host.GetValue(2, "custom-one", "key", null));
    }

    [Fact]
    public void GmRecoveryPreservesOriginalAndUsesValidBackup()
    {
        var host = new GmStorageHost(_root); host.SetValue(3, "custom-one", "key", 5);
        string file = Path.Combine(_root, "slot-3", "custom-one.json"); File.WriteAllText(file, "broken");
        var recovered = new GmStorageHost(_root);
        Assert.Equal(5, ((JsonElement)recovered.GetValue(3, "custom-one", "key", 0)!).GetInt32());
        Assert.Equal(StorageHealth.Recovered, recovered.GetHealth(3, "custom-one"));
        Assert.Equal("broken", File.ReadAllText(Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.corrupt-*"))));
    }

    [Fact]
    public async Task CancelAndDisableAlwaysCompleteDequeuedSchedulerWaiter()
    {
        for (int i = 0; i < 10; i++)
        {
            var scheduler = new TabWorkScheduler();
            using var lease = await scheduler.EnterAsync(() => false, CancellationToken.None);
            using var cancellation = new CancellationTokenSource();
            var waiter = scheduler.EnterAsync(() => true, cancellation.Token);
            object gate = typeof(TabWorkScheduler).GetField("_gate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scheduler)!;
            Task cancel;
            lock (gate)
            {
                cancel = Task.Run(() => cancellation.Cancel());
                Assert.True(SpinWait.SpinUntil(() => cancellation.IsCancellationRequested, TimeSpan.FromSeconds(2)));
                scheduler.SetEnabled(false);
            }
            await cancel.WaitAsync(TimeSpan.FromSeconds(2));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiter.WaitAsync(TimeSpan.FromSeconds(2)));
            lease.Dispose(); lease.Dispose(); scheduler.SetEnabled(true);
            using var next = await scheduler.EnterAsync(() => false, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    [Fact]
    public void SelectedCredentialsNeverFallBackToOtherAccountOrChannel()
    {
        var vault = new CredentialStore(Path.Combine(_root, "vault.json"));
        Assert.True(vault.Set("guanfu", "older", "one"));
        Assert.True(vault.Set("guanfu", "recent", "two"));
        Assert.True(vault.Set("4399", "older", "three"));
        Assert.Equal("one", vault.Get("guanfu", "older")?.Password);
        Assert.Equal("three", vault.Get("4399", "older")?.Password);
        Assert.Null(vault.Get("guanfu", "missing"));
        Assert.NotNull(vault.LastReadError);
        Assert.NotNull(vault.Get("guanfu", null));
    }

    [Fact]
    public void AuthorizationAttemptsAreUniqueAndRetireOnDocumentOrRequestChange()
    {
        var view = new ViewLifetimeContext(); view.BeginDocument();
        using var one = new AuthorizationAttempt(1, "vivo", 4, view.Capture());
        using var two = new AuthorizationAttempt(1, "vivo", 4, view.Capture());
        Assert.NotEqual(one.ProfileName, two.ProfileName);
        Assert.True(one.Matches(1, "vivo", 4, view));
        Assert.False(one.Matches(2, "vivo", 4, view));
        Assert.False(one.Matches(1, "oppo", 4, view));
        Assert.False(one.Matches(1, "vivo", 5, view));
        view.BeginDocument(); Assert.False(one.Matches(1, "vivo", 4, view));
        two.Dispose(); two.Dispose(); Assert.True(two.Token.IsCancellationRequested);
    }

    [Fact]
    public void AbnormalNormalThenCompatibilityExitFallsBackToNativeRecoveryAndStaysThere()
    {
        string path = Path.Combine(_root, "run.json");
        _ = new ClientRunState(path, "first");
        var compatible = new ClientRunState(path, "second", isAlive: (_, _) => false);
        Assert.Equal("first", compatible.PreviousAbnormalRun?.SessionId);
        Assert.True(compatible.State.Compatibility); Assert.False(compatible.State.RecoveryOnly);
        var recovery = new ClientRunState(path, "third", isAlive: (_, _) => false);
        Assert.True(recovery.State.RecoveryOnly); recovery.Complete();
        var stillRecovery = new ClientRunState(path, "fourth");
        Assert.True(stillRecovery.State.RecoveryOnly);
        stillRecovery.AllowCompatibilityRetry(); stillRecovery.Complete();
        var retry = new ClientRunState(path, "fifth");
        Assert.True(retry.State.Compatibility); Assert.False(retry.State.RecoveryOnly); retry.Complete();
        var normal = new ClientRunState(path, "normal", restoreNormal: true);
        Assert.False(normal.State.Compatibility);
    }

    [Fact]
    public void CleanExitAndRedirectedActivationDoNotTriggerCompatibility()
    {
        string path = Path.Combine(_root, "run.json");
        var first = new ClientRunState(path, "first"); first.Complete();
        var second = new ClientRunState(path, "second");
        Assert.Null(second.PreviousAbnormalRun);
        Assert.False(second.State.Compatibility);
        // A still-live PID with the exact creation time is not an abnormal exit.
        var live = new ClientRunState(path, "live", isAlive: (_, _) => true);
        Assert.False(live.State.Compatibility);
    }

    [Fact]
    public void GpuFallbackPreservesExistingRecoveryAndFailedRetryEscalates()
    {
        string path = Path.Combine(_root, "gpu-fallback-run.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new RunState(987654, 1, "failed", false, true, false)));

        var retry = new ClientRunState(path, "gpu-fallback", isAlive: (_, _) => false, gpuFallback: true);

        Assert.True(retry.State.Compatibility);
        Assert.False(retry.State.RecoveryOnly);
        Assert.True(retry.State.GpuFallback);
        var recovery = new ClientRunState(path, "recovery", isAlive: (_, _) => false);
        Assert.True(recovery.State.RecoveryOnly);
    }

    [Fact]
    public void StartupGpuRetryIsSingleNonzeroExitWithinFiveMinutes()
    {
        DateTimeOffset started = DateTimeOffset.UtcNow;
        var eligible = new Jinnangdai.Launcher.StartupAttemptRecord("session", started.UtcTicks, false, false);
        Assert.True(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(eligible, 1, started.AddMinutes(5)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(eligible with { Interactive = true }, 1, started.AddMinutes(1)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(eligible, 1, started.AddMinutes(5).AddTicks(1)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(eligible, 1, started.AddTicks(-1)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(eligible, 0, started.AddMinutes(1)));
        Assert.True(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(eligible with { GpuFallbackAttempted = true }, 1, started.AddMinutes(1)));
        var softwareRendering = eligible with { GpuFallbackAttempted = true };
        int illegalInstruction = unchecked((int)0xC000001D);
        Assert.True(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(softwareRendering, illegalInstruction, started.AddMinutes(1)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(softwareRendering with { SafeStartupAttempted = true }, illegalInstruction, started.AddMinutes(1)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.ShouldRetry(null, 1, started.AddMinutes(1)));
        Assert.True(Jinnangdai.Launcher.LauncherRetryPolicy.IsIllegalInstruction(unchecked((int)0xC000001D)));
        Assert.False(Jinnangdai.Launcher.LauncherRetryPolicy.IsIllegalInstruction(unchecked((int)0xC0000005)));
    }

    [Fact]
    public void SafeStartupRetrySuppressesExternalScriptsWithoutEnteringRecoveryOnly()
    {
        string path = Path.Combine(_root, "safe-startup-state.json");
        var state = new ClientRunState(path, "safe-retry", isAlive: (_, _) => false,
            gpuFallback: true, safeStartupRetry: true);

        Assert.True(state.State.Compatibility);
        Assert.False(state.State.RecoveryOnly);
        Assert.True(state.State.GpuFallback);
    }

    [Fact]
    public void UninstallKeepsUnknownAndModifiedFiles()
    {
        string install = Path.Combine(_root, "install"); Directory.CreateDirectory(install);
        foreach (string name in new[] { "Jinnangdai.exe", "Jinnangdai.Client.exe", "Jinnangdai.Resources.dll", "Jinnangdai.Common.dll", "Jinnangdai.Client.runtimeconfig.json", "Jinnangdai.Client.deps.json" })
            File.WriteAllText(Path.Combine(install, name), "owned");
        ReleasePackage.WriteManifest(install);
        File.WriteAllText(Path.Combine(install, "notes.docx"), "user document");
        File.WriteAllText(Path.Combine(install, "Jinnangdai.Common.dll"), "user modified");
        var result = OwnedFileUninstaller.RemoveOwnedFiles(install);
        Assert.Contains(Path.Combine(install, "Jinnangdai.Common.dll"), result.Preserved);
        Assert.Equal("user document", File.ReadAllText(Path.Combine(install, "notes.docx")));
        Assert.False(File.Exists(Path.Combine(install, "Jinnangdai.Client.exe")));
        Assert.True(File.Exists(Path.Combine(install, ReleasePackage.ManifestName)));
    }

    [Fact]
    public void MissingUninstallManifestPreservesLegacyDirectory()
    {
        File.WriteAllText(Path.Combine(_root, "unknown.dll"), "keep");
        Assert.Empty(OwnedFileUninstaller.RemoveOwnedFiles(_root).Removed);
        Assert.True(File.Exists(Path.Combine(_root, "unknown.dll")));
    }
}
