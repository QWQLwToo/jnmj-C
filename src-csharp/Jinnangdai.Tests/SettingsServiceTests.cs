using System;
using System.IO;
using Jinnangdai.Common;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public class SettingsServiceTests
{
    [Fact]
    public void WeakNetworkAutoModeDefaultsOnAndPersistsChanges()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_weak_network_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.True(service.Current.WeakNetworkAutoModeEnabled);
            service.SetWeakNetworkAutoMode(false);
            Assert.False(new SettingsService(path).Current.WeakNetworkAutoModeEnabled);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void NewSettingsAutomaticallyUseWattDefaultPortAndKeepItDisabled()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_watt_default_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.Equal(WattSocks5TlsRelay.DefaultLocalPort, service.Current.WattLocalSocks5Port);
            Assert.False(service.Current.DirectedAccelerationEnabled);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void LegacyUnconfiguredWattPortMigratesToOfficialDefault()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_watt_legacy_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"WattLocalSocks5Port\":0,\"DirectedAccelerationEnabled\":true,\"DirectedAccelerationDisclaimerAccepted\":true}");
            var service = new SettingsService(path);
            Assert.Equal(WattSocks5TlsRelay.DefaultLocalPort, service.Current.WattLocalSocks5Port);
            Assert.False(service.Current.DirectedAccelerationEnabled);
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal(WattSocks5TlsRelay.DefaultLocalPort,
                document.RootElement.GetProperty(nameof(ShellSettings.WattLocalSocks5Port)).GetInt32());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void SharedAccelerationConsentCoversBothOptionalRoutes()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_acceleration_consent_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.True(service.AcceptAccelerationDisclaimer());
            Assert.True(service.Current.DirectedAccelerationDisclaimerAccepted);
            Assert.True(service.Current.PublicGithubReleaseMirrorDisclaimerAccepted);
            Assert.False(service.Current.DirectedAccelerationEnabled);
            Assert.False(service.Current.PublicGithubReleaseMirrorEnabled);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void RetryingFailedAccelerationSaveAppliesCommittedRuntimeConfiguration()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-acceleration-settings-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "blocked");
        try
        {
            var service = new SettingsService(Path.Combine(path, "settings.json"));
            int applied = 0;
            service.DirectedAccelerationSettingsChanged += (enabled, port, accepted) =>
            {
                Assert.True(enabled && accepted);
                Assert.Equal(8868, port);
                applied++;
            };
            Assert.False(service.SetDirectedAcceleration(true, 8868, true));
            Assert.False(service.Current.DirectedAccelerationEnabled);
            Assert.Equal(0, applied);
            File.Delete(path);
            Assert.True(service.Save());
            Assert.Equal(1, applied);
            Assert.True(new SettingsService(Path.Combine(path, "settings.json")).Current.DirectedAccelerationEnabled);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path); }
    }
    [Fact]
    public void DirectedAccelerationRequiresAnExplicitDisclaimerAndValidLocalPort()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_directed_acceleration_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.False(service.Current.DirectedAccelerationEnabled);
            Assert.False(service.Current.DirectedAccelerationDisclaimerAccepted);
            Assert.False(service.SetDirectedAcceleration(true, 8868, false));
            Assert.False(service.SetDirectedAcceleration(true, 0, true));
            Assert.False(service.Current.DirectedAccelerationEnabled);

            bool? changed = null;
            service.DirectedAccelerationSettingsChanged += (enabled, port, accepted) => changed = enabled && port == 8868 && accepted;
            Assert.True(service.SetDirectedAcceleration(true, 8868, true));
            Assert.True(changed);
            var restored = new SettingsService(path);
            Assert.True(restored.Current.DirectedAccelerationEnabled);
            Assert.True(restored.Current.DirectedAccelerationDisclaimerAccepted);
            Assert.Equal(8868, restored.Current.WattLocalSocks5Port);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void PublicGithubMirrorIsOffUntilItsSeparateDisclaimerIsAccepted()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_public_github_mirror_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.False(service.Current.PublicGithubReleaseMirrorEnabled);
            Assert.False(service.Current.PublicGithubReleaseMirrorDisclaimerAccepted);
            Assert.False(service.SetPublicGithubReleaseMirror(true, false));
            Assert.False(service.Current.PublicGithubReleaseMirrorEnabled);
            Assert.True(service.SetPublicGithubReleaseMirror(true, true));
            var restored = new SettingsService(path);
            Assert.True(restored.Current.PublicGithubReleaseMirrorEnabled);
            Assert.True(restored.Current.PublicGithubReleaseMirrorDisclaimerAccepted);

            Assert.True(restored.SetPublicGithubReleaseMirror(false, true));
            Assert.False(new SettingsService(path).Current.PublicGithubReleaseMirrorEnabled);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ClientUpdateChannelDefaultsToStableAndPersistsChanges()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_update_channel_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.Equal(ClientUpdateChannel.Stable, service.Current.UpdateChannel);

            service.SetClientUpdateChannel(ClientUpdateChannel.Beta);

            Assert.Equal(ClientUpdateChannel.Beta, service.Current.UpdateChannel);
            Assert.Equal(ClientUpdateChannel.Beta, new SettingsService(path).Current.UpdateChannel);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void InvalidPersistedClientUpdateChannelFallsBackToStable()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_update_channel_invalid_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"UpdateChannel\":99}");
            Assert.Equal(ClientUpdateChannel.Stable, new SettingsService(path).Current.UpdateChannel);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void GameViewportModeDefaultsSmartMatchAndPersistsChanges()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_viewport_fit_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.Equal(GameViewportMode.SmartMatch, service.Current.GameViewportMode);

            GameViewportMode? changed = null;
            service.ExperimentalGameViewportModeChanged += mode => changed = mode;
            service.SetExperimentalGameViewportMode(GameViewportMode.Manual);

            Assert.Equal(GameViewportMode.Manual, changed);
            Assert.Equal(GameViewportMode.Manual, service.Current.GameViewportMode);
            Assert.Equal(GameViewportMode.Manual, new SettingsService(path).Current.GameViewportMode);

            service.SetExperimentalGameViewportScale(0.5);
            Assert.Equal(0.5, service.Current.ExperimentalGameViewportScale);
            Assert.Equal(0.5, new SettingsService(path).Current.ExperimentalGameViewportScale);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void LegacyViewportSettingMigratesAndManualScaleClampsLoadedValue()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_viewport_legacy_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"ExperimentalGameViewportFit\":true}");
            var legacy = new SettingsService(path);
            Assert.Equal(GameViewportMode.SmartMatch, legacy.Current.GameViewportMode);
            Assert.Equal(1.0, legacy.Current.ExperimentalGameViewportScale);

            File.WriteAllText(path, "{\"ExperimentalGameViewportScale\":2.5}");
            Assert.Equal(1.5, new SettingsService(path).Current.ExperimentalGameViewportScale);
            File.WriteAllText(path, "{\"ExperimentalGameViewportScale\":0.1}");
            Assert.Equal(0.25, new SettingsService(path).Current.ExperimentalGameViewportScale);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Theory]
    [InlineData(true, GameViewportMode.SmartMatch)]
    [InlineData(false, GameViewportMode.Disabled)]
    public void LegacyViewportSettingMigratesToExplicitMode(bool legacyValue, GameViewportMode expected)
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_viewport_migration_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"ExperimentalGameViewportFit\":" + legacyValue.ToString().ToLowerInvariant() + "}");
            Assert.Equal(expected, new SettingsService(path).Current.GameViewportMode);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ExperimentalViewportScaleClampsAndPersistsUpdates()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_viewport_scale_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            double? changed = null;
            double? previewed = null;
            service.ExperimentalGameViewportScaleChanged += scale => changed = scale;
            service.ExperimentalGameViewportScalePreviewed += scale => previewed = scale;

            service.PreviewExperimentalGameViewportScale(0.63);
            Assert.Equal(0.63, previewed);
            Assert.Equal(1.0, new SettingsService(path).Current.ExperimentalGameViewportScale);

            service.SetExperimentalGameViewportScale(-1);
            Assert.Equal(0.25, changed);
            Assert.Equal(0.25, new SettingsService(path).Current.ExperimentalGameViewportScale);

            service.SetExperimentalGameViewportScale(double.NaN);
            Assert.Equal(1.0, changed);
            Assert.Equal(1.0, new SettingsService(path).Current.ExperimentalGameViewportScale);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ChangingViewportModePreservesManualHandlesPreference()
    {
        string path = Path.Combine(Path.GetTempPath(), $"settings_viewport_handles_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(path);
            Assert.False(service.Current.GameViewportHandlesVisible);
            service.SetExperimentalGameViewportMode(GameViewportMode.Manual);
            Assert.False(service.Current.GameViewportHandlesVisible);
            service.SetGameViewportHandlesVisible(true);
            service.SetExperimentalGameViewportMode(GameViewportMode.SmartMatch);
            service.SetExperimentalGameViewportMode(GameViewportMode.Disabled);
            service.SetExperimentalGameViewportMode(GameViewportMode.Manual);
            Assert.True(service.Current.GameViewportHandlesVisible);

            var reopened = new SettingsService(path);
            Assert.Equal(GameViewportMode.Manual, reopened.Current.GameViewportMode);
            Assert.True(reopened.Current.GameViewportHandlesVisible);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ClientVersionComesFromBuildMetadata()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+(\.\d+)?(Beta|Dev)?\d*$", ClientVersionInfo.RawVersion);
        Assert.Equal($"V{ClientVersionInfo.RawVersion}", ClientVersionInfo.DisplayVersion);
        Assert.Equal(ClientVersionInfo.DisplayVersion, SettingsService.Instance.ClientVersion);
    }

    [Fact]
    public void PersistenceFailureKeepsCommittedSettingsAndCanRetryPendingSave()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-settings-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "blocked");
        try
        {
            var service = new SettingsService(Path.Combine(path, "settings.json"));
            service.SetDefaultEntry("4399");
            Assert.Equal("guanfu", service.Current.LastEntry);
            Assert.NotNull(service.LastPersistenceError);
            File.Delete(path);
            service.Save();
            Assert.Null(service.LastPersistenceError);
            Assert.Equal("4399", new SettingsService(Path.Combine(path, "settings.json")).Current.LastEntry);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path); }
    }

    [Fact]
    public void TestImmediateSettingsApplication()
    {
        string tmpFile = Path.Combine(Path.GetTempPath(), $"settings_test_{Guid.NewGuid():N}.json");
        try
        {
            var svc = new SettingsService(tmpFile);
            Assert.Equal("guanfu", svc.Current.LastEntry);

            string? changedEntry = null;
            svc.DefaultEntryChanged += entry => changedEntry = entry;

            bool? changedMute = null;
            svc.AudioMuteDefaultChanged += mute => changedMute = mute;

            // 1. 更改新标签页默认渠道服：立即触发事件
            svc.SetDefaultEntry("4399");
            Assert.Equal("4399", changedEntry);
            Assert.Equal("4399", svc.Current.LastEntry);

            // 2. 更改新标签页静音默认项：立即触发事件
            svc.SetMuteNew(true);
            Assert.True(changedMute);
            Assert.True(svc.Current.MuteNew);

            // 3. 记录与遗忘最近关闭
            svc.RememberClosedTab(new ClosedTabRecord
            {
                Slot = 3,
                EntryId = "4399",
                Nick = "主公",
                ClosedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            });

            Assert.Single(svc.Current.ClosedTabs);
            Assert.Equal(3, svc.Current.ClosedTabs[0].Slot);

            svc.ForgetClosedTab(3);
            Assert.Empty(svc.Current.ClosedTabs);

            // 4. 验证微端版本与组件版本动态汇报
            Assert.Equal(ClientVersionInfo.DisplayVersion, svc.ClientVersion);
            Assert.False(string.IsNullOrEmpty(svc.RunningDaxiaochaoVersion));
            Assert.False(string.IsNullOrEmpty(svc.RunningJinnangdaiVersion));

            bool versionChangedFired = false;
            svc.ComponentVersionsChanged += () => versionChangedFired = true;

            svc.UpdateComponentVersion("daxiaochao", "1.20.0");
            Assert.Equal("1.20.0", svc.RunningDaxiaochaoVersion);
            Assert.True(versionChangedFired);

            versionChangedFired = false;
            svc.UpdateComponentVersion("jinnangdai", "2.0.0");
            Assert.Equal("2.0.0", svc.RunningJinnangdaiVersion);
            Assert.True(versionChangedFired);

            // 5. 验证槽位计数与退出自动重置
            int s1 = svc.GetNextSlot();
            int s2 = svc.GetNextSlot();
            int s3 = svc.GetNextSlot();
            Assert.Equal(1, s1);
            Assert.Equal(2, s2);
            Assert.Equal(3, s3);

            svc.ResetSlotCounter();
            int sAfterReset = svc.GetNextSlot();
            Assert.Equal(4, sAfterReset); // Active slots cannot be reused by another window.
            svc.ReleaseSlot(s1);
            svc.ResetSlotCounter();
            Assert.Equal(1, svc.GetNextSlot());

            // 6. 权限默认拒绝。
            Assert.False(svc.Current.PermCamera);
            Assert.False(svc.Current.PermMicrophone);
            Assert.False(svc.Current.PermGeolocation);
            Assert.False(svc.Current.PermNotifications);
            Assert.False(svc.Current.PermClipboard);

            // 7. 验证权限动态更新与持久化
            svc.UpdatePermissions(camera: true, microphone: false, geolocation: false, notifications: true, clipboard: false);
            Assert.True(svc.Current.PermCamera);
            Assert.False(svc.Current.PermMicrophone);
            Assert.False(svc.Current.PermGeolocation);
            Assert.True(svc.Current.PermNotifications);
            Assert.False(svc.Current.PermClipboard);
        }
        finally
        {
            if (File.Exists(tmpFile)) File.Delete(tmpFile);
        }
    }
}
