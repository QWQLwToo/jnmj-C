using Jinnangdai.Shell.Helpers;
using Jinnangdai.Common.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private ComboBox? _themeModeCombo;
    private ToggleSwitch? _themeAnimationToggle;
    private bool _syncingSettings;
    private bool _settingsRefreshQueued;
    private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Action>> _settingRefreshers = new();

    private void ObserveSetting(System.Action refresh)
    {
        if (!_settingRefreshers.TryGetValue(_currentSection, out var actions))
            _settingRefreshers[_currentSection] = actions = new();
        actions.Add(refresh);
    }

    private void OnSettingsChanged(ShellSettings settings)
    {
        QueueHeroRefresh();
        if (_closed || _settingsRefreshQueued) return;
        _settingsRefreshQueued = true;
        if (!DispatcherQueue.TryEnqueue(() =>
        {
            _settingsRefreshQueued = false;
            if (_closed) return;
            _syncingSettings = true;
            try
            {
                if (_currentSection == "Appearance" && _themeModeCombo != null) _themeModeCombo.SelectedIndex = _settings.Current.UiThemeMode switch { "Light" => 1, "Dark" => 2, _ => 0 };
                if (_currentSection == "Appearance" && _themeAnimationToggle != null) _themeAnimationToggle.IsOn = _settings.Current.UiAnimationsEnabled;
                foreach (var refresh in _settingRefreshers.Values.SelectMany(x => x)) refresh();
                if (_currentSection == "Experiments") RefreshBattleBackground();
            }
            finally { _syncingSettings = false; }
        })) _settingsRefreshQueued = false;
    }

    private void RenderAppearanceSection()
    {
        ContentPanel.Children.Add(CreateHeader("界面与主题", "立即应用到客户端窗口；保留当前游戏、输入内容和滚动位置。"));
        var style = CreateCard("界面风格", "客户端统一采用 HeroUI 语义化组件与暖灰金色主题，旧版配置会自动迁移。");
        style.Children.Add(new TextBlock { Text = "HeroUI · 暖灰 / 金色", Foreground = HeroTheme.Brush("HeroPrimary") });
        ContentPanel.Children.Add(style);
        var mode = CreateCard("颜色模式", "跟随系统、浅色与深色均支持热切换；游戏网页保持自身外观。");
        var theme = _themeModeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var item in new[] { ("跟随系统", "System"), ("浅色", "Light"), ("深色", "Dark") }) theme.Items.Add(new ComboBoxItem { Content = item.Item1, Tag = item.Item2 });
        theme.SelectedIndex = _settings.Current.UiThemeMode switch { "Light" => 1, "Dark" => 2, _ => 0 };
        theme.SelectionChanged += (_, _) => { if (!_syncingSettings && theme.SelectedItem is ComboBoxItem item) _settings.Update(s => s.UiThemeMode = (string)item.Tag); };
        mode.Children.Add(theme); ContentPanel.Children.Add(mode);
        var tabActions = CreateCard("标签操作方式", "默认集中显示当前标签的静音、菜单和关闭按钮；也可将操作放在各个标签内。");
        var tabLayout = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        tabLayout.Items.Add("集中操作（默认）"); tabLayout.Items.Add("标签内操作");
        void RefreshTabLayout() => tabLayout.SelectedIndex = _settings.Current.TabActionLayout == "Inline" ? 1 : 0;
        RefreshTabLayout(); ObserveSetting(RefreshTabLayout);
        tabLayout.SelectionChanged += (_, _) => { if (!_syncingSettings && tabLayout.SelectedIndex >= 0) _settings.Update(s => s.TabActionLayout = tabLayout.SelectedIndex == 1 ? "Inline" : "Grouped"); };
        tabActions.Children.Add(tabLayout); ContentPanel.Children.Add(tabActions);
        var animation = CreateCard("主题切换动画", "使用约 300 毫秒的淡入过渡；系统关闭动画时自动减少动态效果。");
        var toggle = _themeAnimationToggle = new ToggleSwitch { IsOn = _settings.Current.UiAnimationsEnabled };
        toggle.Toggled += (_, _) => { if (!_syncingSettings) _settings.Update(s => s.UiAnimationsEnabled = toggle.IsOn); };
        animation.Children.Add(toggle); ContentPanel.Children.Add(animation);
        var preview = CreateCard("主题预览", "此卡片、按钮与开关会随主题实时变化。");
        var actions = new SettingsActionPanel();
        actions.Children.Add(new Button { Content = "主要操作", Style = ResourceHelper.TryGetStyle("HeroPrimaryButton") });
        actions.Children.Add(new Button { Content = "次要操作" });
        actions.Children.Add(new ToggleSwitch { IsOn = true, OffContent = "关闭", OnContent = "开启" });
        preview.Children.Add(actions); ContentPanel.Children.Add(preview);
    }
}
