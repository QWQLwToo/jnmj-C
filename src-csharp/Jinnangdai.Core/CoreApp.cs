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
    public GmRequestHost GmRequests { get; private set; } = null!;
    public GmStorageHost GmStorage { get; private set; } = null!;
    public SharedAssetCache SharedAssets { get; private set; } = null!;
    public SettingsService Settings { get; private set; } = null!;
    public ScriptInjector Injector { get; private set; } = null!;
    public BuiltInPluginUpdateService BuiltInPluginUpdates { get; private set; } = null!;

    public string BaseDirectory { get; private set; } = string.Empty;
    internal bool DebugMode { get; private set; }

    public void Initialize(string baseDirectory, string[] args)
    {
        Current = this;
        BaseDirectory = baseDirectory;
        DebugMode = LaunchOptions.IsDebug(args);

        Settings = SettingsService.Instance;
        Credentials = new CredentialStore();
        Plugins = new PluginStore();
        GmRequests = new GmRequestHost();
        GmStorage = new GmStorageHost();
        SharedAssets = new SharedAssetCache();
        Injector = new ScriptInjector(baseDirectory);
        BuiltInPluginUpdates = new BuiltInPluginUpdateService();
        BuiltInPluginUpdates.StartIfEnabled();
    }
}
