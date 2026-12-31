using Jinnangdai.Common.Runtime;
using Jinnangdai.Core.Entries;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private void InitializeTrialShell()
    {
        var context = ClientLaunchContext.Current;
        if (context.IsTrial) Title = "锦囊妙计 · " + context.TrialLabel;
        if (!context.DesignShell) return;
        foreach (var (button, label) in new[] { (BtnMuteAll, "声音"), (BtnSettings, "设置"), (BtnMore, "更多") })
        {
            var icon = (UIElement)button.Content;
            button.Content = null;
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            panel.Children.Add(icon);
            panel.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
            button.Content = panel;
            button.Style = Helpers.ResourceHelper.TryGetStyle("HeroTertiaryButton");
            button.MinWidth = 60;
            button.Height = 32;
            button.Padding = new Thickness(10, 0, 10, 0);
        }
        ToolTipService.SetToolTip(BtnSettings, "客户端设置 (Ctrl+Shift+S)");
    }

    private void AddSessionCommands(MenuFlyout menu, TabModel? target)
    {
        void Add(string label, Action action, bool enabled = true)
        {
            var item = new MenuFlyoutItem { Text = label, IsEnabled = enabled };
            item.Click += (_, _) => action(); menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
        Add("新建标签页", () => CreateNewTab(_settings.Current.LastEntry, _settings.Current.PreferredProvider));
        Add("恢复最近关闭的账号", () => ShowRecoverySearch(BtnMore));
        Add("重新加载此标签页", () => { if (target is { Closed: false }) QueueTabReload(target); }, target != null);
        Add(target?.Muted == true ? "取消此标签静音" : "静音此标签", () => { if (target is { Closed: false }) SetTabMuted(target, !target.Muted); }, target != null);
        Add("在新窗口打开同一渠道", () => { if (target is { Closed: false }) _ = new MainWindow(_core, target.EntryId, target.ProviderId).ShowPreparedAsync(); }, target != null);
        Add("关闭此标签页", () => { if (target is { Closed: false }) CloseTab(target); }, target != null);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("切换全屏 (F11)", ToggleFullScreen);
    }

    private void ShowRecoverySearch(FrameworkElement anchor)
    {
        if (_heroTabsReady) { BtnTabList_Click(anchor, new()); return; }
        var panel = new StackPanel { Spacing = 12, Width = 320, MaxWidth = Math.Max(200, ShellRoot.ActualWidth - 48) };
        panel.Children.Add(new TextBlock { Text = "恢复最近关闭的账号", FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var search = new TextBox { PlaceholderText = "搜索渠道、昵称或账号" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(search, "搜索恢复历史");
        panel.Children.Add(search);
        var list = new StackPanel { Spacing = 4 };
        panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = Math.Max(100, Math.Min(360, ShellRoot.ActualHeight - 240)), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var clear = new Button { Content = "清空恢复历史" };
        panel.Children.Add(clear);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        panel.Children.Add(status);
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        void Refresh()
        {
            list.Children.Clear();
            foreach (var tab in _tabs.Where(t => !t.Closed))
            {
                string label = $"正在运行 · {EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId)} · {(string.IsNullOrWhiteSpace(tab.Nick) ? "未登录" : tab.Nick)} · {tab.DisplaySlot}";
                if (search.Text.Length > 0 && !label.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                var active = new Button { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, HorizontalAlignment = HorizontalAlignment.Stretch };
                active.Click += (_, _) => { flyout.Hide(); if (!tab.Closed) MainTabView.SelectedItem = tab.TabItem; };
                list.Children.Add(active);
            }
            var records = _settings.GetClosedTabs();
            clear.IsEnabled = records.Count > 0;
            string query = search.Text.Trim();
            foreach (var record in records)
            {
                string identity = !string.IsNullOrWhiteSpace(record.Nick) ? record.Nick : !string.IsNullOrWhiteSpace(record.Account) ? record.Account : "历史会话";
                string label = EntriesManager.GetChipLabel(record.EntryId, record.Provider) + " · " + identity +
                    (record.HasConfirmedIdentity == null ? " · 待验证" : record.HasConfirmedIdentity == false ? " · 待登录" : "");
                if (query.Length > 0 && !(label + " " + record.Account).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var button = new Button { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, HorizontalAlignment = HorizontalAlignment.Stretch };
                button.Click += (_, _) => { flyout.Hide(); CreateNewTab(record.EntryId, record.Provider, record.Account, restoreSlot: record.Slot); };
                list.Children.Add(button);
            }
            if (list.Children.Count == 0) list.Children.Add(new TextBlock { Text = query.Length == 0 ? "暂无可恢复的账号" : "未找到匹配的账号", Margin = new Thickness(0, 8, 0, 8) });
        }
        search.TextChanged += (_, _) => Refresh();
        clear.Click += (_, _) =>
        {
            _settings.ClearClosedTabs();
            status.Text = _settings.LastPersistenceError == null ? "恢复历史已清空。" : "清空未保存，请稍后重试。";
            Refresh();
        };
        Refresh(); flyout.ShowAt(anchor);
    }
}
