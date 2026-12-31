using System;
using System.Collections.Generic;

namespace Jinnangdai.Common.Models;

public enum ClientUpdateChannel
{
    Stable,
    Beta,
    Dev
}

public enum GameViewportMode
{
    Disabled,
    SmartMatch,
    Manual
}

public class ShellSettings
{
    public string UiStyle { get; set; } = "HeroUI";
    public string UiThemeMode { get; set; } = "System";
    public bool UiAnimationsEnabled { get; set; } = true;
    public string TabActionLayout { get; set; } = "Grouped";
    public bool HardwareAccelerationEnabled { get; set; } = true;
    public bool StaggeredTabLoadingEnabled { get; set; } = true;
    public bool BackgroundMemoryOptimizationEnabled { get; set; } = true;
    public bool WeakNetworkAutoModeEnabled { get; set; } = true;
    public bool DirectedAccelerationEnabled { get; set; }
    public bool DirectedAccelerationDisclaimerAccepted { get; set; }
    // Watt Toolkit's published default SOCKS5 listener port. Keep the
    // setting editable for installations that have changed it, but do not
    // enable acceleration until the local listener passes a SOCKS5 probe.
    public int WattLocalSocks5Port { get; set; } = 8868;
    public bool PublicGithubReleaseMirrorEnabled { get; set; }
    public bool PublicGithubReleaseMirrorDisclaimerAccepted { get; set; }
    public bool Restore { get; set; } = true;
    public bool ConfirmClose { get; set; } = true;
    public bool MuteNew { get; set; } = false;
    public bool Manager { get; set; } = true;
    public bool Stats { get; set; } = true;
    public bool AutoUpdateBuiltInPlugins { get; set; } = true;
    public bool ShellMarketplaceEnabled { get; set; }
    public ClientUpdateChannel UpdateChannel { get; set; } = ClientUpdateChannel.Stable;
    public GameViewportMode GameViewportMode { get; set; } = GameViewportMode.SmartMatch;
    public double ExperimentalGameViewportScale { get; set; } = 1.0;
    public bool GameViewportHandlesVisible { get; set; }
    public string LastSettingsSection { get; set; } = "General";
    public BattleBackgroundSettings BattleBackground { get; set; } = new();
    public LobbyBackgroundSettings LobbyBackground { get; set; } = new();
    public string LastEntry { get; set; } = "guanfu";
    public string? PreferredProvider { get; set; } = null;
    public int NextSlot { get; set; } = 1;
    public List<ClosedTabRecord> ClosedTabs { get; set; } = new();
    public List<ClosedTabRecord> LastSessionTabs { get; set; } = new();
    public int LastSelectedSlot { get; set; }
    public List<string> DisabledPlugins { get; set; } = new();
    public List<string> RemovedPlugins { get; set; } = new();
    public WindowBounds? WindowBounds { get; set; }

    public bool PermCamera { get; set; } = false;
    public bool PermMicrophone { get; set; } = false;
    public bool PermGeolocation { get; set; } = false;
    public bool PermNotifications { get; set; } = false;
    public bool PermClipboard { get; set; } = false;
}

public class WindowBounds
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
