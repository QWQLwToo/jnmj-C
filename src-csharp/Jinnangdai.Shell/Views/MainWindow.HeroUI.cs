using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Models;
using Jinnangdai.Shell.Helpers;
using Jinnangdai.Core.Entries;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private HeroWebSurface? _heroTabs;
    private WindowDockController? _mainDock;
    private HeroOverlayWindow? _heroOverlay, _heroNotifications;
    private string? _lastHeroNotification;
    private (double X, double Y)? _heroMenuAnchor;
    private bool _heroTabsReady, _heroTabsQueued;
    internal Task PrepareStartupMainAsync() => Task.WhenAll(_heroTabs!.FirstPaint, _firstBrowserReady.Task);
    internal Task PrepareStartupSettingsAsync(CancellationToken token) => GetSettingsWindow(true, startup: true).WaitForHeroPaintAsync().WaitAsync(token);
    internal Task PrepareStartupTerminalAsync(CancellationToken token) => GetSettingsWindow(true, startup: true).PrepareHeroTerminalAsync(token);
    internal void CompleteStartupPreparation() => _sharedSettingsWindow?.CompleteStartupPreparation();
    internal long StartupHandoffMilliseconds { get; set; }
    private bool _preparedShowPending;
    internal async Task ShowPreparedAsync()
    {
        if (_closed || _preparedShowPending) return;
        if (_heroTabs?.FirstPaint.IsCompletedSuccessfully == true && _firstBrowserReady.Task.IsCompletedSuccessfully) { Activate(); return; }
        _preparedShowPending = true;
        var bounds = new Windows.Graphics.RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        AppWindow.IsShownInSwitchers = false;
        AppWindow.Move(new(-20000, -20000)); AppWindow.Show(false);
        try { await PrepareStartupMainAsync().WaitAsync(TimeSpan.FromSeconds(30), _windowLifetime.Token); }
        catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested) { return; }
        catch (Exception error) { DiagnosticLog.Write("main-first-show", error.GetType().Name); }
        finally { _preparedShowPending = false; }
        if (_closed) return;
        AppWindow.Hide(); AppWindow.MoveAndResize(bounds); AppWindow.IsShownInSwitchers = true; Activate();
    }
    private void InitializeHeroTabs()
    {
        _heroTabs = new("tabs") { Height = 64, VerticalAlignment = VerticalAlignment.Top };
        _mainDock = new(this, RequestWindowClose, QueueHeroTabs);
        _mainDock.Enable(true);
        // Keep the backing TabView template alive through its first layout.
        Toolbar.Opacity = 0; Toolbar.IsHitTestVisible = false;
        MainTabView.ApplyTemplate();
        ShellRoot.RowDefinitions[0].Height = new GridLength(64); ShellRoot.RowDefinitions[0].MinHeight = 64;
        Grid.SetRowSpan(_heroTabs, 2);
        Canvas.SetZIndex(_heroTabs, 5);
        ShellRoot.Children.Add(_heroTabs);
        InitializeHeroStates();
        _heroTabs.Message += OnHeroTabMessage;
        _heroTabs.Failed += _ =>
        {
            if (_closed || _heroTabs == null) return;
            _mainDock?.Enable(false); _heroTabs.Visibility = Visibility.Collapsed;
            RestoreNativeMainStates();
            Toolbar.Opacity = 1; Toolbar.IsHitTestVisible = true;
            Toolbar.Visibility = MainTabView.Visibility = Visibility.Visible;
            ShellRoot.RowDefinitions[0].Height = new GridLength(48); ShellRoot.RowDefinitions[0].MinHeight = 48;
        };
        _settings.SettingsChanged += OnHeroTabSettingsChanged;
        MainTabView.SelectionChanged += (_, _) => _heroOverlay?.DismissForOwnerChange();
        Closed += (_, _) => { _heroOverlay?.Dispose(); _heroNotifications?.Dispose(); _settings.SettingsChanged -= OnHeroTabSettingsChanged; _mainDock?.Dispose(); _mainDock = null; _heroTabs?.Dispose(); _heroTabs = null; };
    }
    private void OnHeroTabSettingsChanged(ShellSettings settings)
    {
        if (!settings.Manager) DispatcherQueue.TryEnqueue(() => { foreach (var tab in _tabs) DiscardCredentialCandidate(tab); });
        QueueHeroTabs();
    }
    private void QueueHeroTabs()
    {
        if (_closed || !_heroTabsReady || _heroTabsQueued) return;
        _heroTabsQueued = true;
        DispatcherQueue.TryEnqueue(() => { _heroTabsQueued = false; PublishHeroTabs(); });
    }
    private void PublishHeroTabs()
    {
        if (_closed || !_heroTabsReady) return;
        SynchronizeHeroMainState();
        var slotSnapshot = MainWindow.CaptureRuntimeSlotSnapshot(this);
        _sharedSettingsWindow?.SetRuntimeSlotSnapshot(slotSnapshot);
        _heroTabs?.Post(new { type = "state", theme = _settings.Current.UiThemeMode, animations = _settings.Current.UiAnimationsEnabled,
            main = _heroMainState,
            authSession = HeroAuthSession(_activeTab),
            slotSnapshot,
            dockEnabled = _mainDock?.Enabled == true, windowMaximized = _mainDock?.Maximized == true,
            windowActive = _mainDock?.Active != false,
            openOverlayToken = _heroOverlay?.Interactive == true ? _heroOverlay.Token : null,
            canGoBack = BtnBack.IsEnabled, canGoForward = BtnForward.IsEnabled, allMuted = _allMuted,
            tabActionLayout = _settings.Current.TabActionLayout,
            tabs = MainTabView.TabItems.OfType<TabViewItem>().Select(item => item.Tag).OfType<TabModel>().Where(t => !t.Closed)
            .Select(t => new { id = t.Id.ToString(), nick = t.Nick, channel = EntriesManager.GetChipLabel(t.EntryId, t.ProviderId),
                active = _activeTab == t, muted = t.Muted, slot = t.DisplaySlot }).ToArray() });
    }
    private void OnHeroTabMessage(JsonElement message)
    {
        if (_closed || !message.TryGetProperty("action", out var a) || a.ValueKind != JsonValueKind.String) return;
        if (_mainDock?.Handle(a.GetString(), message) == true) return;
        if (HandleHeroMainMessage(a.GetString(), message)) return;
        string? id = message.TryGetProperty("id", out var idValue) && idValue.ValueKind == JsonValueKind.String ? idValue.GetString() : null;
        var tab = _tabs.FirstOrDefault(t => !t.Closed && t.Id.ToString() == id);
        if (a.GetString() == "overlay.open")
        {
            ShowHeroOverlay(message, tab);
            if (message.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String)
            {
                string? label = kind.GetString() switch
                {
                    "channel" => "打开渠道菜单", "tab" => "打开卡槽菜单",
                    "tabs-list" => "打开卡槽列表", "more" => "打开更多功能", _ => null
                };
                if (label != null) DiagnosticLog.RecordOperation(OperationSource.Client, "menu.open", OperationResult.Accepted, label, tab?.DisplaySlot);
            }
            return;
        }
        if (a.GetString() == "overlay.close")
        { if (message.TryGetProperty("token", out var token) && token.GetString() == _heroOverlay?.Token) _heroOverlay?.Dispose(); return; }
        string action = a.GetString()!;
        string? operation = action switch
        {
            "dock.back" => "后退", "dock.forward" => "前进", "dock.refresh" => "刷新",
            "dock.mute" => "切换全局静音", "dock.settings" => "打开设置",
            "tabs.add" => "新建卡槽",
            "tabs.select" when tab != null && _activeTab != tab => "切换当前卡槽",
            "tabs.close" when tab != null => "关闭卡槽", "tabs.mute" when tab != null => "切换卡槽静音",
            "tabs.previous" or "tabs.next" or "tabs.reorder" when tab != null => "移动卡槽",
            "tabs.detach" when tab != null => "在独立窗口打开卡槽",
            "tabs.shortcut" => "执行卡槽快捷操作", _ => null
        };
        if (operation != null) DiagnosticLog.RecordOperation(OperationSource.Client, action, OperationResult.Accepted, operation, tab?.DisplaySlot ?? _activeTab?.DisplaySlot);
        switch (action)
        {
            case "ready":
                _heroTabsReady = true; Toolbar.Visibility = Visibility.Collapsed;
                ShellRoot.RowDefinitions[0].Height = new GridLength(64); ShellRoot.RowDefinitions[0].MinHeight = 64;
                if (_heroTabs != null) _heroTabs.Height = 64;
                _mainDock?.Enable(true); PublishHeroTabs();
                return;
            case "overlay.prepare": if (_heroOverlay == null) HeroOverlayWindow.Prepare(this); return;
            case "dock.prepare-settings": OpenSettingsWindow(prepareOnly: true); return;
            case "tabs.overlay":
                return;
            case "dock.back": BtnBack_Click(BtnBack, new()); break;
            case "dock.forward": BtnForward_Click(BtnForward, new()); break;
            case "dock.refresh": BtnRefresh_Click(BtnRefresh, new()); break;
            case "dock.tabs": BtnTabList_Click(BtnTabList, new()); break;
            case "dock.mute": BtnMuteAll_Click(BtnMuteAll, new()); break;
            case "dock.settings": BtnSettings_Click(BtnSettings, new()); break;
            case "dock.more": BtnMore_Click(BtnMore, new()); break;
            case "tabs.add": CreateNewTab(_settings.Current.LastEntry, _settings.Current.PreferredProvider); break;
            case "tabs.select" when tab != null: MainTabView.SelectedItem = tab.TabItem; break;
            case "tabs.close" when tab != null: CloseTab(tab); break;
            case "tabs.mute" when tab != null:
                tab.Muted = !tab.Muted;
                if (tab.WebView.CoreWebView2 != null) tab.WebView.CoreWebView2.IsMuted = tab.Muted;
                UpdateTabHeader(tab); break;
            case "tabs.channel" when tab != null:
                ShowHeroDockFlyout(tab.HeaderChannelFlyout, BtnSettings); break;
            case "tabs.previous" when tab != null: MoveHeroTab(tab, -1); break;
            case "tabs.next" when tab != null: MoveHeroTab(tab, 1); break;
            case "tabs.reorder" when tab != null:
                string targetId = message.TryGetProperty("before", out var before) && before.ValueKind == JsonValueKind.String ? before.GetString() ?? "" : "";
                var targetTab = _tabs.FirstOrDefault(t => !t.Closed && t.Id.ToString() == targetId);
                if (targetTab != null && targetTab != tab)
                {
                    int index = MainTabView.TabItems.IndexOf(tab.TabItem), target = MainTabView.TabItems.IndexOf(targetTab.TabItem);
                    if (index >= 0 && target >= 0) MoveHeroTabTo(tab, target);
                }
                break;
            case "tabs.detach" when tab != null:
                string entry = tab.EntryId; string? provider = tab.ProviderId; int slot = tab.Slot;
                CloseTab(tab, createReplacement: false);
                var window = new MainWindow(_core, entry, provider, slot); _ = window.ShowPreparedAsync();
                if (_tabs.Count == 0) RequestWindowClose(); break;
            case "tabs.shortcut":
                string key = message.TryGetProperty("key", out var k) ? k.GetString() ?? "" : "";
                if (key == "t") CreateNewTab(_settings.Current.LastEntry, _settings.Current.PreferredProvider);
                else if (key == "w" && _activeTab != null) CloseTab(_activeTab);
                else if (key == "r") _activeTab?.WebView.CoreWebView2?.Reload();
                else if (key == "Tab" && MainTabView.TabItems.Count > 0)
                {
                    bool backwards = message.TryGetProperty("shift", out var shift) && shift.ValueKind == JsonValueKind.True;
                    MainTabView.SelectedIndex = (MainTabView.SelectedIndex + (backwards ? -1 : 1) + MainTabView.TabItems.Count) % MainTabView.TabItems.Count;
                }
                break;
        }
        QueueHeroTabs();
    }
    private void ShowHeroOverlay(JsonElement request, TabModel? tab, string? direction = null)
    {
        if (_heroTabs == null || !request.TryGetProperty("kind", out var kindValue) || kindValue.ValueKind != JsonValueKind.String ||
            !request.TryGetProperty("x", out var xValue) || !xValue.TryGetDouble(out double x) || !double.IsFinite(x) ||
            !request.TryGetProperty("y", out var yValue) || !yValue.TryGetDouble(out double y) || !double.IsFinite(y) ||
            x < 0 || x > _heroTabs.ActualWidth || y < 0 || y > 80) return;
        string kind = kindValue.GetString()!;
        bool tooltip = kind == "tooltip";
        if (tooltip && _heroOverlay?.Interactive == true) return;
        if (kind is "tabs-list" or "more")
        {
            _heroMenuAnchor = (x, y);
            try { if (kind == "more") BtnMore_Click(BtnMore, new()); else BtnTabList_Click(BtnTabList, new()); }
            finally { _heroMenuAnchor = null; }
            return;
        }
        if (!tooltip && (tab == null || kind is not ("tab" or "channel" or "channel-qr" or "channel-web"))) return;
        string token = request.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
        string label = request.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() ?? "" : "";
        if (label.Length > 200 || token.Length > 100) return;
        var items = new List<HeroMenuItem>();
        if (kind == "channel" && tab != null)
        {
            items.AddRange(EntriesManager.Entries.Select(e => new HeroMenuItem("entry:" + e.Id, e.Label, tab.ProviderId == null && tab.EntryId == e.Id, group: "游戏渠道", siteIcon: Jinnangdai.Assets.StaticAssets.GetSiteIconKey(e.Id))));
            items.Add(new("channel-qr", "快捷扫码登录", group: "其他登录方式", submenu: true));
            items.Add(new("channel-web", "官方网页登录", group: "其他登录方式", submenu: true));
        }
        else if (kind is "channel-qr" or "channel-web" && tab != null)
        {
            items.Add(new("channel", "返回渠道选择"));
            if (kind == "channel-qr")
                items.AddRange(EntriesManager.Providers.Select(p => new HeroMenuItem("qr:" + p.Id, p.Label, tab.ProviderId == p.Id, group: "快捷扫码登录", siteIcon: Jinnangdai.Assets.StaticAssets.GetSiteIconKey(p.ChipLabel))));
            else
                items.AddRange(EntriesManager.WebProviders.Select(p => new HeroMenuItem("web:" + p.Id, p.Label, tab.ProviderId == p.Id, group: "官方网页登录", siteIcon: Jinnangdai.Assets.StaticAssets.GetSiteIconKey(p.ChipLabel))));
        }
        else if (!tooltip && tab != null)
        {
            items.AddRange(new[] { new HeroMenuItem("tabs.previous", "向左移动"), new("tabs.next", "向右移动"),
                new("tabs.mute", tab.Muted ? "取消标签静音" : "静音此标签"), new("tabs.detach", "在独立窗口打开"),
                new("channel", "切换渠道…"), new("tabs.close", "关闭当前标签", danger: true) });
        }
        var content = new { kind = tooltip ? "tooltip" : "menu", label = tooltip ? label : kind.StartsWith("channel", StringComparison.Ordinal) ? "切换渠道" : "当前标签操作", items, direction };
        void Choose(string key)
        {
            if (tab == null || tab.Closed || !_tabs.Contains(tab) || !items.Any(i => i.id == key)) return;
            if (key is "channel" or "channel-qr" or "channel-web")
            {
                DiagnosticLog.RecordOperation(OperationSource.Client, "menu.channel-page", OperationResult.Success,
                    key == "channel" ? "返回渠道选择" : key == "channel-qr" ? "选择扫码登录方式" : "选择官方网页登录方式", tab.DisplaySlot);
                string nextDirection = key == "channel" && kind != "tab" ? "back" : "forward";
                ShowHeroOverlay(JsonSerializer.SerializeToElement(new { kind = key, x, y, token, id = tab.Id.ToString() }), tab, nextDirection);
                return;
            }
            if (key.StartsWith("entry:", StringComparison.Ordinal) || key.StartsWith("qr:", StringComparison.Ordinal) || key.StartsWith("web:", StringComparison.Ordinal))
            {
                if (!ReferenceEquals(MainTabView.SelectedItem, tab.TabItem))
                    MainTabView.SelectedItem = tab.TabItem;
                DiagnosticLog.RecordOperation(OperationSource.Client, "channel.switch", OperationResult.Accepted, "切换登录渠道", tab.DisplaySlot);
            }
            if (key.StartsWith("entry:", StringComparison.Ordinal)) SwitchTabEntry(tab, key[6..]);
            else if (key.StartsWith("qr:", StringComparison.Ordinal)) SwitchTabProvider(tab, key[3..]);
            else if (key.StartsWith("web:", StringComparison.Ordinal)) SwitchTabWebLogin(tab, key[4..]);
            else OnHeroTabMessage(JsonSerializer.SerializeToElement(new { action = key, id = tab.Id.ToString() }));
        }
        if (direction != null && _heroOverlay is { AcceptsPageChange: true } overlay && overlay.Token == token)
            overlay.ChangePage(content, Choose);
        else OpenHeroOverlay(token, x, y, content, !tooltip, Choose);
    }
    private void OpenHeroOverlay(string token, double x, double y, object content, bool interactive, Action<string> choose)
    {
        _heroOverlay?.Dispose();
        _heroOverlay = new HeroOverlayWindow(this, token, x, y, content, interactive, choose,
            () => { if (_heroOverlay?.Token == token) _heroOverlay = null; QueueHeroTabs(); },
            focusReturned: () => _heroTabs?.Post(new { type = "overlay-focus-return" }));
        QueueHeroTabs();
    }
    private void ShowHeroDockFlyout(Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase? flyout, FrameworkElement fallback, bool searchable = false)
    {
        if (flyout == null) return;
        if (_heroTabsReady && _heroTabs != null && flyout is MenuFlyout menu)
        {
            var anchor = _heroMenuAnchor ?? (Math.Max(8, _heroTabs.ActualWidth - 320), 56);
            ShowHeroMenu(menu.Items, anchor.Item1, anchor.Item2, searchable ? "标签与恢复历史" : "客户端功能", searchable: searchable);
        }
        else flyout.ShowAt(fallback);
    }
    private void ShowHeroMenu(IEnumerable<MenuFlyoutItemBase> source, double x, double y, string label, Action? back = null, bool searchable = false, string? direction = null)
    {
        var items = new List<HeroMenuItem>();
        var actions = new Dictionary<string, Action>();
        if (back != null) { items.Add(new("back", "返回上一级")); actions["back"] = back; }
        string? group = null;
        foreach (var item in source)
        {
            if (item.Visibility != Visibility.Visible) continue;
            if (item is MenuFlyoutSeparator) { group = null; continue; }
            string key = "command:" + items.Count;
            if (item is MenuFlyoutItem command)
            {
                if (!command.IsEnabled && command.Text.StartsWith("──", StringComparison.Ordinal)) { group = command.Text.Trim('─', ' '); continue; }
                items.Add(new(key, command.Text, selected: command.Icon is FontIcon { Glyph: "\uE73E" }, group: group, disabled: !command.IsEnabled, icon: (command.Icon as FontIcon)?.Glyph));
                actions[key] = () => {
                    UpdateActivationTrace.Record("menu.command.invoke.before", this, _heroOverlay?.ActivationSource, key);
                    if (command.IsEnabled && new MenuFlyoutItemAutomationPeer(command).GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
                    UpdateActivationTrace.Record("menu.command.invoke.after", this, _heroOverlay?.ActivationSource, key);
                };
            }
            else if (item is MenuFlyoutSubItem submenu)
            {
                items.Add(new(key, submenu.Text + "  ›", group: group, disabled: !submenu.IsEnabled));
                actions[key] = () => ShowHeroMenu(submenu.Items, x, y, submenu.Text, () => ShowHeroMenu(source, x, y, label, back, searchable, "back"), direction: "forward");
            }
        }
        var content = new { kind = "menu", label, items, searchable, direction };
        void Choose(string key)
        {
            if (!actions.TryGetValue(key, out var action)) return;
            DiagnosticLog.RecordOperation(OperationSource.Client, "menu.choose", OperationResult.Accepted, "执行标题栏菜单命令", _activeTab?.DisplaySlot);
            action();
        }
        if (direction != null && _heroOverlay is { AcceptsPageChange: true } overlay) overlay.ChangePage(content, Choose);
        else OpenHeroOverlay(label == "客户端功能" ? "more:dock" : "tabs-list:dock", x, y, content, true, Choose);
    }
    private void ShowHeroNotification(string text, bool error = true)
    {
        if (_closed || text == _lastHeroNotification && _heroNotifications != null) return;
        _lastHeroNotification = text;
        if (_heroNotifications == null)
            _heroNotifications = new HeroOverlayWindow(this, "notifications", 0, 0, new { kind = "toast", label = "客户端通知" }, false,
                _ => { }, () => { _heroNotifications = null; _lastHeroNotification = null; }, bottomEnd: true);
        _heroNotifications.Notify(text, error);
    }
    private void MoveHeroTab(TabModel tab, int direction)
    {
        int index = MainTabView.TabItems.IndexOf(tab.TabItem), target = index + direction;
        if (index < 0 || target < 0 || target >= MainTabView.TabItems.Count) return;
        MoveHeroTabTo(tab, target);
    }
    private void MoveHeroTabTo(TabModel tab, int target)
    {
        int index = MainTabView.TabItems.IndexOf(tab.TabItem);
        if (index < 0 || target < 0 || target >= MainTabView.TabItems.Count || index == target) return;
        MainTabView.TabItems.RemoveAt(index); MainTabView.TabItems.Insert(target, tab.TabItem);
        _tabs.Remove(tab); _tabs.Insert(target, tab);
        MainTabView.SelectedItem = tab.TabItem; SaveSession();
    }
}
