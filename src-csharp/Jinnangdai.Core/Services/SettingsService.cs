using System;
using System.IO;
using System.Text.Json;
using Jinnangdai.Common;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Storage;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;

namespace Jinnangdai.Core.Services;

public class SettingsService
{
    private static SettingsService? _instance;
    public static SettingsService Instance => _instance ??= new SettingsService();

    private readonly string _settingsPath;
    private readonly object _lock = new();
    private readonly DurableJsonFile<ShellSettings> _storage;
    private ShellSettings? _committed, _pending;
    public StorageHealth ReadHealth => _storage.Health;
    private readonly HashSet<int> _leasedSlots = new();
    private readonly Dictionary<int, int> _displaySlots = new();
    public int LeaseDisplaySlot(int identity, int preferred = 0)
    {
        lock (_lock)
        {
            if (_displaySlots.TryGetValue(identity, out int existing)) return existing;
            int number = preferred > 0 && !_displaySlots.ContainsValue(preferred) ? preferred : 1;
            while (_displaySlots.ContainsValue(number)) number++;
            return _displaySlots[identity] = number;
        }
    }
    public bool IsSlotLeased(int slot) { lock (_lock) return _leasedSlots.Contains(slot); }
    public ClosedTabRecord? FindSession(int slot)
    {
        lock (_lock) return Current.LastSessionTabs.Concat(Current.ClosedTabs).FirstOrDefault(t => t.Slot == slot);
    }
    public void ClearClosedTabs()
    {
        lock (_lock) { Current.ClosedTabs.Clear(); if (!Save()) return; }
        SettingsChanged?.Invoke(Current);
    }
    private readonly Dictionary<string, List<ClosedTabRecord>> _windowSessions = new();
    private readonly Dictionary<int, ClosedTabRecord> _pendingStartupTabs = new();
    private bool _startupSessionClaimed;
    public event Action? PerformanceSettingsChanged;
    public event Action<bool, int, bool>? DirectedAccelerationSettingsChanged;

    public void SetHardwareAcceleration(bool enabled) => Update(s => s.HardwareAccelerationEnabled = enabled);
    public void SetStaggeredTabLoading(bool enabled)
    {
        Update(s => s.StaggeredTabLoadingEnabled = enabled);
        bool serializeBrowserWork = enabled || Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice;
        TabWorkScheduler.Startup.SetEnabled(serializeBrowserWork);
        TabWorkScheduler.Injection.SetEnabled(serializeBrowserWork);
        PerformanceSettingsChanged?.Invoke();
    }
    public void SetBackgroundMemoryOptimization(bool enabled)
    {
        Update(s => s.BackgroundMemoryOptimizationEnabled = enabled);
        PerformanceSettingsChanged?.Invoke();
    }
    public void SetWeakNetworkAutoMode(bool enabled)
    {
        Update(s => s.WeakNetworkAutoModeEnabled = enabled);
        PerformanceSettingsChanged?.Invoke();
    }
    public bool SetDirectedAcceleration(bool enabled, int wattLocalSocks5Port, bool disclaimerAccepted)
    {
        if (wattLocalSocks5Port is < 0 or > 65535 || enabled && (wattLocalSocks5Port == 0 || !disclaimerAccepted)) return false;
        lock (_lock)
        {
            if (Current.DirectedAccelerationEnabled == enabled && Current.WattLocalSocks5Port == wattLocalSocks5Port &&
                Current.DirectedAccelerationDisclaimerAccepted == disclaimerAccepted) return true;
            Current.DirectedAccelerationEnabled = enabled;
            Current.WattLocalSocks5Port = wattLocalSocks5Port;
            Current.DirectedAccelerationDisclaimerAccepted = disclaimerAccepted;
            if (!Save()) return false;
        }
        DirectedAccelerationSettingsChanged?.Invoke(enabled, wattLocalSocks5Port, disclaimerAccepted);
        SettingsChanged?.Invoke(Current);
        return true;
    }
    public bool SetPublicGithubReleaseMirror(bool enabled, bool disclaimerAccepted)
    {
        if (enabled && !disclaimerAccepted) return false;
        lock (_lock)
        {
            if (Current.PublicGithubReleaseMirrorEnabled == enabled &&
                Current.PublicGithubReleaseMirrorDisclaimerAccepted == disclaimerAccepted) return true;
            Current.PublicGithubReleaseMirrorEnabled = enabled;
            Current.PublicGithubReleaseMirrorDisclaimerAccepted = disclaimerAccepted;
            if (!Save()) return false;
        }
        SettingsChanged?.Invoke(Current);
        return true;
    }

