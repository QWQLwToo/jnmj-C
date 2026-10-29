using System;
using System.IO;
using System.Text.Json;
using Jinnangdai.Common;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;

namespace Jinnangdai.Core.Services;

public class SettingsService
{
    private static SettingsService? _instance;
    public static SettingsService Instance => _instance ??= new SettingsService();

    private readonly string _settingsPath;
    private readonly object _lock = new();
    private bool _legacyViewportSettingMigrated;
    public ShellSettings Current { get; private set; }

    public string ClientVersion => ClientVersionInfo.DisplayVersion;
    public string RunningDaxiaochaoVersion { get; private set; } = "1.19.5";
    public string RunningJinnangdaiVersion { get; private set; } = "1.7.1";
    public string? LastPersistenceError { get; private set; }

    public event Action<ShellSettings>? SettingsChanged;
    public event Action<string>? DefaultEntryChanged;
    public event Action<string?>? PreferredProviderChanged;
    public event Action<bool>? AudioMuteDefaultChanged;
    public event Action<bool>? AutoUpdateBuiltInPluginsChanged;
    public event Action<GameViewportMode>? ExperimentalGameViewportModeChanged;
    public event Action<double>? ExperimentalGameViewportScaleChanged;
    public event Action? RequestLogoutAll;
    public event Action<string, bool>? RequestSwitchActiveTab;
    public event Action? PluginsStateChanged;
    public event Action? ComponentVersionsChanged;

