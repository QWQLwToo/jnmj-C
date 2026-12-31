using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private SettingsTerminalPanel? _statusTerminal;
    private SettingsTerminalDock? _statusDock;
    private RowDefinition? _settingsMainRow;
    private Button? _statusExpand;
    private string _lastSettingChange = "本次设置会话尚无修改";
    private static string SettingLabel(string field) => field switch
    {
        "UiThemeMode" => "颜色模式", "UiAnimationsEnabled" => "主题动画", "HardwareAccelerationEnabled" => "硬件加速",
        "StaggeredTabLoadingEnabled" => "错峰加载", "BackgroundMemoryOptimizationEnabled" => "后台内存优化",
        "WeakNetworkAutoModeEnabled" => "弱网自动模式",
        "Restore" => "启动恢复", "ConfirmClose" => "关闭确认", "MuteNew" => "新标签静音", "Manager" => "账号管理器",
        "Stats" => "统计", "AutoUpdateBuiltInPlugins" => "组件自动更新", "UpdateChannel" => "更新渠道",
        "GameViewportMode" => "游戏显示模式", "ExperimentalGameViewportScale" => "画面缩放", "GameViewportHandlesVisible" => "调整框显示",
        "BattleBackground" => "牌局背景", "LobbyBackground" => "大厅背景", "LastEntry" => "默认渠道", "PreferredProvider" => "默认扫码方式",
        "PermCamera" => "摄像头权限", "PermMicrophone" => "麦克风权限", "PermGeolocation" => "位置权限", "PermNotifications" => "通知权限",
        "PermClipboard" => "剪贴板权限", "DisabledPlugins" or "RemovedPlugins" => "脚本与插件", _ => "客户端设置"
    };

    private void OnPersistenceChanged(SettingsPersistenceState state)
    {
        QueueHeroRefresh();
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            if (state.ChangedFields.Length > 0) _lastSettingChange = string.Join("、", state.ChangedFields.Select(SettingLabel).Distinct());
            RefreshSaveStatus(); RefreshStatusTerminal();
        });
    }

    private void RecordStatus(string category, string message, bool error = false)
    {
        if (_closed) return;
        DiagnosticLog.Write(category, message, level: error ? DiagnosticLevel.Error : DiagnosticLevel.Info);
        RefreshStatusTerminal();
    }

    private void ToggleStatusTerminal()
    {
        if (_closed || _statusTerminal == null) return;
        _statusDock ??= new SettingsTerminalDock(this, _statusTerminal, OnTerminalDockChanged);
        _statusDock.Toggle();
        RefreshStatusTerminal();
    }

    private void OnTerminalDockChanged(bool insufficientSpace)
    {
        bool expanded = _statusDock?.IsExpanded == true;
        if (_statusExpand != null)
        {
            _statusExpand.Content = expanded ? "收起终端" : "展开终端";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_statusExpand, expanded ? "收起底部运行终端" : "展开底部运行终端");
        }
        RefreshNotificationLayout();
        if (insufficientSpace) ShowToast("屏幕下方空间不足，请还原、上移或缩小设置窗口后展开终端。设置窗口大小已保留。", true);
    }

    private void RefreshStatusTerminal()
    {
        if (_closed) return;
        _statusDock?.Synchronize();
        if (_statusDock?.IsVisible != true || _statusTerminal == null) return;
        _statusTerminal.Refresh(MainWindow.RuntimeStatusSummary() + " · " + (_saveStatus?.Text ?? "正在读取保存状态") + " · 最近变更：" + _lastSettingChange);
    }

    private void CloseStatusTerminal()
    {
        if (_statusDock != null) _statusDock.InteractiveActivated -= OnTerminalDockActivatedInteractively;
        _statusDock?.Dispose(); _statusDock = null;
        _statusTerminal?.Dispose(); _statusTerminal = null;
    }
}