    /// <summary>Persists consent to the shared first-use disclosure for both optional acceleration routes.</summary>
    public bool AcceptAccelerationDisclaimer()
    {
        bool directedChanged;
        lock (_lock)
        {
            directedChanged = !Current.DirectedAccelerationDisclaimerAccepted;
            if (!directedChanged && Current.PublicGithubReleaseMirrorDisclaimerAccepted) return true;
            Current.DirectedAccelerationDisclaimerAccepted = true;
            Current.PublicGithubReleaseMirrorDisclaimerAccepted = true;
            if (!Save()) return false;
        }
        if (directedChanged)
            DirectedAccelerationSettingsChanged?.Invoke(Current.DirectedAccelerationEnabled,
                Current.WattLocalSocks5Port, Current.DirectedAccelerationDisclaimerAccepted);
        SettingsChanged?.Invoke(Current);
        return true;
    }
    public void ReleaseSlot(int slot) { lock (_lock) { _leasedSlots.Remove(slot); _displaySlots.Remove(slot); } }
    private bool _legacyViewportSettingMigrated;
    private bool _wattPortDefaultMigrated;
    public ShellSettings Current { get; private set; }

    public string ClientVersion => ClientVersionInfo.DisplayVersion;
    public string RunningDaxiaochaoVersion { get; private set; } = "未运行";
    public string RunningJinnangdaiVersion { get; private set; } = "未运行";
    public string? LastPersistenceError { get; private set; }

    public event Action<ShellSettings>? SettingsChanged;
    public event Action<string>? DefaultEntryChanged;
    public event Action<string?>? PreferredProviderChanged;
    public event Action<bool>? AudioMuteDefaultChanged;
    public event Action<bool>? AutoUpdateBuiltInPluginsChanged;
    public event Action<GameViewportMode>? ExperimentalGameViewportModeChanged;
    public event Action<double>? ExperimentalGameViewportScaleChanged;
    public event Action<double>? ExperimentalGameViewportScalePreviewed;
    public event Action? ExperimentalGameViewportScalePreviewCancelled;
    public event Action<bool>? GameViewportHandlesVisibleChanged;
    public void SetGameViewportHandlesVisible(bool visible)
    {
        lock (_lock)
        {
            if (Current.GameViewportHandlesVisible == visible) return;
            Current.GameViewportHandlesVisible = visible;
            if (!Save()) return;
        }
        GameViewportHandlesVisibleChanged?.Invoke(visible);
        SettingsChanged?.Invoke(Current);
    }
    public bool HasPendingSave => _pending != null;
    public string?[] BackgroundAssetsToRetain
    {
        get { lock (_lock) return [Current.BattleBackground.AssetId, Current.LobbyBackground.AssetId, _pending?.BattleBackground.AssetId, _pending?.LobbyBackground.AssetId]; }
    }
    public event Action<BattleBackgroundSettings>? BattleBackgroundChanged;
    public void RefreshBattleBackgroundPreview() => BattleBackgroundChanged?.Invoke(Current.BattleBackground);
    public event Action<LobbyBackgroundSettings>? LobbyBackgroundChanged;
    public SettingsPersistenceState Persistence { get; private set; } = new("loaded", null, Array.Empty<string>());
    public event Action<SettingsPersistenceState>? PersistenceChanged;
    public event Action? RequestLogoutAll;
    public event Action<string, bool>? RequestSwitchActiveTab;
    public event Action? PluginsStateChanged;
    public event Action? ComponentVersionsChanged;

