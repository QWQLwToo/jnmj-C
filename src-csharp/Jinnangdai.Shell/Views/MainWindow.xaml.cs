using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.Graphics;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Common.Models;
using Jinnangdai.Core;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Navigation;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow : Window
{
    private class TabModel
    {
        public int Id { get; set; }
        public int Slot { get; set; }
        public string EntryId { get; set; } = "guanfu";
        public string? ProviderId { get; set; }
        public string Nick { get; set; } = string.Empty;
        public bool Muted { get; set; }
        public TabViewItem TabItem { get; set; } = null!;
        public WebView2 WebView { get; set; } = null!;
        public GmRequestHost GmRequests { get; } = new();
        public GameAdBlockSession StartupAds { get; } = new();
        public bool Initialized { get; set; }
        public bool Loaded { get; set; }
        public string? ScriptId { get; set; }
        public int BootstrapRegistrationVersion { get; set; }
        public ulong NavigationId { get; set; }
        public string? RuntimeReportToken { get; set; }
        public Dictionary<CoreWebView2Frame, string> FrameReportTokens { get; } = new();
        public int QrRenderVersion { get; set; }
        public bool NeedsWebViewRecreation { get; set; }
        public DateTime RecoveryWindow { get; set; }
        public int RecoveryAttempts { get; set; }
        public string? PendingLoginProvider { get; set; }
        public System.Text.Json.JsonElement? LastQrState { get; set; }
        public int LoginRequest { get; set; }
        public int LoginStartedFor { get; set; }
        public string? LoginRequestProvider { get; set; }
        public bool LoginBridgeReady { get; set; }
        public int LoginHandshakeGeneration { get; set; }
        public int WebUrlSeq { get; set; }
        public int ActiveWebUrlRequestId { get; set; }
        public string? ActiveWebUrlProvider { get; set; }
        public int WebUrlGeneration { get; set; }
        public bool WebUrlPending { get; set; }
        public string? LastQrError { get; set; }
        public Dictionary<CoreWebView2Frame, string> FrameUrls { get; } = new();
        // WebView2 can deliver DOMContentLoaded/NavigationCompleted for an older
        // document after a fast redirect has already started. Keep the navigation
        // id alongside the URL so enhancement injection never targets stale state.
        public Dictionary<CoreWebView2Frame, ulong> FrameNavigationIds { get; } = new();
    }

    private readonly ICoreApp _core;
    private readonly SettingsService _settings = SettingsService.Instance;
    private readonly List<TabModel> _tabs = new();
    private TabModel? _activeTab;
    private SettingsWindow? _settingsWindow;
    private int _nextTabId = 1;
    private string _pendingSaveEntry = "guanfu";
    private bool _allMuted = false;
    private TabModel? _webSheetTab;
    private string? _webSheetProvider;
    private DispatcherTimer? _vivoCookieTimer;
    private bool _webSheetInitialized;

    public MainWindow(ICoreApp core, string? initialEntry = null, string? providerId = null)
    {
        _core = core;
        this.InitializeComponent();

        // 设定初始窗口大小、居中与窗口图标
        try
        {
            this.AppWindow?.Resize(new SizeInt32(1366, 840));
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(iconPath))
            {
                this.AppWindow?.SetIcon(iconPath);
                try
                {
                    ImgLoadingLogo.Source = new BitmapImage(new Uri(iconPath));
                }
                catch { }
            }
        }
        catch { /* ignored */ }

        // 初始配置加载动画与渠道标题
        string entry = initialEntry ?? _settings.Current.LastEntry;
        string? prov = providerId ?? _settings.Current.PreferredProvider;
        string chipLabel = EntriesManager.GetChipLabel(entry, prov);
        ShowLoadingOverlay(chipLabel, "正在初始化微端安全沙箱与脚本环境...");

        // 订阅设置即时生效事件总线
        _settings.DefaultEntryChanged += OnDefaultEntryChanged;
        _settings.AudioMuteDefaultChanged += OnAudioMuteDefaultChanged;
        _settings.RequestLogoutAll += OnRequestLogoutAll;
        _settings.RequestSwitchActiveTab += OnRequestSwitchActiveTab;
        _settings.PluginsStateChanged += OnPluginsStateChanged;
        _settings.AutoUpdateBuiltInPluginsChanged += OnAutoUpdateBuiltInPluginsChanged;
        _settings.ExperimentalGameViewportModeChanged += OnExperimentalGameViewportModeChanged;
        _settings.ExperimentalGameViewportScaleChanged += OnExperimentalGameViewportScaleChanged;

        // 注册窗口关闭事件：自动重置卡槽计数
        this.Closed += OnWindowClosed;

        // 初始化第一个标签页
        CreateNewTab(entry, prov);
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _settings.DefaultEntryChanged -= OnDefaultEntryChanged;
        _settings.AudioMuteDefaultChanged -= OnAudioMuteDefaultChanged;
        _settings.RequestLogoutAll -= OnRequestLogoutAll;
        _settings.RequestSwitchActiveTab -= OnRequestSwitchActiveTab;
        _settings.PluginsStateChanged -= OnPluginsStateChanged;
        _settings.AutoUpdateBuiltInPluginsChanged -= OnAutoUpdateBuiltInPluginsChanged;
        _settings.ExperimentalGameViewportModeChanged -= OnExperimentalGameViewportModeChanged;
        _settings.ExperimentalGameViewportScaleChanged -= OnExperimentalGameViewportScaleChanged;
        _vivoCookieTimer?.Stop();
        try
        {
            _settings.ResetSlotCounter();
        }
        catch { }
    }

    private void OnRequestSwitchActiveTab(string targetId, bool logout)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (_activeTab != null)
            {
                if (logout && _activeTab.WebView.CoreWebView2 != null)
                {
                    try { await _activeTab.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(); } catch { }
                }
                SwitchTabEntry(_activeTab, targetId);
            }
        });
    }

    private void OnPluginsStateChanged()
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            foreach (var tab in _tabs.ToArray())
            {
                if (tab.WebView.CoreWebView2 == null) continue;
                try
                {
                    await RegisterBootstrapAsync(tab);
                    tab.WebView.CoreWebView2.Reload();
                }
                catch (Exception ex)
                {
                    ShowTabFailure(tab, "更新页面组件失败", ex.Message);
                }
            }
        });
    }

    private void OnAutoUpdateBuiltInPluginsChanged(bool enabled)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            string message = JsonSerializer.Serialize(new { type = "jnd-plugin-auto-update-policy", enabled });
            foreach (var tab in _tabs.ToArray())
            {
                try { tab.WebView.CoreWebView2?.PostWebMessageAsJson(message); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[PluginUpdates] 策略同步失败: {ex.Message}"); }
            }
            if (enabled) CoreApp.Current?.BuiltInPluginUpdates.StartIfEnabled();
        });
    }

    private void OnExperimentalGameViewportModeChanged(GameViewportMode mode)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            string script = CoreApp.Current?.Injector.BuildGameViewportModeScript(mode, _settings.Current.ExperimentalGameViewportScale) ?? string.Empty;
            if (string.IsNullOrEmpty(script)) return;

            foreach (var tab in _tabs.ToArray())
            {
                var coreWebView = tab.WebView.CoreWebView2;
                if (coreWebView != null && IsGameUrl(coreWebView.Source))
                {
                    try { await coreWebView.ExecuteScriptAsync(script); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[GameViewportFit] 标签页即时切换失败：{ex.Message}"); }
                }

                foreach (var frame in tab.FrameUrls.Keys.ToArray())
                {
                    if (frame.IsDestroyed() != 0 || !tab.FrameUrls.TryGetValue(frame, out var frameUrl) || !IsGameUrl(frameUrl)) continue;
                    try { await frame.ExecuteScriptAsync(script); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[GameViewportFit] 游戏子页面即时切换失败：{ex.Message}"); }
                }
            }
        });
    }

    private void OnExperimentalGameViewportScaleChanged(double scale)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            string script = CoreApp.Current?.Injector.BuildGameViewportFitScaleScript(scale) ?? string.Empty;
            if (string.IsNullOrEmpty(script)) return;
            foreach (var tab in _tabs.ToArray())
            {
                var coreWebView = tab.WebView.CoreWebView2;
                if (coreWebView != null && IsGameUrl(coreWebView.Source))
                {
                    try { await coreWebView.ExecuteScriptAsync(script); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[GameViewportFit] 标签页缩放同步失败：{ex.Message}"); }
                }
                foreach (var frame in tab.FrameUrls.Keys.ToArray())
                {
                    if (frame.IsDestroyed() != 0 || !tab.FrameUrls.TryGetValue(frame, out var frameUrl) || !IsGameUrl(frameUrl)) continue;
                    try { await frame.ExecuteScriptAsync(script); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[GameViewportFit] 游戏子页面缩放同步失败：{ex.Message}"); }
                }
            }
        });
    }

    private void OnDefaultEntryChanged(string newEntryId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            var entry = EntriesManager.GetEntryById(newEntryId);
            ToolTipService.SetToolTip(MainTabView, $"新建标签页 (默认: {entry?.Label ?? "官服"})");
        });
    }

    private void OnAudioMuteDefaultChanged(bool mute)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            foreach (var tab in _tabs)
            {
                tab.Muted = mute;
                if (tab.WebView.CoreWebView2 != null)
                {
                    tab.WebView.CoreWebView2.IsMuted = mute;
                }
                UpdateTabHeader(tab);
            }
            _allMuted = mute;
            IconMuteAll.Glyph = mute ? "\uE74F" : "\uE767";
        });
    }

    private void OnRequestLogoutAll()
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            foreach (var tab in _tabs)
            {
                tab.Nick = string.Empty;
                UpdateTabHeader(tab);
                if (tab.WebView.CoreWebView2 != null)
                {
                    try
                    {
                        await tab.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync();
                        var entry = EntriesManager.GetEntryById(tab.EntryId);
                        if (entry != null)
                        {
                            tab.WebView.CoreWebView2.Navigate(entry.EntryUrl);
                        }
                    }
                    catch { /* ignored */ }
                }
            }
        });
    }

    private void MainTabView_TabDroppedOutside(TabView sender, TabViewTabDroppedOutsideEventArgs args)
    {
        if (args.Tab?.Tag is TabModel tab)
        {
            var newWin = new MainWindow(_core, tab.EntryId, tab.ProviderId);
            newWin.Activate();
            if (_tabs.Count > 1)
            {
                CloseTab(tab);
            }
        }
    }

    private async void CreateNewTab(string entryId, string? providerId = null, string? account = null)
    {
        try
        {
            int slot = _settings.GetNextSlot();
            int tabId = _nextTabId++;

            var tabItem = new TabViewItem();
            var webView = new WebView2
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Visibility = Visibility.Visible,
                Opacity = 0.0,
                DefaultBackgroundColor = ColorHelper.FromArgb(255, 18, 18, 20)
            };

            var model = new TabModel
            {
                Id = tabId,
                Slot = slot,
                EntryId = entryId,
                ProviderId = providerId,
                PendingLoginProvider = providerId,
                Muted = _settings.Current.MuteNew,
                TabItem = tabItem,
                WebView = webView
            };

            tabItem.Tag = model;
            UpdateTabHeader(model);

            _tabs.Add(model);
            MainTabView.TabItems.Add(tabItem);
            WebViewContainer.Children.Add(webView);

            MainTabView.SelectedItem = tabItem;

            await InitializeTabWebViewAsync(model, account);
        }
        catch (Exception ex)
        {
            try
            {
                string crashLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [CreateNewTab Exception] {ex}\n\n");
            }
            catch { }
        }
    }

    private void UpdateTabHeader(TabModel tab)
    {
        string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
        string displayNick = string.IsNullOrEmpty(tab.Nick) ? "未登录" : tab.Nick;

        var headerPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 150
        };

        // 0. 槽位标识
        var txtSlot = new TextBlock
        {
            Text = $"[{tab.Slot}]",
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (SolidColorBrush)Application.Current.Resources["HeroPrimary"],
            VerticalAlignment = VerticalAlignment.Center
        };

        // 1. HeroUI 胶囊 Chip 切换渠道按钮
        var btnChip = new Button
        {
            Content = $"{chipLabel} ▾",
            Style = Application.Current.Resources["HeroChipButtonStyle"] as Style,
            Padding = new Thickness(6, 1, 6, 1),
            Height = 22,
            MinWidth = 48,
            IsTabStop = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(btnChip, $"{chipLabel} 渠道菜单");
        ToolTipService.SetToolTip(btnChip, "点击切换此标签的渠道服");
        ToolTipService.SetPlacement(btnChip, PlacementMode.Bottom);

        var chipFlyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        foreach (var entry in EntriesManager.Entries)
        {
            var item = new MenuFlyoutItem { Text = entry.Label, Tag = entry.Id };
            item.Click += (s, e) => SwitchTabEntry(tab, entry.Id);
            chipFlyout.Items.Add(item);
        }
        chipFlyout.Items.Add(new MenuFlyoutSeparator());
        var subFlyout = new MenuFlyoutSubItem { Text = "快捷扫码登录..." };
        foreach (var p in EntriesManager.Providers)
        {
            var pItem = new MenuFlyoutItem { Text = p.Label, Tag = p.Id };
            pItem.Click += (s, e) => SwitchTabProvider(tab, p.Id);
            subFlyout.Items.Add(pItem);
        }
        chipFlyout.Items.Add(subFlyout);
        var webFlyout = new MenuFlyoutSubItem { Text = "官方网页登录..." };
        foreach (var p in EntriesManager.WebProviders)
        {
            var pItem = new MenuFlyoutItem { Text = p.Label, Tag = p.Id };
            pItem.Click += (s, e) => SwitchTabWebLogin(tab, p.Id);
            webFlyout.Items.Add(pItem);
        }
        chipFlyout.Items.Add(webFlyout);
        btnChip.Click += (_, _) => chipFlyout.ShowAt(btnChip);

        // 2. 账号状态或昵称
        var txtNick = new TextBlock
        {
            Text = displayNick,
            FontSize = 12,
            MaxWidth = 90,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = string.IsNullOrEmpty(tab.Nick)
                ? (SolidColorBrush)Application.Current.Resources["HeroTextSecondary"]
                : (SolidColorBrush)Application.Current.Resources["HeroTextPrimary"]
        };

        // 3. 静音控制按键
        var btnSound = new Button
        {
            Content = new FontIcon { Glyph = tab.Muted ? "\uE74F" : "\uE767", FontSize = 11 },
            Padding = new Thickness(2),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Width = 22,
            Height = 22,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(btnSound, tab.Muted ? "取消静音" : "静音此标签");
        ToolTipService.SetPlacement(btnSound, PlacementMode.Bottom);
        btnSound.Click += (s, e) =>
        {
            tab.Muted = !tab.Muted;
            if (tab.WebView.CoreWebView2 != null)
            {
                tab.WebView.CoreWebView2.IsMuted = tab.Muted;
            }
            UpdateTabHeader(tab);
        };

        headerPanel.Children.Add(txtSlot);
        headerPanel.Children.Add(btnChip);
        headerPanel.Children.Add(txtNick);
        headerPanel.Children.Add(btnSound);
        tab.TabItem.Header = headerPanel;

        // 右键菜单：支持快捷双开与重载
        var tabContextFlyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        var itemDualWin = new MenuFlyoutItem
        {
            Text = "在独立新窗口打开此账号 (另起双开)",
            Icon = new FontIcon { Glyph = "\uE78B" }
        };
        itemDualWin.Click += (s, e) =>
        {
            var newWin = new MainWindow(_core, tab.EntryId, tab.ProviderId);
            newWin.Activate();
        };
        tabContextFlyout.Items.Add(itemDualWin);

        var itemReload = new MenuFlyoutItem
        {
            Text = "重新加载此标签页",
            Icon = new FontIcon { Glyph = "\uE72C" }
        };
        itemReload.Click += (s, e) =>
        {
            tab.WebView.CoreWebView2?.Reload();
        };
        tabContextFlyout.Items.Add(itemReload);

        var itemClose = new MenuFlyoutItem
        {
            Text = "关闭此标签页",
            Icon = new FontIcon { Glyph = "\uE711" }
        };
        itemClose.Click += (s, e) => CloseTab(tab);
        tabContextFlyout.Items.Add(itemClose);

        tab.TabItem.ContextFlyout = tabContextFlyout;
        ToolTipService.SetToolTip(tab.TabItem, $"[槽位 {tab.Slot}] 渠道: {chipLabel} | 账号: {displayNick}\n（右键菜单或拖出可独立窗口双开）");
        ToolTipService.SetPlacement(tab.TabItem, PlacementMode.Bottom);
    }

    private async void SwitchTabEntry(TabModel tab, string entryId)
    {
        tab.EntryId = entryId;
        tab.ProviderId = null;
        tab.PendingLoginProvider = null;
        tab.Loaded = false;
        UpdateTabHeader(tab);
        if (_activeTab == tab)
        {
            string chipLabel = EntriesManager.GetChipLabel(entryId, null);
            ShowLoadingOverlay(chipLabel, "正在切换渠道服入口...");
        }
        var entry = EntriesManager.GetEntryById(entryId);
        if (entry != null && tab.WebView.CoreWebView2 != null)
        {
            try
            {
                await RegisterBootstrapAsync(tab);
                tab.WebView.CoreWebView2.Navigate(entry.EntryUrl);
            }
            catch (Exception ex) { ShowTabFailure(tab, "切换渠道失败", ex.Message); }
        }
    }

    private async void SwitchTabProvider(TabModel tab, string providerId)
    {
        var prov = EntriesManager.GetProviderById(providerId);
        if (prov != null)
        {
            tab.ProviderId = providerId;
            tab.EntryId = "guanfu";
            tab.Loaded = false;
            tab.LoginStartedFor = 0;
            tab.LoginRequestProvider = null;
            UpdateTabHeader(tab);

            OpenQrLoginModal(tab, providerId);

            if (tab.WebView.CoreWebView2 != null)
            {
                try
                {
                    await RegisterBootstrapAsync(tab);
                    var cookieManager = tab.WebView.CoreWebView2.CookieManager;
                    var cookies = await cookieManager.GetCookiesAsync("https://web.sanguosha.com");
                    if (!string.Equals(tab.ProviderId, providerId, StringComparison.OrdinalIgnoreCase)) return;
                    foreach (var c in cookies)
                    {
                        cookieManager.DeleteCookie(c);
                    }
                    tab.PendingLoginProvider = providerId;
                    tab.LoginBridgeReady = false;
                    tab.WebView.CoreWebView2.Navigate("https://web.sanguosha.com/login/x/index");
                }
                catch (Exception ex) { ShowQrError(tab, "BRIDGE_NOT_READY", ex.Message); }
            }
        }
    }

    private async void SwitchTabWebLogin(TabModel tab, string providerId)
    {
        var prov = EntriesManager.GetProviderById(providerId);
        if (prov != null)
        {
            tab.ProviderId = providerId;
            tab.EntryId = "guanfu";
            tab.Loaded = false;
            tab.LoginStartedFor = 0;
            tab.LoginRequestProvider = null;
            UpdateTabHeader(tab);

            ShowWebSheetLoading(tab, providerId);

            if (tab.WebView.CoreWebView2 != null)
            {
                try
                {
                    await RegisterBootstrapAsync(tab);
                    tab.PendingLoginProvider = "web:" + providerId;
                    tab.LoginBridgeReady = false;
                    tab.WebView.CoreWebView2.Navigate("https://web.sanguosha.com/login/x/index");
                }
                catch (Exception ex) { ShowTabFailure(tab, "启动网页登录失败", ex.Message); }
            }
        }
    }

    private async Task InitializeTabWebViewAsync(TabModel tab, string? account = null)
    {
        try
        {
            // 独立沙箱容器目录与 Chromium 低内存优化参数
            string userDataBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "jinnangdai-micro", "containers", $"slot_{tab.Slot}");
            Directory.CreateDirectory(userDataBase);

            var envOptions = new CoreWebView2EnvironmentOptions
            {
                // 保持后台标签网络与定时器在线；仅降低后台内存目标，不冻结网页。
                AdditionalBrowserArguments = "--disable-component-update --disable-features=Translate,OptimizationHints --enable-features=WebAssemblyBaseline,WebAssemblyTiering --js-flags=\"--max-old-space-size=512\""
            };
            var env = await CoreWebView2Environment.CreateWithOptionsAsync(null, userDataBase, envOptions);
            await tab.WebView.EnsureCoreWebView2Async(env);

            var coreWv = tab.WebView.CoreWebView2;
            coreWv.Settings.IsStatusBarEnabled = false;
            coreWv.Settings.AreDevToolsEnabled = CoreApp.Current?.DebugMode == true;
            coreWv.IsMuted = tab.Muted;

            // 监听网页硬件与系统权限请求：默认全部阻止，根据设置动态裁决
            coreWv.PermissionRequested += (s, e) =>
            {
                var cur = _settings.Current;
                bool allow = e.PermissionKind switch
                {
                    CoreWebView2PermissionKind.Camera => cur.PermCamera,
                    CoreWebView2PermissionKind.Microphone => cur.PermMicrophone,
                    CoreWebView2PermissionKind.Geolocation => cur.PermGeolocation,
                    CoreWebView2PermissionKind.Notifications => cur.PermNotifications,
                    CoreWebView2PermissionKind.ClipboardRead => cur.PermClipboard,
                    _ => false
                };
                e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                e.Handled = true;
            };

            // 监听标签页独立容器渲染崩溃与未响应，实现进程级故障隔离与自愈
            coreWv.ProcessFailed += (s, e) =>
            {
                DispatcherQueue.TryEnqueue(async () =>
                {
                    if (!_tabs.Contains(tab) || tab.WebView.CoreWebView2 != coreWv) return;
                    System.Diagnostics.Debug.WriteLine($"[ProcessFailed] 容器 slot_{tab.Slot} 异常: {e.ProcessFailedKind}, Reason: {e.Reason}");
                    tab.NeedsWebViewRecreation = e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited;
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                        e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive ||
                        e.ProcessFailedKind == CoreWebView2ProcessFailedKind.FrameRenderProcessExited || tab.NeedsWebViewRecreation)
                    {
                        tab.LoginBridgeReady = false;
                        tab.LoginHandshakeGeneration++;
                        tab.LoginRequest++;
                        tab.LoginStartedFor = 0;
                        tab.LastQrState = null;
                        tab.QrRenderVersion++;
                        if (DateTime.UtcNow - tab.RecoveryWindow > TimeSpan.FromMinutes(1))
                        {
                            tab.RecoveryWindow = DateTime.UtcNow;
                            tab.RecoveryAttempts = 0;
                        }
                        if (++tab.RecoveryAttempts > 2)
                        {
                            ShowTabFailure(tab, "页面连续恢复失败，请手动重试", e.ProcessFailedKind.ToString());
                            return;
                        }
                        if (_activeTab == tab)
                        {
                            string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
                            ShowLoadingOverlay(chipLabel, "检测到当前页面渲染引擎故障，正在自动重置恢复...");
                        }
                        try
                        {
                            if (tab.NeedsWebViewRecreation) await RecreateTabWebViewAsync(tab);
                            else tab.WebView.CoreWebView2?.Reload();
                        }
                        catch (Exception ex) { ShowTabFailure(tab, "页面恢复失败", ex.Message); }
                    }
                });
            };

            // 监听网页标题变化，实时同步至程序标题栏
            coreWv.DocumentTitleChanged += (s, e) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_activeTab == tab)
                    {
                        UpdateWindowTitle(tab);
                    }
                });
            };

            // 注入脚本桥 (Greasemonkey GM_* shim + unified-login + 自适应缩放)
            // 注入极速轻量首屏引导脚本 (~350KB，彻底剥离7.36MB运行时以实现毫秒级极速渲染)
            await RegisterBootstrapAsync(tab);

            // 监听前端 WebMessage 通信
            coreWv.WebMessageReceived += (s, e) => HandleWebMessage(tab, e.WebMessageAsJson, e.Source);

            // Electron 的 preload 会在每个命中的游戏 frame 内注入组件。WebView2 的
            // CoreWebView2.ExecuteScriptAsync 只作用于顶层文档，因此必须单独接管 iframe。
            coreWv.FrameCreated += (s, e) => AttachFrame(tab, e.Frame);

            // 静态资源跨槽位共享缓存 (CDN .sgs / .atlas / .wasm / .png 拦截)
            coreWv.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            coreWv.WebResourceRequested += async (s, e) =>
            {
                string? requestReferrer = null;
                try { requestReferrer = e.Request.Headers.GetHeader("Referer"); } catch { }
                if (GameAdBlockPolicy.ShouldBlock(e.Request.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), requestReferrer))
                {
                    e.Response = env.CreateWebResourceResponse(null, 204, "No Content", "Cache-Control: no-store");
                    return;
                }
                string? range = null;
                try { range = e.Request.Headers.GetHeader("Range"); } catch { }
                if (e.Request.Method.Equals("GET", StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrEmpty(range) &&
                    IsShareableAssetContext(e.ResourceContext) &&
                    Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri))
                {
                    if (SharedAssetCache.IsSharedAsset(uri))
                    {
                        using var deferral = e.GetDeferral();
                        try
                        {
                            var asset = await CoreApp.Current!.SharedAssets.GetOrCreateAssetAsync(uri, requestReferrer);
                            if (asset != null)
                            {
                                string headers = $"Content-Type: {asset.ContentType}\r\nAccess-Control-Allow-Origin: *";
                                e.Response = env.CreateWebResourceResponse(asset.Content.AsRandomAccessStream(), 200, "OK", headers);
                            }
                        }
                        catch (Exception ex)
                        {
                            // Leave Response unset so Chromium can fetch the original resource.
                            System.Diagnostics.Debug.WriteLine($"[SharedAssets] {ex.Message}");
                        }
                    }
                }
            };

            coreWv.NavigationStarting += (s, e) =>
            {
                if (GameAdBlockPolicy.ShouldBlock(e.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), coreWv.Source)) { e.Cancel = true; return; }
                if (TryHandleAppNavigation(tab, e.Uri)) { e.Cancel = true; return; }
                bool restartLoginAfterNavigation = tab.LoginStartedFor > 0 &&
                    tab.LoginStartedFor == tab.LoginRequest &&
                    !string.IsNullOrEmpty(tab.LoginRequestProvider);
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var navUri))
                {
                    string scheme = navUri.Scheme.ToLowerInvariant();

                    if (IsLoginBridgeUrl(e.Uri) && restartLoginAfterNavigation &&
                        !(_webSheetTab == tab && WebSheetOverlay.Visibility == Visibility.Visible))
                    {
                        tab.PendingLoginProvider = tab.ProviderId;
                    }
                    else if (IsGameUrl(e.Uri))
                    {
                        tab.PendingLoginProvider = null;
                        tab.LastQrState = null;
                        tab.LastQrError = null;
                        if (_activeTab == tab) QrLoginOverlay.Visibility = Visibility.Collapsed;
                    }

                    // 1. 安全沙箱：阻断非标准网页外部协议 (cmd:, ms-settings: 等)
                    if (scheme != "http" && scheme != "https" && scheme != "about" && scheme != "data" && scheme != "blob")
                    {
                        e.Cancel = true;
                        System.Diagnostics.Debug.WriteLine($"[Security] Blocked external scheme: {scheme}");

                        return;
                    }
                }

                tab.StartupAds.BeginDocument(e.Uri, DateTimeOffset.UtcNow, topLevel: true);
                // Only a real navigation invalidates the document; cancelled app
                // actions (minimize, etc.) keep the game and its bridges alive.
                tab.LoginBridgeReady = false;
                ForgetRuntimeDocuments(tab);
                tab.NavigationId = e.NavigationId;
                tab.QrRenderVersion++;
                tab.LoginStartedFor = 0;
                tab.LoginRequestProvider = null;
                tab.LoginRequest++;
                tab.LoginHandshakeGeneration++;
                tab.LastQrState = null;
                tab.LastQrError = null;
                tab.FrameUrls.Clear();
                tab.FrameNavigationIds.Clear();

                if (_activeTab == tab)
                {
                    TxtLoadingStage.Text = "正在连接渠道服务器并建立安全通道...";
                }
            };

            coreWv.NewWindowRequested += (s, e) =>
            {
                e.Handled = true;
                if (GameAdBlockPolicy.ShouldBlock(e.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), coreWv.Source)) return;
                if (TryHandleAppNavigation(tab, e.Uri)) return;
                if (System.Text.RegularExpressions.Regex.IsMatch(e.Uri, @"\.(?:user|meta)\.js(?:[?#]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var newWindowUri) && NavigationPolicy.IsSafeHttpUri(newWindowUri))
                {
                    try { coreWv.Navigate(newWindowUri.AbsoluteUri); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Navigation] 新窗口导航失败: {ex.Message}"); }
                }
            };

            coreWv.DOMContentLoaded += async (s, e) =>
            {
                if (e.NavigationId != tab.NavigationId) return;
                if (_activeTab == tab)
                {
                    tab.WebView.Opacity = 1.0;
                    TxtLoadingStage.Text = "页面架构就绪，正在装载游戏场景...";
                }
                if (IsGameUrl(coreWv.Source))
                {
                    await InjectGameEnhancementsAsync(tab, null, coreWv.Source, e.NavigationId);
                }
            };

            coreWv.NavigationCompleted += (s, e) =>
            {
                if (e.NavigationId != tab.NavigationId) return;
                UpdateNavButtons();
                tab.Loaded = true;
                if (e.IsSuccess && !string.IsNullOrEmpty(tab.PendingLoginProvider) && IsLoginBridgeUrl(coreWv.Source))
                {
                    StartLoginBridgeHandshake(tab);
                }
                else if (!e.IsSuccess && !string.IsNullOrEmpty(tab.PendingLoginProvider))
                {
                    ShowQrError(tab, "NETWORK_ERROR", e.WebErrorStatus.ToString());
                }
                if (_activeTab == tab)
                {
                    tab.WebView.Opacity = 1.0;
                    if (e.IsSuccess)
                    {
                        TxtLoadingStage.Text = "加载就绪，即将进入游戏...";
                        DispatcherQueue.TryEnqueue(async () =>
                        {
                            await Task.Delay(180);
                            if (_activeTab == tab)
                            {
                                FadeOutLoadingOverlay();
                            }
                        });

                    }
                    else
                    {
                        TxtLoadingStage.Text = $"网络连接异常: {e.WebErrorStatus}";
                        BtnLoadingRetry.Visibility = Visibility.Visible;
                        if (!string.IsNullOrEmpty(tab.ProviderId)) ShowQrError(tab, "NETWORK_ERROR");
                    }
                }
            };

            var entry = EntriesManager.GetEntryById(tab.EntryId) ?? EntriesManager.Entries[0];
            coreWv.Navigate(entry.EntryUrl);

            tab.Initialized = true;
        }
        catch (Exception ex)
        {
            ShowTabFailure(tab, "WebView2 初始化失败", ex.Message);
            try
            {
                string crashLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [InitializeTabWebViewAsync Exception] {ex}\n\n");
            }
            catch { }
        }
    }

    private async Task RegisterBootstrapAsync(TabModel tab)
    {
        var webView = tab.WebView.CoreWebView2;
        if (webView == null) return;
        int version = ++tab.BootstrapRegistrationVersion;
        string script = CoreApp.Current!.Injector.BuildBootstrapScript(tab.Slot, tab.EntryId, null, tab.ProviderId);
        string newId = await webView.AddScriptToExecuteOnDocumentCreatedAsync(script);
        if (version != tab.BootstrapRegistrationVersion || !_tabs.Contains(tab))
        {
            webView.RemoveScriptToExecuteOnDocumentCreated(newId);
            return;
        }
        string? oldId = tab.ScriptId;
        tab.ScriptId = newId;
        if (!string.IsNullOrEmpty(oldId)) webView.RemoveScriptToExecuteOnDocumentCreated(oldId);
    }

    private async Task RecreateTabWebViewAsync(TabModel tab)
    {
        ForgetRuntimeDocuments(tab);
        var previous = tab.WebView;
        WebViewContainer.Children.Remove(previous);
        try { previous.Close(); } catch { }
        tab.WebView = new WebView2
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = _activeTab == tab ? Visibility.Visible : Visibility.Collapsed,
            Opacity = 0, DefaultBackgroundColor = ColorHelper.FromArgb(255, 18, 18, 20)
        };
        tab.ScriptId = null;
        tab.Initialized = false;
        tab.Loaded = false;
        tab.NeedsWebViewRecreation = false;
        tab.PendingLoginProvider = tab.ProviderId;
        WebViewContainer.Children.Add(tab.WebView);
        await InitializeTabWebViewAsync(tab);
    }

    private void ShowTabFailure(TabModel tab, string message, string detail)
    {
        System.Diagnostics.Debug.WriteLine($"[WebView] {message}: {detail}");
        if (_activeTab != tab) return;
        ShowLoadingOverlay(EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId), $"{message}: {detail}");
        LoadingRing.IsActive = false;
        BtnLoadingRetry.Visibility = Visibility.Visible;
    }

    private async void HandleWebMessage(TabModel tab, string json, string source, CoreWebView2Frame? frame = null)
    {
        try
        {
            if (!_tabs.Contains(tab) || (!IsGameUrl(source) && !IsLoginBridgeUrl(source) &&
                !string.Equals(source, EntriesManager.GetEntryById(tab.EntryId)?.EntryUrl, StringComparison.OrdinalIgnoreCase))) return;
            ulong documentNavigationId = frame != null
                ? (tab.FrameNavigationIds.TryGetValue(frame, out var id) ? id : 0)
                : tab.NavigationId;
            bool IsSameDocument() => _tabs.Contains(tab) && (frame == null
                ? tab.NavigationId == documentNavigationId
                : frame.IsDestroyed() == 0 && tab.FrameNavigationIds.TryGetValue(frame, out var currentId) && currentId == documentNavigationId);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string type = root.TryGetProperty("type", out var tProp) ? tProp.GetString() ?? "" : "";

            if (type == "jnd-runtime-cache")
            {
                if (!IsGameUrl(source)) return;
                int requestId = root.GetProperty("requestId").GetInt32();
                string operation = root.GetProperty("operation").GetString() ?? "";
                var payload = root.GetProperty("payload").Clone();
                object? value = null;
                string? error = null;
                try
                {
                    value = await Task.Run<object?>(() =>
                    {
                        var injector = CoreApp.Current!.Injector;
                        if (operation == "read") return injector.ReadRuntimeCache();
                        if (operation == "commit") { injector.CommitRuntimeCache(payload); return true; }
                        if (operation == "sha256")
                        {
                            string encoded = payload.GetString() ?? "";
                            if (encoded.Length > 32 * 1024 * 1024) throw new InvalidDataException("更新文件超过大小限制");
                            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(encoded))).ToLowerInvariant();
                        }
                        throw new InvalidDataException("不支持的更新操作");
                    });
                }
                catch (Exception ex) { error = ex.Message; }
                if (!IsSameDocument()) return;
                string response = JsonSerializer.Serialize(new { type = "jnd-runtime-cache-result", requestId, value, error });
                if (frame != null) frame.PostWebMessageAsJson(response);
                else tab.WebView.CoreWebView2.PostWebMessageAsJson(response);
            }
            else if (type == "gm-xhr")
            {
                string clientReqId = root.GetProperty("reqId").GetString() ?? "";
                string hostReqId = $"slot_{tab.Slot}:{clientReqId}";
                string detailsJson = root.GetProperty("details").GetRawText();
                var connects = new List<string> { "sanguosha.com", "qq.com", "biligame.com", "heytapmobi.com", "xiaomi.com", "vivo.com.cn", "huawei.com", "hihonorcloud.com" };

                string resJson = await tab.GmRequests.ExecuteRequestAsync(hostReqId, detailsJson, connects);

                string responseJson = JsonSerializer.Serialize(new
                {
                    type = "jnd-gm-xhr-response",
                    reqId = clientReqId,
                    payload = JsonSerializer.Deserialize<object>(resJson)
                });
                if (!IsSameDocument()) return;
                if (frame != null) frame.PostWebMessageAsJson(responseJson);
                else tab.WebView.CoreWebView2.PostWebMessageAsJson(responseJson);
            }
            else if (type == "gm-xhr-abort")
            {
                string clientReqId = root.GetProperty("reqId").GetString() ?? "";
                tab.GmRequests.AbortRequest($"slot_{tab.Slot}:{clientReqId}");
            }
            else if (type == "gm-store-set")
            {
                string key = root.GetProperty("key").GetString() ?? "";
                var val = root.GetProperty("value").Clone();
                CoreApp.Current!.GmStorage.SetValue(tab.Slot, "unified-login", key, val);
                ShowStorageWarning(CoreApp.Current.GmStorage.LastPersistenceError);
            }
            else if (type == "gm-store-delete")
            {
                string key = root.GetProperty("key").GetString() ?? "";
                CoreApp.Current!.GmStorage.DeleteValue(tab.Slot, "unified-login", key);
                ShowStorageWarning(CoreApp.Current.GmStorage.LastPersistenceError);
            }
            else if (type == "credential-submit")
            {
                if (frame != null || !IsLoginBridgeUrl(source)) return;
                if (_settings.Current.Manager)
                {
                    string acc = root.GetProperty("account").GetString() ?? "";
                    string pwd = root.GetProperty("password").GetString() ?? "";
                    PromptSaveCredential(tab.EntryId, acc, pwd);
                }
            }
            else if (type == "credential-query")
            {
                if (frame != null || !IsLoginBridgeUrl(source)) return;
                var cred = CoreApp.Current!.Credentials.Get(tab.EntryId);
                ShowStorageWarning(CoreApp.Current.Credentials.LastPersistenceError ??
                    CoreApp.Current.Credentials.LastReadError ?? CoreApp.Current.Credentials.RecoveryNotice);
                if (cred != null && !string.IsNullOrEmpty(cred.Account) && !string.IsNullOrEmpty(cred.Password))
                {
                    tab.WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                    {
                        type = "credential-fill",
                        account = cred.Account,
                        password = cred.Password
                    }));
                }
            }
            else if (type == "jnd-login-web-url-result")
            {
                if (frame != null || !IsLoginBridgeUrl(source)) return;
                if (root.TryGetProperty("slot", out var webSlotProp) &&
                    (!webSlotProp.TryGetInt32(out var webSlot) || webSlot != tab.Slot)) return;
                string? targetUrl = root.TryGetProperty("url", out var u) ? u.GetString() : null;
                string provider = root.TryGetProperty("provider", out var providerProp) ? providerProp.GetString() ?? "" : "";
                string? error = root.TryGetProperty("error", out var errorProp) && errorProp.ValueKind != JsonValueKind.Null
                    ? errorProp.GetString()
                    : null;
                int reqId = root.TryGetProperty("reqId", out var reqProp) && reqProp.TryGetInt32(out var parsedReq) ? parsedReq : 0;
                OnWebUrlResult(tab, provider, reqId, targetUrl, error);
            }
            else if (type == "jnd-login-bridge-ready")
            {
                if (!root.TryGetProperty("slot", out var slotProp) || !slotProp.TryGetInt32(out var slot) || slot != tab.Slot)
                    return;
                if (!root.TryGetProperty("generation", out var generationProp) ||
                    !generationProp.TryGetInt32(out var generation) || generation != tab.LoginHandshakeGeneration ||
                    !IsLoginBridgeUrl(source) || !IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source)) return;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (IsSameDocument() && generation == tab.LoginHandshakeGeneration && IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source))
                        OnLoginBridgeReady(tab);
                });
            }
            else if (type == "jnd-login-state")
            {
                if (!IsLoginBridgeUrl(source)) return;
                if (!IsCurrentLoginState(tab, root, out var stateElem)) return;
                // JsonElement belongs to the parsed document; clone before the UI queue outlives it.
                var messageCopy = root.Clone();
                var stateCopy = stateElem.Clone();
                if (stateCopy.ValueKind != JsonValueKind.Object) return;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (IsSameDocument() && IsCurrentLoginState(tab, messageCopy, out _)) UpdateQrLoginState(tab, stateCopy);
                });
            }
            else if (type == "request-game-enhancements")
            {
                if (root.TryGetProperty("slot", out var enhancementSlotProp) &&
                    (!enhancementSlotProp.TryGetInt32(out var enhancementSlot) || enhancementSlot != tab.Slot)) return;
                DispatcherQueue.TryEnqueue(async () =>
                {
                    string candidate = frame != null
                        ? (tab.FrameUrls.TryGetValue(frame, out var known) ? known : source)
                        : tab.WebView.CoreWebView2?.Source ?? source;
                    if (IsGameUrl(candidate))
                    {
                        await InjectGameEnhancementsAsync(tab, frame, candidate);
                    }
                });
            }
            else if (type == "jnd-game-viewport-scale")
            {
                if (_settings.Current.GameViewportMode != GameViewportMode.Manual || !IsGameUrl(source) || !IsSameDocument() ||
                    !root.TryGetProperty("scale", out var scaleProp) ||
                    !scaleProp.TryGetDouble(out var scale) || !double.IsFinite(scale)) return;
                _settings.SetExperimentalGameViewportScale(scale);
            }
            else if (type == "open-settings-updates")
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    OpenSettingsAt("Updates");
                });
            }
            else if (type == "runtime-version-report")
            {
                if (!IsGameUrl(source) || !IsSameDocument()) return;
                string component = root.TryGetProperty("component", out var cProp) ? cProp.GetString() ?? "" : "";
                string ver = root.TryGetProperty("version", out var vProp) ? vProp.GetString() ?? "" : "";
                string token = root.TryGetProperty("documentToken", out var tokenProp) ? tokenProp.GetString() ?? "" : "";
                string? CurrentToken() => frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame);
                if (!string.IsNullOrEmpty(token) && token == CurrentToken())
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (IsSameDocument() && token == CurrentToken() &&
                            CoreApp.Current?.BuiltInPluginUpdates.ReportRuntimeVersion(token, component, ver) == true)
                            _settings.UpdateComponentVersion(component, ver);
                    });
                }
            }
            else if (type == "account-identity" || type == "landing-state")
            {
                string nick = root.TryGetProperty("nickname", out var np) ? np.GetString() ?? "" : "";
                if (!string.IsNullOrEmpty(nick))
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        tab.Nick = nick;
                        UpdateTabHeader(tab);
                        if (_activeTab == tab)
                        {
                            UpdateWindowTitle(tab);
                        }
                    });
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[WebMessage] 处理异常: {ex.Message}");
        }
    }

    private bool IsCurrentLoginState(TabModel tab, JsonElement root, out JsonElement state)
    {
        return LoginStatePolicy.TryGetCurrent(root, tab.Slot, tab.LoginRequest, tab.LoginStartedFor, tab.LoginRequestProvider, out state);
    }

    private void PromptSaveCredential(string entryId, string account, string password)
    {
        var mode = CoreApp.Current!.Credentials.Compare(entryId, account, password);
        if (mode == null) return;

        _pendingSaveEntry = entryId;
        TxtSaveTitle.Text = mode == "changed" ? "更新密码？" : "保存密码到凭据箱？";
        TxtSaveAccount.Text = account;
        TxtSavePassword.Password = password;
        SavePromptCard.Visibility = Visibility.Visible;
    }

    private void BtnConfirmSave_Click(object sender, RoutedEventArgs e)
    {
        if (!CoreApp.Current!.Credentials.Set(_pendingSaveEntry, TxtSaveAccount.Text, TxtSavePassword.Password))
        {
            TxtSaveTitle.Text = CoreApp.Current.Credentials.LastPersistenceError ?? "凭据保存失败，变更仅在当前会话保留，请重试";
            return;
        }
        SavePromptCard.Visibility = Visibility.Collapsed;
    }

    private void BtnCancelSave_Click(object sender, RoutedEventArgs e)
    {
        SavePromptCard.Visibility = Visibility.Collapsed;
    }

    private void ShowStorageWarning(string? error)
    {
        if (string.IsNullOrEmpty(error)) return;
        PersistenceWarning.Message = error;
        PersistenceWarning.IsOpen = true;
    }

    private void OpenQrLoginModal(TabModel tab, string providerId)
    {
        var prov = EntriesManager.GetProviderById(providerId);
        string provLabel = prov?.Label ?? providerId;
        string cleanTitle = provLabel.Replace(" 扫码登录", "").Replace(" - ", " · ");
        TxtQrProvider.Text = $"{cleanTitle} 扫码安全登录";
        ImgQrBrand.Source = Helpers.BrandIconHelper.GetBrandIcon(providerId);

        QrLoadingPanel.Visibility = Visibility.Visible;
        ImgQrCode.Visibility = Visibility.Collapsed;
        QrConfirmedPanel.Visibility = Visibility.Collapsed;
        BtnQrRetry.Visibility = Visibility.Collapsed;

        TxtQrStage.Text = "正在获取二维码";
        TxtQrSubStage.Text = "正在连接扫码授权网关...";
        QrLoginOverlay.Visibility = Visibility.Visible;
    }

    private async void UpdateQrLoginState(TabModel tab, JsonElement state)
    {
        int renderVersion = ++tab.QrRenderVersion;
        tab.LastQrState = state.Clone();
        if (_activeTab != tab) return;

        string qr = state.TryGetProperty("qr", out var qProp) ? qProp.GetString() ?? "" : "";
        string text = state.TryGetProperty("text", out var tProp) ? tProp.GetString() ?? "" : "";
        string stage = state.TryGetProperty("stage", out var sProp) ? sProp.GetString() ?? "" : "";
        string provider = state.TryGetProperty("provider", out var pProp) ? pProp.GetString() ?? "" : "";
        bool hasError = state.TryGetProperty("error", out var eProp) && eProp.ValueKind == JsonValueKind.Object;

        // 1. 成功进入游戏状态，平滑关闭弹窗
        if (stage is "ready" or "done" or "logged_in")
        {
            tab.LastQrState = null;
            QrLoginOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        // 2. 确保弹窗可见
        QrLoginOverlay.Visibility = Visibility.Visible;

        // 3. 更新标题与品牌图标
        if (!string.IsNullOrEmpty(provider))
        {
            var pEntry = EntriesManager.GetProviderById(provider);
            string provLabel = pEntry?.Label ?? provider;
            string cleanTitle = provLabel.Replace(" 扫码登录", "").Replace(" - ", " · ");
            TxtQrProvider.Text = $"{cleanTitle} 扫码安全登录";
            ImgQrBrand.Source = Helpers.BrandIconHelper.GetBrandIcon(provider);
        }

        // 4. 阶段映射与界面切换 (对标原版 qrStage)
        if (hasError)
        {
            string errCode = eProp.TryGetProperty("code", out var cVal) ? cVal.GetString() ?? "" : "ERROR";
            string resolvedReason = QrCopyHelper.ResolveReason(errCode, tab.ProviderId);
            QrLoadingPanel.Visibility = Visibility.Collapsed;
            ImgQrCode.Visibility = Visibility.Collapsed;
            QrConfirmedPanel.Visibility = Visibility.Collapsed;
            BtnQrRetry.Visibility = Visibility.Visible;
            TxtQrErrorMsg.Text = resolvedReason;
            TxtQrStage.Text = resolvedReason;
            TxtQrSubStage.Text = "点击上方卡片重新获取二维码";
            return;
        }

        if (stage == "waiting_confirmation" || stage == "confirm")
        {
            QrLoadingPanel.Visibility = Visibility.Collapsed;
            ImgQrCode.Visibility = Visibility.Collapsed;
            BtnQrRetry.Visibility = Visibility.Collapsed;
            QrConfirmedPanel.Visibility = Visibility.Visible;
            TxtQrStage.Text = "已扫码";
            TxtQrSubStage.Text = "请在手机上确认登录";
            return;
        }

        if (stage == "exchanging")
        {
            QrLoadingPanel.Visibility = Visibility.Visible;
            ImgQrCode.Visibility = Visibility.Collapsed;
            BtnQrRetry.Visibility = Visibility.Collapsed;
            QrConfirmedPanel.Visibility = Visibility.Collapsed;
            TxtQrStage.Text = "正在登录";
            TxtQrSubStage.Text = "正在换取游戏授权通道...";
            return;
        }

        if (!string.IsNullOrEmpty(qr))
        {
            if (!QrPayloadDecoder.TryDecode(qr, out var imgBytes, out var isSvg, out var decodeError))
            {
                ShowQrError(tab, "QR_ENCODING_FAILED", decodeError);
                return;
            }
            try
            {
                if (isSvg)
                {
                    var svg = new Microsoft.UI.Xaml.Media.Imaging.SvgImageSource();
                    using var ms = new MemoryStream(imgBytes);
                    var status = await svg.SetSourceAsync(ms.AsRandomAccessStream());
                    if (renderVersion != tab.QrRenderVersion || _activeTab != tab) return;
                    if (status != SvgImageSourceLoadStatus.Success) throw new InvalidDataException("二维码 SVG 图像无效");
                    ImgQrCode.Source = svg;
                }
                else
                {
                    using var ms = new MemoryStream(imgBytes);
                    var bmp = new BitmapImage();
                    bmp.SetSource(ms.AsRandomAccessStream());
                    ImgQrCode.Source = bmp;
                }

                QrLoadingPanel.Visibility = Visibility.Collapsed;
                ImgQrCode.Visibility = Visibility.Visible;
                BtnQrRetry.Visibility = Visibility.Collapsed;
                QrConfirmedPanel.Visibility = Visibility.Collapsed;

                var pEntry = EntriesManager.GetProviderById(provider.Length > 0 ? provider : (tab.ProviderId ?? ""));
                string app = pEntry?.ChipLabel ?? "手机客户端";
                TxtQrStage.Text = $"用手机{app}扫码";
                TxtQrSubStage.Text = !string.IsNullOrEmpty(text) ? text : "扫码后在手机上确认登录";
            }
            catch (Exception ex)
            {
                if (renderVersion != tab.QrRenderVersion || _activeTab != tab) return;
                System.Diagnostics.Debug.WriteLine($"[QR] 解码失败: {ex.Message}");
                ShowQrError(tab, "QR_ENCODING_FAILED", ex.Message);
            }
        }
        else
        {
            // 尚未拿到二维码图片时显示加载圈
            QrLoadingPanel.Visibility = Visibility.Visible;
            ImgQrCode.Visibility = Visibility.Collapsed;
            BtnQrRetry.Visibility = Visibility.Collapsed;
            QrConfirmedPanel.Visibility = Visibility.Collapsed;
            TxtQrStage.Text = "正在获取二维码";
            TxtQrSubStage.Text = !string.IsNullOrEmpty(text) ? text : "正在连接扫码授权网关...";
        }
    }

    private void BtnQrRetry_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab?.WebView.CoreWebView2 != null && !string.IsNullOrEmpty(_activeTab.ProviderId))
        {
            string provider = _activeTab.ProviderId;
            int canceledRequest = _activeTab.LoginStartedFor;
            _activeTab.LoginRequest++;
            _activeTab.LoginStartedFor = 0;
            _activeTab.LoginRequestProvider = null;
            _activeTab.LastQrState = null;
            _activeTab.WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "jnd-login-cancel",
                requestId = canceledRequest
            }));
            StartQrLoginRequest(_activeTab, provider);
        }
    }

    private void BtnCancelQr_Click(object sender, RoutedEventArgs e)
    {
        QrLoginOverlay.Visibility = Visibility.Collapsed;
        if (_activeTab != null)
        {
            _activeTab.QrRenderVersion++;
            // Invalidate the request before sending cancel so a late provider
            // callback cannot resurrect the old QR state or overwrite a retry.
            _activeTab.LoginRequest++;
            _activeTab.LoginStartedFor = 0;
            _activeTab.LoginRequestProvider = null;
            _activeTab.PendingLoginProvider = null;
            _activeTab.LastQrState = null;
            if (_activeTab.WebView.CoreWebView2 != null)
            {
                _activeTab.WebView.CoreWebView2.PostWebMessageAsJson("{\"type\":\"jnd-login-cancel\"}");
                try
                {
                    _ = _activeTab.WebView.CoreWebView2.ExecuteScriptAsync("if(window.__JND_UNIFIED_LOGIN && typeof window.__JND_UNIFIED_LOGIN.cancel==='function'){ window.__JND_UNIFIED_LOGIN.cancel(); }");
                }
                catch { }
            }
        }
    }

    private void QrLoginOverlay_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (e.OriginalSource == QrLoginOverlay)
        {
            BtnCancelQr_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void RootGrid_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.F12 && CoreApp.Current?.DebugMode == true)
        {
            e.Handled = true;
            if (e.KeyStatus.WasKeyDown) return;
            // WebView focus uses Chromium's native F12 accelerator; native-control focus
            // reaches this handler instead. Do not also register a browser accelerator.
            var view = WebSheetOverlay.Visibility == Visibility.Visible ? WebSheetWebView : _activeTab?.WebView;
            try { view?.CoreWebView2?.OpenDevToolsWindow(); }
            catch (Exception ex) { ShowStorageWarning("开发人员工具打开失败：" + ex.Message); }
        }
        else if (e.Key == Windows.System.VirtualKey.F11)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            if (this.AppWindow?.Presenter?.Kind == Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen)
            {
                this.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Default);
                e.Handled = true;
            }
            else if (QrLoginOverlay.Visibility == Visibility.Visible)
            {
                BtnCancelQr_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
        }
    }

    private void ToggleFullScreen()
    {
        if (this.AppWindow == null) return;
        if (this.AppWindow.Presenter?.Kind == Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen)
        {
            this.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Default);
        }
        else
        {
            this.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen);
        }
    }

    private void MainTabView_AddTabButtonClick(TabView sender, object args)
    {
        CreateNewTab(_settings.Current.LastEntry, _settings.Current.PreferredProvider);
    }

    private void MainTabView_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is TabModel tab)
        {
            CloseTab(tab);
        }
    }

    private void CloseTab(TabModel tab)
    {
        ForgetRuntimeDocuments(tab);
        _tabs.Remove(tab);
        MainTabView.TabItems.Remove(tab.TabItem);
        WebViewContainer.Children.Remove(tab.WebView);
        tab.WebView.Close();

        _settings.RememberClosedTab(new ClosedTabRecord
        {
            Slot = tab.Slot,
            EntryId = tab.EntryId,
            Provider = tab.ProviderId,
            Nick = tab.Nick,
            ClosedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        });

        if (!_tabs.Any())
        {
            CreateNewTab(_settings.Current.LastEntry);
        }
    }

    private void MainTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MainTabView.SelectedItem is TabViewItem selectedItem && selectedItem.Tag is TabModel tab)
        {
            _activeTab = tab;
            foreach (var t in _tabs)
            {
                bool isActive = (t == tab);
                t.WebView.Opacity = isActive ? 1.0 : 0.0;
                t.WebView.IsHitTestVisible = isActive;
                Microsoft.UI.Xaml.Controls.Canvas.SetZIndex(t.WebView, isActive ? 10 : 0);

                if (t.WebView.CoreWebView2 != null)
                {
                    try
                    {
                        // 内存智能回收优化：非激活后台标签进入 Low 内存节能状态，激活前台标签恢复 Normal 性能
                        t.WebView.CoreWebView2.MemoryUsageTargetLevel = isActive
                            ? CoreWebView2MemoryUsageTargetLevel.Normal
                            : CoreWebView2MemoryUsageTargetLevel.Low;
                    }
                    catch { }
                }
            }
            UpdateWindowTitle(tab);
            UpdateNavButtons();

            if (tab.LastQrState != null)
            {
                UpdateQrLoginState(tab, tab.LastQrState.Value);
            }
            else
            {
                QrLoginOverlay.Visibility = Visibility.Collapsed;
            }

            if (tab.Loaded)
            {
                tab.WebView.Opacity = 1.0;
                LoadingOverlay.Visibility = Visibility.Collapsed;
                LoadingRing.IsActive = false;
            }
            else
            {
                string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
                ShowLoadingOverlay(chipLabel, "正在载入游戏视域...");
            }
        }
    }

    private void UpdateWindowTitle(TabModel tab)
    {
        string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
        string docTitle = tab.WebView.CoreWebView2?.DocumentTitle ?? "";
        string detail = !string.IsNullOrEmpty(tab.Nick)
            ? tab.Nick
            : (!string.IsNullOrWhiteSpace(docTitle) ? docTitle : chipLabel);

        this.Title = $"锦囊妙计 · 三国杀微端 - {chipLabel}{(string.IsNullOrEmpty(detail) ? "" : $" ({detail})")}";
    }

    private async Task InjectGameEnhancementsAsync(TabModel tab, CoreWebView2Frame? frame = null, string? documentUrl = null, ulong navigationId = 0)
    {
        if (navigationId == 0) navigationId = frame != null
            ? (tab.FrameNavigationIds.TryGetValue(frame, out var frameId) ? frameId : 0)
            : tab.NavigationId;
        string currentUrl = documentUrl ?? tab.WebView.CoreWebView2?.Source ?? string.Empty;
        if (!IsGameUrl(currentUrl)) return;
        if (frame != null && frame.IsDestroyed() != 0) return;

        // WebView2 also returns JSON null if a script could not run before
        // ContentLoading. Require the explicit result from the injected script.
        const int maxAttempts = 3;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (frame != null)
            {
                if (frame.IsDestroyed() != 0 ||
                    !tab.FrameUrls.TryGetValue(frame, out var knownUrl) ||
                    !string.Equals(knownUrl, currentUrl, StringComparison.OrdinalIgnoreCase) ||
                    (navigationId != 0 && (!tab.FrameNavigationIds.TryGetValue(frame, out var knownNavigationId) || knownNavigationId != navigationId)))
                {
                    return;
                }
            }
            else if (tab.WebView.CoreWebView2 == null ||
                     (navigationId != 0 && tab.NavigationId != navigationId) ||
                     !string.Equals(tab.WebView.CoreWebView2.Source, currentUrl, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            try
            {
                var activePlugins = CoreApp.Current?.Plugins.GetStartupRecords().Values ?? Enumerable.Empty<PluginMeta>();
                string enhScript = CoreApp.Current?.Injector.BuildGameEnhancementsScript(
                    tab.Slot, tab.EntryId, activePlugins, _settings.Current.GameViewportMode,
                    _settings.Current.ExperimentalGameViewportScale) ?? "";
                if (string.IsNullOrEmpty(enhScript)) return;
                string? token = frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame);
                if (token == null)
                {
                    token = Guid.NewGuid().ToString("N");
                    if (frame == null) tab.RuntimeReportToken = token; else tab.FrameReportTokens[frame] = token;
                    CoreApp.Current?.BuiltInPluginUpdates.RegisterDocument(token);
                }
                enhScript = "window.__JND_REPORT_TOKEN = " + JsonSerializer.Serialize(token) + ";\n" + enhScript;
                string result = frame != null
                    ? await frame.ExecuteScriptAsync(enhScript)
                    : await tab.WebView.CoreWebView2!.ExecuteScriptAsync(enhScript);
                using var status = JsonDocument.Parse(result);
                if (status.RootElement.ValueKind == JsonValueKind.Object &&
                    status.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True) return;
                System.Diagnostics.Debug.WriteLine($"[InjectGameEnhancements] attempt {attempt}: {result}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InjectGameEnhancements] 异常 ({currentUrl}), attempt {attempt}/{maxAttempts}: {ex.Message}");
            }
            if (attempt < maxAttempts) await Task.Delay(TimeSpan.FromMilliseconds(attempt * 250));
        }
        if (frame != null && (frame.IsDestroyed() != 0 || !tab.FrameNavigationIds.TryGetValue(frame, out var finalId) || finalId != navigationId)) return;
        if (frame == null && navigationId != 0 && tab.NavigationId != navigationId) return;
        ShowTabFailure(tab, "小抄或锦囊袋加载失败，请重试", "组件未完成初始化");
    }

    private void AttachFrame(TabModel tab, CoreWebView2Frame frame)
    {
        if (frame == null || frame.IsDestroyed() != 0) return;
        if (tab.FrameUrls.ContainsKey(frame)) return;
        tab.FrameUrls[frame] = string.Empty;
        frame.FrameCreated += (s, e) => AttachFrame(tab, e.Frame);
        frame.NavigationStarting += (s, e) =>
        {
            string? frameSource = tab.FrameUrls.TryGetValue(frame, out var currentFrameUrl) ? currentFrameUrl : null;
            if (GameAdBlockPolicy.ShouldBlock(e.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), frameSource)) { e.Cancel = true; return; }
                if (TryHandleAppNavigation(tab, e.Uri)) { e.Cancel = true; return; }
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var destination) &&
                destination.Scheme != "http" && destination.Scheme != "https" && destination.Scheme != "about" &&
                destination.Scheme != "data" && destination.Scheme != "blob") { e.Cancel = true; return; }
            tab.StartupAds.BeginDocument(e.Uri, DateTimeOffset.UtcNow, topLevel: false);
            if (tab.FrameReportTokens.Remove(frame, out var oldToken)) CoreApp.Current?.BuiltInPluginUpdates.ForgetDocument(oldToken);
            tab.FrameUrls[frame] = e.Uri ?? string.Empty;
            tab.FrameNavigationIds[frame] = e.NavigationId;
            if (IsGameUrl(e.Uri))
            {
                tab.WebView.CoreWebView2?.PostWebMessageAsJson("{\"type\":\"jnd-landing-game-started\"}");
                tab.PendingLoginProvider = null;
                tab.LoginRequest++;
                tab.LoginStartedFor = 0;
                tab.LastQrState = null;
                tab.QrRenderVersion++;
                if (_activeTab == tab) QrLoginOverlay.Visibility = Visibility.Collapsed;
            }
        };
        frame.DOMContentLoaded += async (s, e) =>
        {
            if (frame.IsDestroyed() != 0 || !tab.FrameUrls.TryGetValue(frame, out var url) || !IsGameUrl(url) ||
                !tab.FrameNavigationIds.TryGetValue(frame, out var navigationId) || navigationId != e.NavigationId) return;
            await InjectGameEnhancementsAsync(tab, frame, url, e.NavigationId);
        };
        frame.NavigationCompleted += async (s, e) =>
        {
            if (frame.IsDestroyed() != 0 || !e.IsSuccess || !tab.FrameUrls.TryGetValue(frame, out var url) || !IsGameUrl(url) ||
                !tab.FrameNavigationIds.TryGetValue(frame, out var navigationId) || navigationId != e.NavigationId) return;
            // DOMContentLoaded is normally sufficient; this second guarded attempt covers
            // about:blank -> game redirects where WebView2 can omit the frame event.
            await InjectGameEnhancementsAsync(tab, frame, url, e.NavigationId);
        };
        frame.WebMessageReceived += (s, e) =>
        {
            if (frame.IsDestroyed() != 0) return;
            HandleWebMessage(tab, e.WebMessageAsJson, e.Source, frame);
        };
        frame.Destroyed += (s, e) =>
        {
            if (tab.FrameReportTokens.Remove(frame, out var token)) CoreApp.Current?.BuiltInPluginUpdates.ForgetDocument(token);
            tab.FrameUrls.Remove(frame);
            tab.FrameNavigationIds.Remove(frame);
        };
    }

    private static void ForgetRuntimeDocuments(TabModel tab)
    {
        var updates = CoreApp.Current?.BuiltInPluginUpdates;
        if (tab.RuntimeReportToken != null) updates?.ForgetDocument(tab.RuntimeReportToken);
        foreach (string token in tab.FrameReportTokens.Values) updates?.ForgetDocument(token);
        tab.RuntimeReportToken = null;
        tab.FrameReportTokens.Clear();
    }

    private bool TryHandleAppNavigation(TabModel tab, string rawUrl)
    {
        if (!rawUrl.StartsWith("app://", StringComparison.OrdinalIgnoreCase)) return false;
        if (EntriesManager.GetEntryById(tab.EntryId)?.AppNavigation != true ||
            !NavigationPolicy.TryParseAppAction(rawUrl, out var action) || action == null) return true;
        // Defer navigation/closing until the NavigationStarting event was cancelled.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_tabs.Contains(tab)) return;
            switch (action.Kind)
            {
                case AppNavigationActionKind.Minimize:
                    if (AppWindow?.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter) presenter.Minimize();
                    break;
                case AppNavigationActionKind.ExitGame: CloseTab(tab); break;
                case AppNavigationActionKind.DeleteCache: _ = ClearTabCacheAsync(tab); break;
                case AppNavigationActionKind.OpenUrls:
                    if (action.Target != null) _ = Windows.System.Launcher.LaunchUriAsync(action.Target);
                    break;
                case AppNavigationActionKind.LoadGame:
                    if (action.Target != null) tab.WebView.CoreWebView2?.Navigate(action.Target.AbsoluteUri);
                    break;
            }
        });
        return true;
    }

    private static bool IsShareableAssetContext(CoreWebView2WebResourceContext context) => context switch
    {
        CoreWebView2WebResourceContext.Image or
        CoreWebView2WebResourceContext.XmlHttpRequest or
        CoreWebView2WebResourceContext.Fetch or
        CoreWebView2WebResourceContext.Media or
        CoreWebView2WebResourceContext.Font or
        CoreWebView2WebResourceContext.Stylesheet or
        CoreWebView2WebResourceContext.Other => true,
        _ => false
    };

    private async Task ClearTabCacheAsync(TabModel tab)
    {
        try
        {
            if (tab.WebView.CoreWebView2?.Profile != null)
            {
                await tab.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Cache] 清理失败: {ex.Message}");
            if (_activeTab == tab)
            {
                TxtLoadingStage.Text = "缓存清理失败，页面数据未被破坏，可稍后重试";
            }
        }
    }

    private static bool IsGameUrl(string? urlString)
    {
        if (string.IsNullOrEmpty(urlString)) return false;
        try
        {
            var u = new Uri(urlString);
            string host = u.Host.ToLowerInvariant();
            string path = u.AbsolutePath.ToLowerInvariant();
            string query = u.Query.ToLowerInvariant();

            return EntriesManager.MatchesAnyEntry(u);
        }
        catch { }
        return false;
    }

    private void UpdateNavButtons()
    {
        if (_activeTab?.WebView.CoreWebView2 != null)
        {
            BtnBack.IsEnabled = _activeTab.WebView.CoreWebView2.CanGoBack;
            BtnForward.IsEnabled = _activeTab.WebView.CoreWebView2.CanGoForward;
        }
    }

    private void BtnBack_Click(object sender, RoutedEventArgs e) => _activeTab?.WebView.CoreWebView2?.GoBack();
    private void BtnForward_Click(object sender, RoutedEventArgs e) => _activeTab?.WebView.CoreWebView2?.GoForward();

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab?.WebView.CoreWebView2 != null)
        {
            _activeTab.Loaded = false;
            string chipLabel = EntriesManager.GetChipLabel(_activeTab.EntryId, _activeTab.ProviderId);
            ShowLoadingOverlay(chipLabel, "正在重新加载游戏页面与运行组件...");
            _activeTab.WebView.CoreWebView2.Reload();
        }
    }

    private void ShowLoadingOverlay(string entryLabel, string stageText = "正在加载游戏核心资源与微端组件...")
    {
        LoadingRing.IsActive = true;
        LoadingOverlay.Opacity = 1.0;
        LoadingOverlay.Visibility = Visibility.Visible;
        TxtLoadingEntry.Text = $"正在连接：{entryLabel}";
        TxtLoadingStage.Text = stageText;
        BtnLoadingRetry.Visibility = Visibility.Collapsed;
    }

    private void FadeOutLoadingOverlay()
    {
        if (LoadingOverlay.Visibility == Visibility.Collapsed) return;

        var anim = new DoubleAnimation
        {
            From = 1.0,
            To = 0.0,
            Duration = new Duration(TimeSpan.FromMilliseconds(280))
        };
        var sb = new Storyboard();
        sb.Children.Add(anim);
        Storyboard.SetTarget(anim, LoadingOverlay);
        Storyboard.SetTargetProperty(anim, "Opacity");
        sb.Completed += (_, _) =>
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
            LoadingRing.IsActive = false;
        };
        sb.Begin();
    }

    private async void BtnLoadingRetry_Click(object sender, RoutedEventArgs e)
    {
        var tab = _activeTab;
        if (tab == null) return;
        tab.RecoveryAttempts = 0;
        if (tab.NeedsWebViewRecreation) { await RecreateTabWebViewAsync(tab); return; }
        if (tab.WebView.CoreWebView2 != null)
        {
            tab.Loaded = false;
            string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
            ShowLoadingOverlay(chipLabel, "正在重新尝试连接渠道服...");
            tab.WebView.CoreWebView2.Reload();
        }
        else await InitializeTabWebViewAsync(tab);
    }

    private void BtnTabList_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        var headOpen = new MenuFlyoutItem { Text = "── 正在运行的标签页 ──", IsEnabled = false };
        flyout.Items.Add(headOpen);

        foreach (var t in _tabs)
        {
            string chip = EntriesManager.GetChipLabel(t.EntryId, t.ProviderId);
            string title = string.IsNullOrEmpty(t.Nick) ? "未登录" : t.Nick;
            var item = new MenuFlyoutItem
            {
                Text = $"{chip} · {title} (槽位 {t.Slot}){(t.Muted ? " [已静音]" : "")}",
                Icon = new FontIcon { Glyph = (t == _activeTab) ? "\uE73E" : "\uE7C3" }
            };
            item.Click += (_, _) =>
            {
                MainTabView.SelectedItem = t.TabItem;
            };
            flyout.Items.Add(item);
        }

        var closed = _settings.GetClosedTabs();
        if (closed.Any())
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            var headClosed = new MenuFlyoutItem { Text = "── 最近关闭的账号 (点击恢复) ──", IsEnabled = false };
            flyout.Items.Add(headClosed);

            foreach (var c in closed)
            {
                string chip = EntriesManager.GetChipLabel(c.EntryId, c.Provider);
                string title = string.IsNullOrEmpty(c.Nick) ? "未登录" : c.Nick;
                var item = new MenuFlyoutItem
                {
                    Text = $"恢复: {chip} · {title}",
                    Icon = new FontIcon { Glyph = "\uE777" }
                };
                item.Click += (_, _) =>
                {
                    _settings.ForgetClosedTab(c.Slot);
                    CreateNewTab(c.EntryId, c.Provider);
                };
                flyout.Items.Add(item);
            }
        }

        flyout.ShowAt(BtnTabList);
    }

    private void BtnMuteAll_Click(object sender, RoutedEventArgs e)
    {
        _allMuted = !_allMuted;
        IconMuteAll.Glyph = _allMuted ? "\uE74F" : "\uE767";
        ToolTipService.SetToolTip(BtnMuteAll, _allMuted ? "取消全局静音" : "开启全局静音");
        foreach (var t in _tabs)
        {
            t.Muted = _allMuted;
            if (t.WebView.CoreWebView2 != null)
            {
                t.WebView.CoreWebView2.IsMuted = _allMuted;
            }
            UpdateTabHeader(t);
        }
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        OpenSettingsAt("Channel");
    }

    private void BtnMore_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };

        var mAccounts = new MenuFlyoutItem { Text = "账号凭据箱 (Ctrl+Shift+M)", Icon = new FontIcon { Glyph = "\uE77B" } };
        mAccounts.Click += (_, _) => OpenSettingsAt("Accounts");

        var mSettings = new MenuFlyoutItem { Text = "偏好与渠道设置 (Ctrl+Shift+S)", Icon = new FontIcon { Glyph = "\uE713" } };
        mSettings.Click += (_, _) => OpenSettingsAt("Channel");

        var mPlugins = new MenuFlyoutItem { Text = "脚本与插件管理", Icon = new FontIcon { Glyph = "\uE82D" } };
        mPlugins.Click += (_, _) => OpenSettingsAt("Plugins");

        var mUpdates = new MenuFlyoutItem { Text = "检查与覆盖更新", Icon = new FontIcon { Glyph = "\uE896" } };
        mUpdates.Click += (_, _) => OpenSettingsAt("Updates");

        var mAbout = new MenuFlyoutItem { Text = "关于 锦囊妙计", Icon = new FontIcon { Glyph = "\uE946" } };
        mAbout.Click += (_, _) => OpenSettingsAt("About");

        flyout.Items.Add(mAccounts);
        flyout.Items.Add(mSettings);
        flyout.Items.Add(mPlugins);
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(mUpdates);
        flyout.Items.Add(mAbout);

        flyout.ShowAt(BtnMore);
    }

    private void OpenSettingsAt(string section)
    {
        OpenSettingsWindow();
        _settingsWindow?.NavigateToSection(section);
    }

    private void OpenSettingsWindow()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;

            _settingsWindow.RequestSwitchActiveTabChannel += async (targetId, logout) =>
            {
                if (_activeTab != null)
                {
                    _activeTab.EntryId = targetId;
                    _activeTab.ProviderId = null;
                    UpdateTabHeader(_activeTab);

                    var entry = EntriesManager.GetEntryById(targetId);
                    if (entry != null && _activeTab.WebView.CoreWebView2 != null)
                    {
                        if (logout)
                        {
                            try { await _activeTab.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(); } catch { /* ignored */ }
                        }
                        _activeTab.WebView.CoreWebView2.Navigate(entry.EntryUrl);
                    }
                }
            };

            _settingsWindow.RequestOpenAccountInNewTab += (entryId, account) =>
            {
                CreateNewTab(entryId, null, account);
            };
        }

        _settingsWindow.Activate();
    }

    private void OnLoginBridgeReady(TabModel tab)
    {
        tab.LoginBridgeReady = true;
        if (!string.IsNullOrEmpty(tab.PendingLoginProvider))
        {
            string pending = tab.PendingLoginProvider;
            tab.PendingLoginProvider = null;
            if (pending.StartsWith("web:"))
            {
                RequestWebUrlForTab(tab, pending.Substring(4));
            }
            else
            {
                StartQrLoginRequest(tab, pending);
            }
        }
    }

    private static bool IsLoginBridgeUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               uri.GetLeftPart(UriPartial.Authority).Equals("https://web.sanguosha.com", StringComparison.OrdinalIgnoreCase) &&
               (uri.AbsolutePath == "/login/x/index" || uri.AbsolutePath == "/login/index.html");
    }

    private void StartQrLoginRequest(TabModel tab, string providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId) || tab.WebView.CoreWebView2 == null) return;
        string currentSource = tab.WebView.CoreWebView2.Source ?? string.Empty;
        if (!tab.LoginBridgeReady || !IsLoginBridgeUrl(currentSource))
        {
            tab.PendingLoginProvider = providerId;
            tab.LoginBridgeReady = false;
            if (!IsLoginBridgeUrl(currentSource))
            {
                tab.LoginHandshakeGeneration++;
                tab.WebView.CoreWebView2.Navigate("https://web.sanguosha.com/login/x/index");
            }
            else
            {
                StartLoginBridgeHandshake(tab);
            }
            return;
        }
        int requestId = ++tab.LoginRequest;
        tab.LoginStartedFor = requestId;
        tab.LoginRequestProvider = providerId;
        tab.LastQrState = null;
        tab.QrRenderVersion++;
        tab.LastQrError = null;
        OpenQrLoginModal(tab, providerId);
        tab.WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "jnd-login-start",
            provider = providerId,
            requestId
        }));
        StartQrRequestTimeout(tab, requestId, providerId);
    }

    private void StartQrRequestTimeout(TabModel tab, int requestId, string providerId)
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(40));
            DispatcherQueue.TryEnqueue(() =>
            {
                if (tab.LoginRequest == requestId && tab.LoginStartedFor == requestId &&
                    string.Equals(tab.LoginRequestProvider, providerId, StringComparison.OrdinalIgnoreCase) &&
                    (tab.LastQrState == null || !tab.LastQrState.Value.TryGetProperty("qr", out var qr) || string.IsNullOrEmpty(qr.GetString())))
                {
                    ShowQrError(tab, "REQUEST_TIMEOUT");
                }
            });
        });
    }

    private void StartLoginBridgeHandshake(TabModel tab)
    {
        int generation = ++tab.LoginHandshakeGeneration;
        try
        {
            tab.WebView.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "jnd-login-bridge-ping",
                generation
            }));
        }
        catch { }
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(12));
            DispatcherQueue.TryEnqueue(() =>
            {
                if (tab.LoginHandshakeGeneration == generation &&
                    !tab.LoginBridgeReady && !string.IsNullOrEmpty(tab.PendingLoginProvider))
                {
                    ShowQrError(tab, "BRIDGE_TIMEOUT");
                }
            });
        });
    }

    private void ShowQrError(TabModel tab, string code, string? detail = null)
    {
        tab.QrRenderVersion++;
        tab.LastQrError = code;
        string reason = QrCopyHelper.ResolveReason(code, tab.ProviderId);
        if (!string.IsNullOrWhiteSpace(detail)) reason = $"{reason}: {detail}";
        if (_activeTab != tab) return;
        QrLoginOverlay.Visibility = Visibility.Visible;
        QrLoadingPanel.Visibility = Visibility.Collapsed;
        ImgQrCode.Visibility = Visibility.Collapsed;
        QrConfirmedPanel.Visibility = Visibility.Collapsed;
        BtnQrRetry.Visibility = Visibility.Visible;
        TxtQrErrorMsg.Text = reason;
        TxtQrStage.Text = reason;
        TxtQrSubStage.Text = "点击上方卡片重试";
    }

    private void ShowWebSheetLoading(TabModel tab, string providerId)
    {
        _webSheetTab = tab;
        _webSheetProvider = providerId;
        TxtWebSheetTitle.Text = WebLoginOAuthHelper.GetTitle(providerId);
        ImgWebSheetBrand.Source = Helpers.BrandIconHelper.GetBrandIcon(providerId);
        WebSheetContainer.Width = WebLoginOAuthHelper.GetWidth(providerId);
        WebSheetContainer.Height = WebLoginOAuthHelper.GetHeight(providerId);
        WebSheetProgressBar.Visibility = Visibility.Visible;
        WebSheetLoadingPanel.Visibility = Visibility.Visible;
        TxtWebSheetLoadingMsg.Text = "正在获取官方安全授权链接...";
        BtnWebSheetRetry.Visibility = Visibility.Collapsed;
        WebSheetWebView.Visibility = Visibility.Collapsed;
        WebSheetOverlay.Visibility = Visibility.Visible;
    }

    private void RequestWebUrlForTab(TabModel tab, string providerId)
    {
        ShowWebSheetLoading(tab, providerId);
        int reqId = ++tab.WebUrlSeq;
        tab.ActiveWebUrlRequestId = reqId;
        tab.ActiveWebUrlProvider = providerId;
        tab.WebUrlGeneration = tab.LoginHandshakeGeneration;
        tab.WebUrlPending = true;
        tab.WebView.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "jnd-login-web-url",
            provider = providerId,
            reqId = reqId
        }));
        _ = Task.Delay(TimeSpan.FromSeconds(15)).ContinueWith(_ => DispatcherQueue.TryEnqueue(() =>
        {
            if (tab.WebUrlPending && _webSheetTab == tab && tab.ActiveWebUrlRequestId == reqId)
                OnWebUrlResult(tab, providerId, reqId, null, "授权链接请求超时，请重试");
        }), TaskScheduler.Default);
    }

    private void OnWebUrlResult(TabModel tab, string provider, int reqId, string? url, string? error)
    {
        if (tab != _webSheetTab || reqId <= 0 || reqId != tab.ActiveWebUrlRequestId ||
            !provider.Equals(tab.ActiveWebUrlProvider, StringComparison.OrdinalIgnoreCase) ||
            tab.WebUrlGeneration != tab.LoginHandshakeGeneration) return;
        tab.WebUrlPending = false;

        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var authUri) ||
            !NavigationPolicy.IsSafeHttpUri(authUri) ||
            !authUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !GmRequestHost.HostAllowed(authUri.Host))
        {
            TxtWebSheetLoadingMsg.Text = !string.IsNullOrEmpty(error) ? $"获取网页授权失败: {error}" : "获取授权链接失败，请重试";
            WebSheetProgressBar.Visibility = Visibility.Collapsed;
            BtnWebSheetRetry.Visibility = Visibility.Visible;
            return;
        }

        DispatcherQueue.TryEnqueue(async () =>
        {
            if (_webSheetTab == tab && tab.ActiveWebUrlRequestId == reqId && tab.WebUrlGeneration == tab.LoginHandshakeGeneration)
                await OpenWebSheetUrlAsync(tab, provider, authUri.AbsoluteUri);
        });
    }

    private async Task OpenWebSheetUrlAsync(TabModel tab, string provider, string url)
    {
        int requestId = tab.ActiveWebUrlRequestId;
        try
        {
            if (!_webSheetInitialized)
            {
                if (tab.WebView.CoreWebView2?.Environment != null)
                {
                    await WebSheetWebView.EnsureCoreWebView2Async(tab.WebView.CoreWebView2.Environment);
                }
                else
                {
                    await WebSheetWebView.EnsureCoreWebView2Async();
                }

                WebSheetWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                WebSheetWebView.CoreWebView2.Settings.AreDevToolsEnabled = CoreApp.Current?.DebugMode == true;

                WebSheetWebView.CoreWebView2.NavigationStarting += (s, e) =>
                {
                    if (string.IsNullOrEmpty(_webSheetProvider)) return;

                    var callback = WebLoginOAuthHelper.CheckCallback(_webSheetProvider, e.Uri);
                    if (callback != null)
                    {
                        e.Cancel = true;
                        var callbackTab = _webSheetTab;
                        string callbackProvider = _webSheetProvider;
                        int callbackRequest = callbackTab?.ActiveWebUrlRequestId ?? 0;
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            if (callbackTab != null && _webSheetTab == callbackTab &&
                                callbackTab.ActiveWebUrlRequestId == callbackRequest && _webSheetProvider == callbackProvider)
                                FinishWebLogin(callbackTab, callbackProvider, callback);
                        });
                    }
                    else if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var destination) ||
                        (!NavigationPolicy.IsSafeHttpUri(destination) && e.Uri != "about:blank")) e.Cancel = true;
                };

                WebSheetWebView.CoreWebView2.NavigationCompleted += (s, e) =>
                {
                    WebSheetProgressBar.Visibility = Visibility.Collapsed;
                    if (!e.IsSuccess && WebSheetOverlay.Visibility == Visibility.Visible)
                    {
                        TxtWebSheetLoadingMsg.Text = $"登录页面加载失败: {e.WebErrorStatus}";
                        WebSheetLoadingPanel.Visibility = Visibility.Visible;
                        BtnWebSheetRetry.Visibility = Visibility.Visible;
                    }
                };

                _webSheetInitialized = true;
            }

            if (_webSheetTab != tab || tab.ActiveWebUrlRequestId != requestId || _webSheetProvider != provider ||
                tab.WebUrlGeneration != tab.LoginHandshakeGeneration) return;
            if (provider.Equals("vivo", StringComparison.OrdinalIgnoreCase))
            {
                StartVivoCookieWatcher(tab);
            }

            WebSheetWebView.Visibility = Visibility.Visible;
            WebSheetLoadingPanel.Visibility = Visibility.Collapsed;
            WebSheetProgressBar.Visibility = Visibility.Visible;
            WebSheetWebView.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            TxtWebSheetLoadingMsg.Text = $"加载登录页失败: {ex.Message}";
            WebSheetProgressBar.Visibility = Visibility.Collapsed;
            BtnWebSheetRetry.Visibility = Visibility.Visible;
        }
    }

    private void BtnWebSheetRetry_Click(object sender, RoutedEventArgs e)
    {
        if (_webSheetTab != null && !string.IsNullOrEmpty(_webSheetProvider))
        {
            BtnWebSheetRetry.Visibility = Visibility.Collapsed;
            RequestWebUrlForTab(_webSheetTab, _webSheetProvider);
        }
    }

    private void StartVivoCookieWatcher(TabModel tab)
    {
        _vivoCookieTimer?.Stop();
        _vivoCookieTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _vivoCookieTimer.Tick += async (s, e) =>
        {
            if (_webSheetTab != tab || WebSheetOverlay.Visibility != Visibility.Visible)
            {
                _vivoCookieTimer?.Stop();
                return;
            }

            try
            {
                if (WebSheetWebView.CoreWebView2 != null)
                {
                    var cookies = await WebSheetWebView.CoreWebView2.CookieManager.GetCookiesAsync("https://joint.vivo.com.cn");
                    if (_webSheetTab != tab || _webSheetProvider != "vivo" || WebSheetOverlay.Visibility != Visibility.Visible) return;
                    string subOpenId = "";
                    string openToken = "";
                    foreach (var c in cookies)
                    {
                        if (c.Name == "vvf_subopenid") subOpenId = c.Value;
                        if (c.Name == "vvf_opentoken") openToken = c.Value;
                    }

                    if (!string.IsNullOrEmpty(subOpenId) && !string.IsNullOrEmpty(openToken))
                    {
                        _vivoCookieTimer.Stop();
                        FinishWebLogin(tab, "vivo", new WebCallbackPayload
                        {
                            SubOpenId = subOpenId,
                            OpenToken = openToken
                        });
                    }
                }
            }
            catch { }
        };
        _vivoCookieTimer.Start();
    }

    private void FinishWebLogin(TabModel tab, string provider, WebCallbackPayload payload)
    {
        if (_webSheetTab != tab || _webSheetProvider != provider || !tab.LoginBridgeReady ||
            tab.WebUrlGeneration != tab.LoginHandshakeGeneration || !IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source)) return;
        CloseWebSheet();

        if (tab.WebView.CoreWebView2 != null)
        {
            int reqId = ++tab.LoginRequest;
            tab.LoginStartedFor = reqId;
            tab.LoginRequestProvider = provider;
            tab.WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "jnd-login-web-finish",
                provider = provider,
                requestId = reqId,
                web = payload.ToSerializableObject()
            }));
        }
    }

    private void CloseWebSheet()
    {
        if (_webSheetTab != null) _webSheetTab.ActiveWebUrlRequestId = 0;
        _vivoCookieTimer?.Stop();
        WebSheetOverlay.Visibility = Visibility.Collapsed;
        _webSheetTab = null;
        _webSheetProvider = null;

        if (_webSheetInitialized && WebSheetWebView.CoreWebView2 != null)
        {
            try
            {
                WebSheetWebView.CoreWebView2.Navigate("about:blank");
            }
            catch { }
        }
    }

    private void BtnCloseWebSheet_Click(object sender, RoutedEventArgs e)
    {
        CloseWebSheet();
    }

    private void WebSheetOverlay_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (e.OriginalSource == WebSheetOverlay)
        {
            CloseWebSheet();
            e.Handled = true;
        }
    }

}
