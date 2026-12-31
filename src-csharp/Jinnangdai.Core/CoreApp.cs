using System;
using System.IO;
using Jinnangdai.Common;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Core;

public class CoreApp : ICoreApp
{
    public static CoreApp? Current { get; private set; }

    public string Version => ClientVersionInfo.DisplayVersion;
    public string ClientVersion => ClientVersionInfo.DisplayVersion;
    public string Codename => "Zephyr";

    public CredentialStore Credentials { get; private set; } = null!;
    public PluginStore Plugins { get; private set; } = null!;
    public MarketplaceInstallStore Marketplace { get; private set; } = null!;
    public AccountPreferenceStore AccountPreferences { get; private set; } = null!;
    public GmRequestHost GmRequests { get; private set; } = null!;
    public GmStorageHost GmStorage { get; private set; } = null!;
    public SharedAssetCache SharedAssets { get; private set; } = null!;
    public BackgroundMediaStore BackgroundMedia { get; private set; } = null!;
    public SettingsService Settings { get; private set; } = null!;
    public ScriptInjector Injector { get; private set; } = null!;
    public BuiltInPluginUpdateService BuiltInPluginUpdates { get; private set; } = null!;
    public NetworkResilienceController NetworkResilience { get; private set; } = null!;

    public bool HardwareAccelerationEnabled { get; private set; } = true;

    public string BaseDirectory { get; private set; } = string.Empty;
    internal bool DebugMode { get; private set; }

    public void Initialize(string baseDirectory, string[] args)
    {
        Current = this;
        BaseDirectory = baseDirectory;
        DebugMode = LaunchOptions.IsDebug(args);

        Settings = SettingsService.Instance;
        NetworkResilience = new NetworkResilienceController();
        NetworkResilience.SetEnabled(Settings.Current.WeakNetworkAutoModeEnabled);
        NetworkResilience.Changed += snapshot => Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("network-mode",
            $"phase={snapshot.Phase}; failures={snapshot.ConsecutiveFailures}; host={snapshot.LastHost ?? "unknown"}; reason={snapshot.LastReason ?? "none"}",
            level: snapshot.Phase == NetworkResiliencePhase.Degraded ? Jinnangdai.Common.Diagnostics.DiagnosticLevel.Warning : Jinnangdai.Common.Diagnostics.DiagnosticLevel.Info);
        Settings.PerformanceSettingsChanged += () => NetworkResilience.SetEnabled(Settings.Current.WeakNetworkAutoModeEnabled);
        HardwareAccelerationEnabled = !Jinnangdai.Common.Runtime.ClientLaunchContext.Current.GpuFallback &&
            !Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice &&
            (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DiagnosticGpu ?? Settings.Current.HardwareAccelerationEnabled);
        bool serializeBrowserWork = Settings.Current.StaggeredTabLoadingEnabled || Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice;
        TabWorkScheduler.Startup.SetEnabled(serializeBrowserWork);
        TabWorkScheduler.Injection.SetEnabled(serializeBrowserWork);
        Credentials = new CredentialStore();
        Plugins = new PluginStore();
        Marketplace = new MarketplaceInstallStore();
        AccountPreferences = new AccountPreferenceStore();
        GmRequests = new GmRequestHost();
        GmStorage = new GmStorageHost();
        if (Settings.Current.Manager) _ = Task.Run(() =>
        {
            try { GmStorage.SynchronizeAuthorizations(Credentials); }
            catch (Exception ex) { Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("authorization-migration", ex.GetType().Name); }
        });
        SharedAssets = new SharedAssetCache();
        BackgroundMedia = new BackgroundMediaStore();
        BackgroundMedia.Retain(Settings.Current.BattleBackground.AssetId);
        Settings.BattleBackgroundChanged += background => BackgroundMedia.Retain(background.AssetId);
        BackgroundMedia.RetainFor("lobby", Settings.Current.LobbyBackground.AssetId);
        Settings.LobbyBackgroundChanged += background => BackgroundMedia.RetainFor("lobby", background.AssetId);
        Injector = new ScriptInjector(baseDirectory);
        BuiltInPluginUpdates = new BuiltInPluginUpdateService();
        BuiltInPluginUpdates.PayloadStaged += Injector.InvalidateBundles;
    }

    public void ConfigureSessionCache(Jinnangdai.Common.Runtime.SessionCacheManager? sessionCache)
        => Injector?.ConfigureSessionCache(sessionCache);

}