    public SettingsService(string? customPath = null)
    {
        if (string.IsNullOrEmpty(customPath))
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userDir = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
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

        _storage = new(_settingsPath, ParseSettings);
        Current = _storage.Read(() => new ShellSettings());
        LastPersistenceError = _storage.Error;
        DateTimeOffset? savedAt = null;
        if (_storage.Health is StorageHealth.Valid or StorageHealth.Recovered)
        {
            try { if (File.Exists(_settingsPath)) savedAt = new DateTimeOffset(File.GetLastWriteTimeUtc(_settingsPath)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Persistence = new(LastPersistenceError != null ? "failed" : _storage.Health == StorageHealth.Missing ? "defaults" : "loaded",
            savedAt, Array.Empty<string>(), LastPersistenceError);
        DiagnosticLog.Write("settings-load", LastPersistenceError == null ? "配置读取完成" : "配置读取失败：" + LastPersistenceError,
            level: LastPersistenceError == null ? DiagnosticLevel.Success : DiagnosticLevel.Error);
        Current.NextSlot = Math.Max(1, Current.NextSlot);
        _committed = Clone(Current);
        if (_legacyViewportSettingMigrated || _wattPortDefaultMigrated) Save();
    }

    public void Update(Action<ShellSettings> updateAction)
    {
        lock (_lock)
        {
            _pending = null;
            updateAction(Current);
            if (!Save()) return;
        }
        SettingsChanged?.Invoke(Current);
    }

    public void SetDefaultEntry(string entryId)
    {
        lock (_lock)
        {
            if (Current.LastEntry == entryId) return;
            Current.LastEntry = entryId;
            if (!Save()) return;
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
            if (!Save()) return;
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
            if (!Save()) return;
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
            if (!Save()) return;
        }
        AutoUpdateBuiltInPluginsChanged?.Invoke(enabled);
        SettingsChanged?.Invoke(Current);
    }

    public void SetClientUpdateChannel(ClientUpdateChannel channel)
    {
        if (!Enum.IsDefined(channel)) channel = ClientUpdateChannel.Stable;
        lock (_lock)
        {
            if (Current.UpdateChannel == channel) return;
            Current.UpdateChannel = channel;
            if (!Save()) return;
        }
        SettingsChanged?.Invoke(Current);
    }

    public void SetExperimentalGameViewportMode(GameViewportMode mode)
    {
        if (!Enum.IsDefined(mode)) mode = GameViewportMode.SmartMatch;
        lock (_lock)
        {
            if (Current.GameViewportMode == mode) return;
            Current.GameViewportMode = mode;
            if (!Save()) return;
        }
        ExperimentalGameViewportModeChanged?.Invoke(mode);
        SettingsChanged?.Invoke(Current);
    }

    public void PreviewExperimentalGameViewportScale(double scale) =>
        ExperimentalGameViewportScalePreviewed?.Invoke(GameViewportFit.NormalizeScale(scale));

    public void CancelExperimentalGameViewportScalePreview() =>
        ExperimentalGameViewportScalePreviewCancelled?.Invoke();

    public void SetExperimentalGameViewportScale(double scale)
    {
        double normalized = GameViewportFit.NormalizeScale(scale);
        lock (_lock)
        {
            if (Current.ExperimentalGameViewportScale != normalized)
            {
                Current.ExperimentalGameViewportScale = normalized;
                if (!Save()) return;
            }
        }
        ExperimentalGameViewportScaleChanged?.Invoke(normalized);
        SettingsChanged?.Invoke(Current);
    }

    public void TriggerLogoutAll()
    {
        RequestLogoutAll?.Invoke();
    }

    public bool SetBattleBackground(bool enabled, string? assetId) => SetBattleBackground(enabled, assetId, selectCustom: false);

    public bool ApplyBattleBackground(string assetId)
    {
        ArgumentNullException.ThrowIfNull(assetId);
        return SetBattleBackground(true, assetId, selectCustom: true);
    }

    private bool SetBattleBackground(bool enabled, string? assetId, bool selectCustom)
    {
        if (assetId != null && !Caching.BackgroundMediaStore.ValidId(assetId)) throw new ArgumentException("背景资源标识无效。");
        BattleBackgroundSettings next;
        lock (_lock)
        {
            var previous = Current.BattleBackground ?? new();
            if (enabled && assetId == null) throw new ArgumentException("请先选择背景文件。");
            var choice = selectCustom ? new BattleBackgroundChoice("custom") :
                !enabled && previous.Choice?.Kind == "custom" ? null : previous.Choice;
            if (previous.Enabled == enabled && previous.AssetId == assetId && previous.Choice == choice) return true;
            next = new(enabled, assetId, checked(previous.Revision + 1), choice);
            Current.BattleBackground = next;
            if (!Save()) return false;
        }
        BattleBackgroundChanged?.Invoke(next);
        SettingsChanged?.Invoke(Current);
        return true;
    }

    public bool SetBattleBackgroundChoice(BattleBackgroundChoice choice, long expectedRevision)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (!choice.IsValid) throw new ArgumentException("背景选择无效。", nameof(choice));
        BattleBackgroundSettings next;
        lock (_lock)
        {
            var previous = Current.BattleBackground;
            if (previous.Revision != expectedRevision ||
                choice.Kind == "custom" && (!previous.Enabled || previous.AssetId == null)) return false;
            if (previous.Choice == choice) return true;
            next = previous with { Choice = choice, Revision = checked(previous.Revision + 1) };
            Current.BattleBackground = next;
            if (!Save()) return false;
        }
        BattleBackgroundChanged?.Invoke(next);
        SettingsChanged?.Invoke(Current);
        return true;
    }

    public bool SetLobbyBackground(bool enabled, string? assetId)
    {
        if (assetId != null && !Caching.BackgroundMediaStore.ValidId(assetId)) throw new ArgumentException("大厅背景资源标识无效。");
        if (enabled && assetId == null) throw new ArgumentException("请先选择大厅背景文件。");
        LobbyBackgroundSettings next;
        lock (_lock)
        {
            var previous = Current.LobbyBackground;
            if (previous.Enabled == enabled && previous.AssetId == assetId) return true;
            next = new(enabled, assetId, checked(previous.Revision + 1));
            Current.LobbyBackground = next;
            if (!Save()) return false;
        }
        LobbyBackgroundChanged?.Invoke(next);
        SettingsChanged?.Invoke(Current);
        return true;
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
            if (tab.HasConfirmedIdentity == false && string.IsNullOrWhiteSpace(tab.Account)) { Save(); return; }
            Current.ClosedTabs.Insert(0, tab);
            if (Current.ClosedTabs.Count > 12)
            {
                Current.ClosedTabs.RemoveRange(12, Current.ClosedTabs.Count - 12);
            }
            if (!Save()) return;
        }
        SettingsChanged?.Invoke(Current);
    }

    public IReadOnlyList<ClosedTabRecord> GetClosedTabs()
    {
        lock (_lock)
        {
            return Current.ClosedTabs.Where(tab => !_leasedSlots.Contains(tab.Slot)).ToList().AsReadOnly();
        }
    }

    public void ForgetClosedTab(int slot)
    {
        lock (_lock)
        {
            int removed = Current.ClosedTabs.RemoveAll(x => x.Slot == slot);
            if (removed > 0)
            {
                if (!Save()) return;
            }
        }
        SettingsChanged?.Invoke(Current);
    }

    public int GetNextSlot(int? preferredSlot = null)
    {
        lock (_lock)
        {
            if (ReadHealth == StorageHealth.Blocked) throw new IOException("配置损坏，无法安全分配账号槽位：" + LastPersistenceError);
            int slot;
            if (preferredSlot is > 0 && !_leasedSlots.Contains(preferredSlot.Value)) slot = preferredSlot.Value;
            else
            {
                slot = Math.Max(1, Current.NextSlot);
                var identities = Current.LastSessionTabs.Concat(Current.ClosedTabs).Select(t => t.Slot).ToHashSet();
                while (_leasedSlots.Contains(slot) || identities.Contains(slot) || HasPersistentProfile(slot)) slot = checked(slot + 1);
            }
            Current.NextSlot = Math.Max(Current.NextSlot, checked(slot + 1));
            if (!Save()) throw new IOException("账号槽位未保存：" + LastPersistenceError);
            _leasedSlots.Add(slot);
            return slot;
        }
    }

    private bool HasPersistentProfile(int slot)
    {
        string root = Path.GetDirectoryName(Path.GetFullPath(_settingsPath))!;
        return Directory.Exists(Path.Combine(root, "containers", $"slot_{slot}")) ||
            Directory.Exists(Path.Combine(root, "browser-profiles", "EBWebView", $"slot-{slot}")) ||
            Directory.Exists(Path.Combine(root, "browser-profiles", $"slot-{slot}"));
    }

    public IReadOnlyList<ClosedTabRecord> ClaimStartupSession()
    {
        lock (_lock)
        {
            if (_startupSessionClaimed) return Array.Empty<ClosedTabRecord>();
            _startupSessionClaimed = true;
            if (!Current.Restore) return Array.Empty<ClosedTabRecord>();
            var candidates = Current.LastSessionTabs.Count > 0 ? Current.LastSessionTabs : Current.ClosedTabs.Take(1);
            foreach (var tab in candidates.Where(t => t.CanRestore && t.Slot > 0 && !_leasedSlots.Contains(t.Slot)))
                _pendingStartupTabs.TryAdd(tab.Slot, tab);
            return _pendingStartupTabs.Values.Take(32).ToArray();
        }
    }

    public void SaveWindowSession(string windowId, IEnumerable<ClosedTabRecord> tabs, int selectedSlot)
    {
        lock (_lock)
        {
            var snapshot = tabs.ToList();
            _windowSessions[windowId] = snapshot;
            foreach (var tab in snapshot) _pendingStartupTabs.Remove(tab.Slot);
            Current.LastSessionTabs = WindowSessionSnapshot();
            if (selectedSlot > 0) Current.LastSelectedSlot = selectedSlot;
            Save();
        }
    }

    private List<ClosedTabRecord> WindowSessionSnapshot() => _windowSessions.Values.SelectMany(t => t)
        .Concat(_pendingStartupTabs.Values).DistinctBy(t => t.Slot).ToList();

    public void CloseWindowSession(string windowId)
    {
        lock (_lock)
        {
            _windowSessions.Remove(windowId);
            // Keep the final window's last snapshot for the next application launch.
            if (_windowSessions.Count > 0)
            {
                Current.LastSessionTabs = WindowSessionSnapshot();
                Save();
            }
        }
    }

    public void ResetSlotCounter()
    {
        lock (_lock)
        {
            Current.NextSlot = 1;
            if (!Save()) return;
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
            if (!Save()) return;
        }
        SettingsChanged?.Invoke(Current);
    }

    private ShellSettings ParseSettings(string json)
    {
    var settings = JsonSerializer.Deserialize<ShellSettings>(json) ?? throw new InvalidDataException("配置内容为空。");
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
    if (!Enum.IsDefined(settings.UpdateChannel)) settings.UpdateChannel = ClientUpdateChannel.Stable;
    // HeroUI is now the only supported shell style. Keep the JSON field
    // for backward compatibility and migrate old/unknown values.
    if (!string.Equals(settings.UiStyle, "HeroUI", StringComparison.OrdinalIgnoreCase)) settings.UiStyle = "HeroUI";
    if (settings.UiThemeMode is not ("System" or "Light" or "Dark")) settings.UiThemeMode = "System";
    settings.LastSessionTabs ??= new();
    if (settings.WattLocalSocks5Port is < 1 or > 65535)
    {
        settings.WattLocalSocks5Port = WattSocks5TlsRelay.DefaultLocalPort;
        _wattPortDefaultMigrated = true;
        settings.DirectedAccelerationEnabled = false;
    }
    if (!settings.DirectedAccelerationDisclaimerAccepted)
        settings.DirectedAccelerationEnabled = false;
    if (!settings.PublicGithubReleaseMirrorDisclaimerAccepted)
        settings.PublicGithubReleaseMirrorEnabled = false;
    settings.ClosedTabs ??= new();
    settings.ClosedTabs.RemoveAll(t => t.Slot <= 0 || t.HasConfirmedIdentity == false && string.IsNullOrWhiteSpace(t.Account) ||
        t.HasConfirmedIdentity == null && t.ClosedAt == 0 && string.IsNullOrWhiteSpace(t.Nick) && string.IsNullOrWhiteSpace(t.Account));
    settings.DisabledPlugins ??= new();
    settings.RemovedPlugins ??= new();
    var background = settings.BattleBackground ?? new();
    if (background.AssetId != null && !Caching.BackgroundMediaStore.ValidId(background.AssetId)) background = new();
    settings.BattleBackground = background with { Enabled = background.Enabled && background.AssetId != null, Revision = Math.Max(0, background.Revision),
        Choice = background.Choice is { IsValid: true } choice && (choice.Kind != "custom" || background.Enabled && background.AssetId != null) ? choice : null };
    var lobby = settings.LobbyBackground ?? new();
    if (lobby.AssetId != null && !Caching.BackgroundMediaStore.ValidId(lobby.AssetId)) lobby = new();
    settings.LobbyBackground = lobby with { Enabled = lobby.Enabled && lobby.AssetId != null, Revision = Math.Max(0, lobby.Revision) };
    if (!Enum.IsDefined(settings.GameViewportMode)) settings.GameViewportMode = GameViewportMode.SmartMatch;
    settings.ExperimentalGameViewportScale = GameViewportFit.NormalizeScale(settings.ExperimentalGameViewportScale);
    return settings;
    }

    private static ShellSettings Clone(ShellSettings settings) => JsonSerializer.Deserialize<ShellSettings>(JsonSerializer.Serialize(settings))!;

    public bool Save()
    {
        ShellSettings? retriedFrom = null;
        lock (_lock)
        {
            var candidate = _pending != null && JsonSerializer.Serialize(Current) == JsonSerializer.Serialize(_committed) ? _pending : Current;
            bool retry = ReferenceEquals(candidate, _pending);
            string[] changed = SettingsPersistenceState.DetectChanges(_committed, candidate);
            Persistence = new("saving", Persistence.SavedAt, changed);
            if (changed.Length > 0) DiagnosticLog.Write("settings-save", "正在写入配置 · " + string.Join(", ", changed));
            PersistenceChanged?.Invoke(Persistence);
            try
            {
                _storage.Write(candidate);
                if (retry) retriedFrom = _committed;
                Current = candidate;
                _committed = Clone(candidate);
                _pending = null;
                LastPersistenceError = null;
            }
            catch (Exception ex)
            {
                _pending = Clone(candidate);
                Current = Clone(_committed ?? new ShellSettings());
                LastPersistenceError = ex.Message;
                Persistence = new("failed", Persistence.SavedAt, changed, ex.Message);
                DiagnosticLog.Write("settings-save", "配置写入失败，保留待重试修改 · " + ex.Message, level: DiagnosticLevel.Error);
                PersistenceChanged?.Invoke(Persistence);
                return false;
            }
            Persistence = new("saved", DateTimeOffset.Now, changed);
            if (changed.Length > 0 || retry) DiagnosticLog.Write("settings-save", "配置已保存" + (retry ? " · 重试成功" : "") + " · " + string.Join(", ", changed), level: DiagnosticLevel.Success);
            PersistenceChanged?.Invoke(Persistence);
        }
        if (retriedFrom != null) NotifyRetriedSettings(retriedFrom);
        return true;
    }

    private void NotifyRetriedSettings(ShellSettings previous)
    {
        if (previous.DirectedAccelerationEnabled != Current.DirectedAccelerationEnabled ||
            previous.WattLocalSocks5Port != Current.WattLocalSocks5Port ||
            previous.DirectedAccelerationDisclaimerAccepted != Current.DirectedAccelerationDisclaimerAccepted)
            DirectedAccelerationSettingsChanged?.Invoke(Current.DirectedAccelerationEnabled,
                Current.WattLocalSocks5Port, Current.DirectedAccelerationDisclaimerAccepted);
        if (previous.LastEntry != Current.LastEntry) DefaultEntryChanged?.Invoke(Current.LastEntry);
        if (previous.PreferredProvider != Current.PreferredProvider) PreferredProviderChanged?.Invoke(Current.PreferredProvider);
        if (previous.MuteNew != Current.MuteNew) AudioMuteDefaultChanged?.Invoke(Current.MuteNew);
        if (previous.AutoUpdateBuiltInPlugins != Current.AutoUpdateBuiltInPlugins) AutoUpdateBuiltInPluginsChanged?.Invoke(Current.AutoUpdateBuiltInPlugins);
        if (previous.GameViewportMode != Current.GameViewportMode) ExperimentalGameViewportModeChanged?.Invoke(Current.GameViewportMode);
        if (previous.ExperimentalGameViewportScale != Current.ExperimentalGameViewportScale) ExperimentalGameViewportScaleChanged?.Invoke(Current.ExperimentalGameViewportScale);
        if (previous.GameViewportHandlesVisible != Current.GameViewportHandlesVisible) GameViewportHandlesVisibleChanged?.Invoke(Current.GameViewportHandlesVisible);
        if (previous.BattleBackground != Current.BattleBackground) BattleBackgroundChanged?.Invoke(Current.BattleBackground);
        if (previous.LobbyBackground != Current.LobbyBackground) LobbyBackgroundChanged?.Invoke(Current.LobbyBackground);
        if (previous.StaggeredTabLoadingEnabled != Current.StaggeredTabLoadingEnabled)
        {
            bool serializeBrowserWork = Current.StaggeredTabLoadingEnabled || Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice;
            TabWorkScheduler.Startup.SetEnabled(serializeBrowserWork);
            TabWorkScheduler.Injection.SetEnabled(serializeBrowserWork);
        }
        if (previous.StaggeredTabLoadingEnabled != Current.StaggeredTabLoadingEnabled ||
            previous.BackgroundMemoryOptimizationEnabled != Current.BackgroundMemoryOptimizationEnabled ||
            previous.WeakNetworkAutoModeEnabled != Current.WeakNetworkAutoModeEnabled)
            PerformanceSettingsChanged?.Invoke();
        SettingsChanged?.Invoke(Current);
    }
}
