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
    public GmRequestHost GmRequests { get; private set; } = null!;
    public GmStorageHost GmStorage { get; private set; } = null!;
    public SharedAssetCache SharedAssets { get; private set; } = null!;
    public BackgroundMediaStore BackgroundMedia { get; private set; } = null!;
    public SettingsService Settings { get; private set; } = null!;
    public ScriptInjector Injector { get; private set; } = null!;
    public BuiltInPluginUpdateService BuiltInPluginUpdates { get; private set; } = null!;

    public bool HardwareAccelerationEnabled { get; private set; } = true;

    public string BaseDirectory { get; private set; } = string.Empty;
    internal bool DebugMode { get; private set; }

    public void Initialize(string baseDirectory, string[] args)
    {
        Current = this;
        BaseDirectory = baseDirectory;
        DebugMode = LaunchOptions.IsDebug(args);

        Settings = SettingsService.Instance;
        Settings.DirectedAccelerationSettingsChanged += ConfigureDirectedAcceleration;
        ConfigureDirectedAcceleration(Settings.Current.DirectedAccelerationEnabled, Settings.Current.WattLocalSocks5Port,
            Settings.Current.DirectedAccelerationDisclaimerAccepted);
        HardwareAccelerationEnabled = !Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Compatibility &&
            (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DiagnosticGpu ?? Settings.Current.HardwareAccelerationEnabled);
        TabWorkScheduler.Startup.SetEnabled(Settings.Current.StaggeredTabLoadingEnabled);
        TabWorkScheduler.Injection.SetEnabled(Settings.Current.StaggeredTabLoadingEnabled);
        Credentials = new CredentialStore();
        Plugins = new PluginStore();
        Marketplace = new MarketplaceInstallStore();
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
        if (!Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic) BuiltInPluginUpdates.StartIfEnabled();
    }

    public void ConfigureSessionCache(Jinnangdai.Common.Runtime.SessionCacheManager? sessionCache)
        => Injector?.ConfigureSessionCache(sessionCache);

    private static void ConfigureDirectedAcceleration(bool enabled, int localPort, bool disclaimerAccepted)
    {
        var relay = enabled && disclaimerAccepted && localPort is >= 1 and <= 65535
            ? new WattSocks5TlsRelay(localPort)
            : null;
        DirectedTransport.Shared.ConfigureApprovedRelay(relay, relay != null);
    }
}