    public SettingsService(string? customPath = null)
    {
        if (string.IsNullOrEmpty(customPath))
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userDir = Path.Combine(localAppData, "jinnangdai-micro");
            try { Directory.CreateDirectory(userDir); } catch { }
            _settingsPath = Path.Combine(userDir, "shell-settings.json");
        }
        else
        {
            _settingsPath = customPath;
            string? customDir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(customDir))
            {
                try { Directory.CreateDirectory(customDir); } catch { }
            }
        }

        Current = Load();
        // 关键生命周期：每次程序启动或重置时卡槽计数器从 1 开始
        Current.NextSlot = 1;
        if (_legacyViewportSettingMigrated) Save();
    }

    public void Update(Action<ShellSettings> updateAction)
    {
        lock (_lock)
        {
            updateAction(Current);
            Save();
        }
        SettingsChanged?.Invoke(Current);
    }

    public void SetDefaultEntry(string entryId)
    {
        lock (_lock)
        {
            if (Current.LastEntry == entryId) return;
            Current.LastEntry = entryId;
            Save();
        }
        DefaultEntryChanged?.Invoke(entryId);
        SettingsChanged?.Invoke(Current);
    }

    public void SetPreferredProvider(string? providerId)
    {
        lock (_lock)
        {
            if (Current.PreferredProvider == providerId) return;
            Current.PreferredProvider = providerId;
            Save();
        }
        PreferredProviderChanged?.Invoke(providerId);
        SettingsChanged?.Invoke(Current);
    }

    public void SetMuteNew(bool mute)
    {
        lock (_lock)
        {
            if (Current.MuteNew == mute) return;
            Current.MuteNew = mute;
            Save();
        }
        AudioMuteDefaultChanged?.Invoke(mute);
        SettingsChanged?.Invoke(Current);
    }

    public void SetAutoUpdateBuiltInPlugins(bool enabled)
    {
        lock (_lock)
        {
            if (Current.AutoUpdateBuiltInPlugins == enabled) return;
            Current.AutoUpdateBuiltInPlugins = enabled;
            Save();
        }
        AutoUpdateBuiltInPluginsChanged?.Invoke(enabled);
        SettingsChanged?.Invoke(Current);
    }

    public void SetExperimentalGameViewportMode(GameViewportMode mode)
    {
        if (!Enum.IsDefined(mode)) mode = GameViewportMode.Disabled;
        lock (_lock)
        {
            if (Current.GameViewportMode == mode) return;
            Current.GameViewportMode = mode;
            Save();
        }
        ExperimentalGameViewportModeChanged?.Invoke(mode);
        SettingsChanged?.Invoke(Current);
    }

    public void SetExperimentalGameViewportScale(double scale)
    {
        double normalized = GameViewportFit.NormalizeScale(scale);
        lock (_lock)
        {
            if (Current.ExperimentalGameViewportScale == normalized) return;
            Current.ExperimentalGameViewportScale = normalized;
            Save();
        }
        ExperimentalGameViewportScaleChanged?.Invoke(normalized);
        SettingsChanged?.Invoke(Current);
    }

    public void TriggerLogoutAll()
    {
        RequestLogoutAll?.Invoke();
    }

    public void TriggerSwitchActiveTab(string entryId, bool logout)
    {
        RequestSwitchActiveTab?.Invoke(entryId, logout);
    }

    public void TriggerPluginsStateChanged()
    {
        PluginsStateChanged?.Invoke();
    }

    public void UpdateComponentVersion(string component, string version)
    {
        if (string.IsNullOrWhiteSpace(component) || string.IsNullOrWhiteSpace(version)) return;
        bool changed = false;
        lock (_lock)
        {
            if (component.Equals("daxiaochao", StringComparison.OrdinalIgnoreCase))
            {
                if (RunningDaxiaochaoVersion != version)
                {
                    RunningDaxiaochaoVersion = version;
                    changed = true;
                }
            }
            else if (component.Equals("jinnangdai", StringComparison.OrdinalIgnoreCase))
            {
                if (RunningJinnangdaiVersion != version)
                {
                    RunningJinnangdaiVersion = version;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            ComponentVersionsChanged?.Invoke();
        }
    }

    public void RememberClosedTab(ClosedTabRecord tab)
    {
        lock (_lock)
        {
            Current.ClosedTabs.RemoveAll(x => x.Slot == tab.Slot);
            Current.ClosedTabs.Insert(0, tab);
            if (Current.ClosedTabs.Count > 12)
            {
                Current.ClosedTabs.RemoveRange(12, Current.ClosedTabs.Count - 12);
            }
            Save();
        }
        SettingsChanged?.Invoke(Current);
    }

    public IReadOnlyList<ClosedTabRecord> GetClosedTabs()
    {
        lock (_lock)
        {
            return Current.ClosedTabs.ToList().AsReadOnly();
        }
    }

    public void ForgetClosedTab(int slot)
    {
        lock (_lock)
        {
            int removed = Current.ClosedTabs.RemoveAll(x => x.Slot == slot);
            if (removed > 0)
            {
                Save();
            }
        }
        SettingsChanged?.Invoke(Current);
    }

    public int GetNextSlot()
    {
        lock (_lock)
        {
            int s = Current.NextSlot++;
            Save();
            return s;
        }
    }

    public void ResetSlotCounter()
    {
        lock (_lock)
        {
            Current.NextSlot = 1;
            Save();
        }
        SettingsChanged?.Invoke(Current);
    }

    public void UpdatePermissions(bool camera, bool microphone, bool geolocation, bool notifications, bool clipboard)
    {
        lock (_lock)
        {
            Current.PermCamera = camera;
            Current.PermMicrophone = microphone;
            Current.PermGeolocation = geolocation;
            Current.PermNotifications = notifications;
            Current.PermClipboard = clipboard;
            Save();
        }
        SettingsChanged?.Invoke(Current);
    }

    private ShellSettings Load()
    {
        lock (_lock)
        {
            if (!File.Exists(_settingsPath)) return new ShellSettings();
            try
            {
                string json = File.ReadAllText(_settingsPath);
                var settings = JsonSerializer.Deserialize<ShellSettings>(json) ?? new ShellSettings();
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                bool hasMode = root.ValueKind == JsonValueKind.Object && root.EnumerateObject()
                    .Any(property => property.Name.Equals(nameof(ShellSettings.GameViewportMode), StringComparison.OrdinalIgnoreCase));
                if (!hasMode && root.ValueKind == JsonValueKind.Object && root.EnumerateObject()
                    .FirstOrDefault(property => property.Name.Equals("ExperimentalGameViewportFit", StringComparison.OrdinalIgnoreCase)) is var legacy &&
                    legacy.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    settings.GameViewportMode = legacy.Value.GetBoolean() ? GameViewportMode.SmartMatch : GameViewportMode.Disabled;
                    _legacyViewportSettingMigrated = true;
                }
                if (!Enum.IsDefined(settings.GameViewportMode)) settings.GameViewportMode = GameViewportMode.Disabled;
                settings.ExperimentalGameViewportScale = GameViewportFit.NormalizeScale(settings.ExperimentalGameViewportScale);
                return settings;
            }
            catch { return new ShellSettings(); }
        }
    }

    public void Save()
    {
        lock (_lock)
        {
            try
            {
                string json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
                string? directory = Path.GetDirectoryName(_settingsPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                string tmp = $"{_settingsPath}.tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _settingsPath, true);
                LastPersistenceError = null;
            }
            catch (Exception ex)
            {
                LastPersistenceError = ex.Message;
            }
        }
    }
}
