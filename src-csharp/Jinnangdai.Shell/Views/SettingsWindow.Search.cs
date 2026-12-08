using Jinnangdai.Common.Runtime;
using Jinnangdai.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private readonly Dictionary<(string Section, string Title), StackPanel> _searchCards = new();
    private DispatcherTimer? _saveStatusTimer;
    private TextBlock? _saveStatus;
    private FrameworkElement? _settingsFooter;
    private Button? _saveRetryButton;
    private int _searchHighlightGeneration;
    private sealed record SearchSetting(string Section, string Title, string Keywords)
    { public override string ToString() => Title + " · " + SectionLabel(Section); }
    private static string SectionLabel(string section) => section switch
    {
        "General" => "常规与启动", "Appearance" => "界面与主题", "Accounts" => "账号与渠道",
        "Experimental" => "游戏显示", "Plugins" => "脚本与插件", "Performance" => "性能与诊断",
        "Permissions" => "隐私与权限", "Updates" => "更新与关于", _ => "实验性功能"
    };
    private static readonly SearchSetting[] SearchIndex =
    [
        new("General", "恢复上次打开的账号", "启动 恢复 登录 标签"),
        new("General", "关闭窗口前确认", "退出 关闭 提示"),
        new("General", "新标签页默认静音", "声音 音量 静音"),
        new("Appearance", "颜色模式", "主题 深色 浅色 跟随系统"),
        new("Appearance", "主题切换动画", "动画 过渡"),
        new("Accounts", "新标签页默认渠道服", "渠道 官服 4399 WeGame vivo 小米 QQ"),
        new("Accounts", "新标签页默认扫码方式", "二维码 微信 扫码 登录"),
        new("Accounts", "当前标签快速换服", "切换 渠道 网页登录"),
        new("Accounts", "启用账号管理器", "密码 凭据 保存 账号"),
        new("Accounts", "批量操作", "退出账号 删除账号"),
        new("Experimental", "游戏画面适配", "智能 清晰 缩放 调整框 手动 窗口 分辨率"),
        new("Updates", "内置插件自动更新", "锦囊袋 小抄 更新"),
        new("Plugins", "查看运行状态与应用更改", "插件 脚本 重载"),
        new("Performance", "硬件加速（GPU 渲染）", "GPU 重启 卡顿 渲染"),
        new("Performance", "故障诊断", "日志 导出 错误 性能"),
        new("Permissions", "允许使用摄像头", "摄像头 权限"),
        new("Permissions", "允许使用麦克风", "麦克风 权限"),
        new("Permissions", "允许访问地理位置", "位置 权限 定位"),
        new("Permissions", "允许发送系统与桌面通知", "通知 权限"),
        new("Permissions", "允许网页读取系统剪贴板", "复制 粘贴 剪贴板 权限"),
        new("Updates", "客户端更新", "版本 关于 更新"),
        new("Experiments", "自定义牌局背景", "图片 视频 背景 素材 预览 封面"),
        new("Experiments", "自定义大厅背景", "大厅 图片 视频 背景 独立 无插件")
    ];

    private void InitializeDesignSettings()
    {
        if (!ClientLaunchContext.Current.DesignShell) return;
        NavView.ExpandedModeThresholdWidth = 840;
        NavView.CompactModeThresholdWidth = 640;
        Title = "客户端设置" + (ClientLaunchContext.Current.IsTrial ? " · " + ClientLaunchContext.Current.TrialLabel : "");
        foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
            if ((string)item.Tag == "Accounts") item.Content = "账号与渠道";
        var search = new AutoSuggestBox { PlaceholderText = "搜索设置", QueryIcon = new SymbolIcon(Symbol.Find) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(search, "搜索设置并定位");
        search.TextChanged += (_, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            string query = search.Text.Trim();
            search.ItemsSource = query.Length == 0 ? Array.Empty<SearchSetting>() : SearchIndex
                .Where(x => (x.Title + " " + x.Keywords + " " + SectionLabel(x.Section)).Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        };
        search.QuerySubmitted += async (_, e) => await NavigateSearchAsync(e.QueryText, e.ChosenSuggestion as SearchSetting);
        NavView.AutoSuggestBox = search;
        var layout = new Grid();
        _settingsMainRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Star) };
        layout.RowDefinitions.Add(_settingsMainRow);
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        SettingsRoot.Children.Remove(NavView); layout.Children.Add(NavView);
        var footer = new Grid { ColumnSpacing = 8, Margin = new Thickness(24, 8, 24, 12) };
        _settingsFooter = footer;
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _saveStatus = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(_saveStatus);
        var retry = _saveRetryButton = new Button { Content = "重试保存", Visibility = Visibility.Collapsed };
        retry.Click += (_, _) => { bool saved = _settings.Save(); RefreshSaveStatus(); ShowToast(saved ? "设置已保存。" : "保存失败，请检查目录是否可写。", !saved); if (saved) RenderSection(_currentSection, true); };
        Grid.SetColumn(retry, 1); footer.Children.Add(retry);
        var expand = new Button { Content = "展开终端", Style = Helpers.ResourceHelper.TryGetStyle("HeroFlatButton") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(expand, "展开底部运行终端");
        expand.Click += (_, _) => ToggleStatusTerminal();
        _statusExpand = expand;
        Grid.SetColumn(expand, 2); footer.Children.Add(expand);
        Grid.SetRow(footer, 1); layout.Children.Add(footer);
        _statusTerminal = new SettingsTerminalPanel(ToggleStatusTerminal) { Visibility = Visibility.Collapsed };
        SettingsRoot.Children.Add(layout);
        _saveStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveStatusTimer.Tick += OnSaveStatusTick;
        _saveStatusTimer.Start(); RefreshSaveStatus();
    }
    private void OnSaveStatusTick(object? sender, object args)
    {
        RefreshSaveStatus();
        if (_saveRetryButton != null)
            _saveRetryButton.Visibility = _settings.HasPendingSave || _settings.LastPersistenceError != null ? Visibility.Visible : Visibility.Collapsed;
        RefreshStatusTerminal();
    }
    private void StopSaveStatusTimer()
    {
        if (_saveStatusTimer == null) return;
        _saveStatusTimer.Stop();
        _saveStatusTimer.Tick -= OnSaveStatusTick;
        _saveStatusTimer = null;
        _saveRetryButton = null;
    }

    private async Task NavigateSearchAsync(string query, SearchSetting? suggestion = null)
    {
        var match = suggestion ?? SearchIndex.FirstOrDefault(x =>
            (x.Title + " " + x.Keywords + " " + SectionLabel(x.Section)).Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match == null || string.IsNullOrWhiteSpace(query)) { ShowToast("未找到匹配的设置。"); return; }
        int generation = ++_searchHighlightGeneration;
        foreach (var previous in _searchCards.Values) { previous.BorderBrush = Helpers.HeroTheme.Brush("HeroBorder"); previous.BorderThickness = new Thickness(1); }
        NavigateToSection(match.Section);
        await Task.Delay(100);
        if (_closed || generation != _searchHighlightGeneration) return;
        if (_searchCards.TryGetValue((match.Section, match.Title), out var card))
        {
            card.StartBringIntoView();
            card.BorderBrush = Helpers.HeroTheme.Brush("HeroPrimary");
            card.BorderThickness = new Thickness(2);
            ShowToast("已定位：" + match.Title);
            await Task.Delay(2000);
            if (!_closed && generation == _searchHighlightGeneration) { card.BorderBrush = Helpers.HeroTheme.Brush("HeroBorder"); card.BorderThickness = new Thickness(1); }
        }
    }

    private void RefreshSaveStatus()
    {
        if (_saveStatus == null) return;
        bool restart = CoreApp.Current != null && CoreApp.Current.HardwareAccelerationEnabled != _settings.Current.HardwareAccelerationEnabled;
        bool failed = _settings.HasPendingSave || _settings.LastPersistenceError != null;
        bool saving = _settings.Persistence.Phase == "saving";
        string when = _settings.Persistence.SavedAt is { } time ? " · " + time.ToString("HH:mm:ss") : "";
        _saveStatus.Text = failed ? "尚未保存 · 请重试" : saving ? "正在保存设置…" : restart ? "已保存 · 硬件加速需重启" + when : "设置已保存" + when + " · 修改即时生效";
        _saveStatus.Foreground = Helpers.HeroTheme.Brush(failed ? "HeroDanger" : saving ? "HeroPrimary" : restart ? "HeroWarning" : "HeroSuccess");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_saveStatus, _saveStatus.Text);
        ToolTipService.SetToolTip(_saveStatus, failed ? _settings.LastPersistenceError ?? "本次变更尚未写入磁盘。" : "每次修改后自动保存；特殊项的生效时机以说明为准。");
    }
}
