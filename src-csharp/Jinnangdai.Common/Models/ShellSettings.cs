using System;
using System.Collections.Generic;

namespace Jinnangdai.Common.Models;

public enum GameViewportMode
{
    Disabled,
    SmartMatch,
    Manual
}

public class ShellSettings
{
    public bool Restore { get; set; } = true;
    public bool ConfirmClose { get; set; } = true;
    public bool MuteNew { get; set; } = false;
    public bool Manager { get; set; } = true;
    public bool Stats { get; set; } = true;
    public bool AutoUpdateBuiltInPlugins { get; set; } = true;
    public GameViewportMode GameViewportMode { get; set; } = GameViewportMode.Disabled;
    public double ExperimentalGameViewportScale { get; set; } = 1.0;
    public string LastEntry { get; set; } = "guanfu";
    public string? PreferredProvider { get; set; } = null;
    public int NextSlot { get; set; } = 1;
    public List<ClosedTabRecord> ClosedTabs { get; set; } = new();
    public List<string> DisabledPlugins { get; set; } = new();
    public List<string> RemovedPlugins { get; set; } = new();
    public WindowBounds? WindowBounds { get; set; }

    // 剪贴板默认允许；缺少字段的旧配置沿用默认值，显式 false 仍被保留。
    public bool PermCamera { get; set; } = false;
    public bool PermMicrophone { get; set; } = false;
    public bool PermGeolocation { get; set; } = false;
    public bool PermNotifications { get; set; } = false;
    public bool PermClipboard { get; set; } = true;
}

public class WindowBounds
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
