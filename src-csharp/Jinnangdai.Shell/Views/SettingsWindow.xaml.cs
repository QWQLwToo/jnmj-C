using Jinnangdai.Shell.Helpers;
using System;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Presentation;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using Jinnangdai.Common.Models;

using Jinnangdai.Core;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Updater;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow : Window
{
    internal const int DefaultLogicalWidth = 1120;
    internal const int DefaultLogicalHeight = 760;
    private const string DirectedAccelerationDisclaimer = "境内使用提示：仅在你有权使用且符合所在地法律、网络接入管理要求及 Steam/GitHub 服务条款的网络环境下启用；本功能不提供网络访问资格，也不得用于规避适用的法律或网络管理要求。加速范围仅限 Steam 官方登录/授权相关 HTTPS 页面，以及 GitHub 官方客户端 Release 下载；其他网站、游戏业务流量和整机网络不会经过此通道。节点运营方可能看到目标域名、目标 IP、连接时间和流量大小；本客户端不会记录网页凭据。瓦特 SOCKS5 路径仅转发 TLS 字节并保留官方证书验证。公共 GitHub 备用节点是独立第三方，会处理公开安装包下载内容，因此默认关闭，只在 GitHub 官方 API 提供 SHA-256 且下载包匹配时接受文件。节点不可用时按官方地址直连回退；本客户端不会修改系统代理、DNS、hosts 或证书。启用前请自行核对瓦特工具箱或 GH-Proxy 的来源、服务条款与隐私说明。";
    private const string PublicGithubMirrorDisclaimer = "GH-Proxy 是公开第三方下载服务，不是 GitHub 官方服务。只有锦囊妙计公开 GitHub Release 安装包在官方下载网络失败时才会把公开下载地址交给 gh-proxy.org；不会发送账号、令牌、私有仓库地址、Steam 登录流量或 GitHub API 元数据。服务方可看到公开下载地址、你的网络地址及连接元数据，也可能返回被篡改的内容；本客户端仅在 GitHub 官方 API 直连取得 SHA-256 且下载包摘要匹配后才接受文件。校验失败时删除临时文件并报错；公共服务网络失败时回到官方地址直连重试。服务不可用不影响其他窗口和功能。启用前请阅读 https://gh-proxy.com/en/terms 与 https://gh-proxy.com/en/privacy。";
    private readonly SettingsService _settings = SettingsService.Instance;
    private readonly CredentialStore _credentials;
    private readonly PluginStore _plugins;
    private readonly MarketplaceInstallStore _marketplace;
    private string _currentSection = "General";
    private TextBlock? _runningVersions;
    private string? _runtimePageId;
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    private readonly BuiltInPluginUpdateService? _builtInUpdates = CoreApp.Current?.BuiltInPluginUpdates;
    private TextBlock? _builtInUpdateStatusText;
    private TextBlock? _viewportScaleText;
    private Slider? _viewportScaleSlider;
    private NumberBox? _viewportScaleInput;
    private bool _syncingViewportScale;
    private ComboBox? _viewportModeCombo;
    private StackPanel? _viewportManualPanel;
    private string? _renderedSection;
    private bool _isRenderingSection;
    private bool _installInProgress;
    private bool _closed;
    private bool _suppressPermissionEvents;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<string, StackPanel> _sections = new();
    private readonly Dictionary<string, double> _scrollPositions = new();
    private SettingsNotifications _notifications = null!;
    private ContentDialog? _activeDialog;
    private VirtualSettingsList? _accountsList;
    private TextBlock? _accountsEmpty;
    private InfoBar? _accountsWarning;
    private Button? _retryAccountSave;
    private bool _credentialsRefreshQueued;
    private NavigationView NavView = null!;
    private ScrollViewer SettingsScroll = null!;
    private StackPanel ContentPanel = null!;

    private void InitializeSettingsShell()
    {
        ContentPanel = new StackPanel { Spacing = 20, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Stretch };
        SettingsScroll = new ScrollViewer { Padding = new Thickness(24), HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = ContentPanel };
        NavView = new NavigationView { IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed, IsSettingsVisible = false,
            PaneDisplayMode = NavigationViewPaneDisplayMode.Auto, CompactModeThresholdWidth = 720, ExpandedModeThresholdWidth = 1040, OpenPaneLength = 200, Content = SettingsScroll };
        foreach (var (label, tag, symbol) in new[] { ("常规与启动", "General", Symbol.Setting), ("界面与主题", "Appearance", Symbol.Highlight),
            ("账号与登录", "Accounts", Symbol.People), ("游戏显示", "Experimental", Symbol.View), ("脚本与插件", "Plugins", Symbol.Library),
            ("性能与诊断", "Performance", Symbol.Repair), ("隐私与权限", "Permissions", Symbol.Permissions), ("更新与关于", "Updates", Symbol.Download) })
            NavView.MenuItems.Add(new NavigationViewItem { Content = label, Tag = tag, Icon = new SymbolIcon(symbol) });
        NavView.SelectionChanged += NavView_SelectionChanged;
        var experimentIcon = (PathIcon)Microsoft.UI.Xaml.Markup.XamlReader.Load("<PathIcon xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Data='M8,2 L16,2 M10,2 L10,9 L4,19 Q3,22 6,22 L18,22 Q21,22 20,19 L14,9 L14,2 M7,16 L17,16' />");
        NavView.FooterMenuItems.Add(new NavigationViewItem { Content = "实验性功能", Tag = "Experiments", Icon = experimentIcon });
        SettingsRoot.Children.Add(NavView);
        InitializeDesignSettings();
        _notifications = new SettingsNotifications();
        SettingsRoot.Children.Add(_notifications);
        Canvas.SetZIndex(_notifications, 10);
        SettingsRoot.SizeChanged += OnSettingsRootSizeChanged;
        if (_settingsFooter != null) _settingsFooter.SizeChanged += OnSettingsFooterSizeChanged;
    }
    private void OnSettingsRootSizeChanged(object sender, SizeChangedEventArgs args) => RefreshNotificationLayout();
    private void OnSettingsFooterSizeChanged(object sender, SizeChangedEventArgs args) => RefreshNotificationLayout();

    private void RefreshNotificationLayout() => _notifications?.Resize(SettingsRoot.ActualWidth, SettingsRoot.ActualHeight,
        _settingsFooter == null ? 0 : _settingsFooter.ActualHeight + _settingsFooter.Margin.Top + _settingsFooter.Margin.Bottom);

    public event Action<string, string>? RequestOpenAccountInNewTab;
    public event Action<string, bool>? RequestSwitchActiveTabChannel;

    public SettingsWindow() : this(null, null, null, null) { }
    internal SettingsWindow(Window placementOwner) : this(null, null, null, placementOwner) { }
    internal SettingsWindow(CredentialStore? credentials, PluginStore? plugins, MarketplaceInstallStore? marketplace)
        : this(credentials, plugins, marketplace, null) { }
    private SettingsWindow(CredentialStore? credentials, PluginStore? plugins, MarketplaceInstallStore? marketplace, Window? placementOwner)
    {
        _credentials = credentials ?? CoreApp.Current?.Credentials ?? new();
        _plugins = plugins ?? CoreApp.Current?.Plugins ?? new();
        _marketplace = marketplace ?? CoreApp.Current?.Marketplace ?? new();
        this.InitializeComponent();
        InitializeSettingsShell();
        Activated += OnSettingsWindowActivated;
        AppThemeService.Register(this);
        try
        {
            var windowId = placementOwner?.AppWindow.Id ?? Microsoft.UI.Win32Interop.GetWindowIdFromWindow(
                WinRT.Interop.WindowNative.GetWindowHandle(this));
            var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
                windowId, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);

            if (displayArea != null)
            {
                var workArea = displayArea.WorkArea;
                nint dpiHandle = placementOwner == null
                    ? WinRT.Interop.WindowNative.GetWindowHandle(this)
                    : WinRT.Interop.WindowNative.GetWindowHandle(placementOwner);
                double scale = Math.Max(1, GetDpiForWindow(dpiHandle) / 96.0);
                int width = Math.Min((int)Math.Floor(workArea.Width * .85), (int)Math.Round(DefaultLogicalWidth * scale));
                int height = Math.Min((int)Math.Floor(workArea.Height * .85), (int)Math.Round(DefaultLogicalHeight * scale));
                int posX = placementOwner == null ? workArea.X + (workArea.Width - width) / 2
                    : Math.Clamp(placementOwner.AppWindow.Position.X + (placementOwner.AppWindow.Size.Width - width) / 2, workArea.X, workArea.X + workArea.Width - width);
                int posY = placementOwner == null ? workArea.Y + (workArea.Height - height) / 2
                    : Math.Clamp(placementOwner.AppWindow.Position.Y + (placementOwner.AppWindow.Size.Height - height) / 2, workArea.Y, workArea.Y + workArea.Height - height);

                this.AppWindow?.MoveAndResize(new Windows.Graphics.RectInt32(posX, posY, width, height));
            }
            else
            {
                nint dpiHandle = placementOwner == null
                    ? WinRT.Interop.WindowNative.GetWindowHandle(this)
                    : WinRT.Interop.WindowNative.GetWindowHandle(placementOwner);
                double scale = Math.Max(1, GetDpiForWindow(dpiHandle) / 96.0);
                this.AppWindow?.Resize(new Windows.Graphics.SizeInt32(
                    (int)Math.Round(DefaultLogicalWidth * scale),
                    (int)Math.Round(DefaultLogicalHeight * scale)));
            }

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(iconPath))
            {
                this.AppWindow?.SetIcon(iconPath);
            }
        }
        catch { /* ignored */ }

        _settings.PluginsStateChanged += OnExternalStateChanged;
        _settings.SettingsChanged += OnSettingsChanged;
        _settings.PersistenceChanged += OnPersistenceChanged;
        _marketplace.Changed += OnExternalStateChanged;
        _credentials.Changed += OnCredentialsChanged;
        _backgrounds.StateChanged += OnBackgroundStateChanged;
        PluginWorkspace.Current.Changed += OnWorkspaceChanged;
        _settings.ExperimentalGameViewportModeChanged += OnExperimentalGameViewportModeChanged;
        _settings.ExperimentalGameViewportScaleChanged += OnExperimentalGameViewportScaleChanged;
        if (_builtInUpdates != null) _builtInUpdates.StateChanged += OnBuiltInUpdateStateChanged;
        this.Closed += (_, _) =>
        {
            Activated -= OnSettingsWindowActivated;
            _closed = true;
            CloseHeroSettings();
            StopSaveStatusTimer();
            CloseStatusTerminal();
            CloseBackgroundSettings();
            _activeDialog?.Hide();
            _lifetime.Cancel();
            _notifications.Dispose();
            _sections.Clear();
            _settingRefreshers.Clear();
            _settings.PluginsStateChanged -= OnExternalStateChanged;
            _settings.SettingsChanged -= OnSettingsChanged;
            _settings.PersistenceChanged -= OnPersistenceChanged;
            _marketplace.Changed -= OnExternalStateChanged;
            _credentials.Changed -= OnCredentialsChanged;
            PluginWorkspace.Current.Changed -= OnWorkspaceChanged;
            _settings.ExperimentalGameViewportModeChanged -= OnExperimentalGameViewportModeChanged;
            _settings.ExperimentalGameViewportScaleChanged -= OnExperimentalGameViewportScaleChanged;
            if (_builtInUpdates != null) _builtInUpdates.StateChanged -= OnBuiltInUpdateStateChanged;
            _lifetime.Dispose();
            ReleaseSettingsVisualTree();
        };

        SettingsScroll.SizeChanged += OnSettingsScrollSizeChanged;
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) NavigateToSection(_settings.Current.LastSettingsSection);
        if (NavView.SelectedItem == null) NavView.SelectedItem = NavView.MenuItems[0];
        InitializeHeroSettings();
    }
    private void OnSettingsScrollSizeChanged(object sender, SizeChangedEventArgs args)
    {
        var padding = new Thickness(args.NewSize.Width < 648 ? 12 : 24);
        if (SettingsScroll.Padding != padding) SettingsScroll.Padding = padding;
    }
    private void ReleaseSettingsVisualTree()
    {
        SettingsRoot.SizeChanged -= OnSettingsRootSizeChanged;
        SettingsScroll.SizeChanged -= OnSettingsScrollSizeChanged;
        if (_settingsFooter != null) _settingsFooter.SizeChanged -= OnSettingsFooterSizeChanged;
        NavView.SelectionChanged -= NavView_SelectionChanged;
        NavView.AutoSuggestBox = null;
        NavView.MenuItems.Clear();
        NavView.FooterMenuItems.Clear();
        SettingsScroll.Content = null;
        ContentPanel.Children.Clear();
        SettingsRoot.Children.Clear();
        _settingsFooter = null;
        _saveStatus = null;
        _notifications = null!;
        ContentPanel = null!;
        SettingsScroll = null!;
        NavView = null!;
        Content = null;
    }

    private void OnExternalStateChanged()
    {
        QueueHeroRefresh();
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            RefreshRunningVersions();
            if (_currentSection == "Experiments") RefreshBattleBackground();
            if (_currentSection == "Plugins")
            {
                RefreshPluginCards();
            }
            else if (_currentSection == "Updates" && _builtInUpdateStatusText != null)
            {
                _builtInUpdateStatusText.Text = _builtInUpdates?.Status ?? "更新服务未初始化";
            }
        });
    }

    private void OnCredentialsChanged()
    {
        QueueHeroRefresh();
        if (_closed || _credentialsRefreshQueued) return;
        _credentialsRefreshQueued = true;
        if (!DispatcherQueue.TryEnqueue(() =>
        {
            _credentialsRefreshQueued = false;
            if (_closed) return;
            if (_currentSection == "Accounts") RefreshAccountsList();
            if (_currentSection == "Updates") RefreshRunningVersions();
        })) _credentialsRefreshQueued = false;
    }

    internal void SetRuntimePageContext(string? pageId)
    {
        _runtimePageId = string.IsNullOrWhiteSpace(pageId) ? null : pageId;
        if (_currentSection == "Updates") RefreshRunningVersions();
    }

    private void OnExperimentalGameViewportScaleChanged(double scale)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_closed) SyncViewportScale(scale);
        });
    }

    private void OnExperimentalGameViewportModeChanged(GameViewportMode mode)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            _syncingSettings = true;
            try
            {
                if (_viewportModeCombo != null) _viewportModeCombo.SelectedIndex = (int)mode;
                if (_viewportManualPanel != null) _viewportManualPanel.Visibility = mode == GameViewportMode.Manual ? Visibility.Visible : Visibility.Collapsed;
            }
            finally { _syncingSettings = false; }
        });
    }

    private void SyncViewportScale(double scale)
    {
        _syncingViewportScale = true;
        try
        {
            double percent = scale * 100;
            if (_viewportScaleText != null) _viewportScaleText.Text = $"缩放比例：{percent:0.##}%";
            if (_viewportScaleSlider != null) _viewportScaleSlider.Value = percent;
            if (_viewportScaleInput != null) _viewportScaleInput.Value = percent;
        }
        finally { _syncingViewportScale = false; }
    }

    private void OnBuiltInUpdateStateChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            if (_currentSection == "Updates" && _builtInUpdateStatusText != null)
                _builtInUpdateStatusText.Text = _builtInUpdates?.Status ?? "更新服务未初始化";
            RefreshRunningVersions();
            if (_currentSection == "Plugins") RefreshPluginCards();
        });
    }

    public void NavigateToSection(string section)
    {
        section = section switch { "Channel" => Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell ? "Accounts" : "General", "About" => "Updates", _ => section };
        foreach (var item in NavView.MenuItems.Concat(NavView.FooterMenuItems))
        {
            if (item is NavigationViewItem navItem && navItem.Tag as string == section)
            {
                NavView.SelectedItem = navItem;
                RenderSection(section);
                break;
            }
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        // The hidden backing NavigationView can replay selection after layout.
        // HeroUI navigation renders explicitly through NavigateToSection.
        if (_heroSettings != null) return;
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
        {
            RenderSection(tag);
        }
    }

    private void RenderSection(string section, bool force = false)
    {
        if (_closed) return;
        if (_isRenderingSection) return;
        if (!force && _renderedSection == section && ContentPanel.Children.Count > 0) return;
        if (_heroSettings != null)
        {
            _heroProjection?.Dispose(); _heroProjection = new(QueueHeroRefresh);
            _sections.Clear(); _settingRefreshers.Clear(); _searchCards.Clear();
        }
        _scrollPositions[_currentSection] = SettingsScroll.VerticalOffset;
        _currentSection = section;
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell && _settings.Current.LastSettingsSection != section)
            _settings.Update(s => s.LastSettingsSection = section);
        if (!force && _sections.TryGetValue(section, out var cached))
        {
            ContentPanel = cached;
            SettingsScroll.Content = cached;
            _renderedSection = section;
            if (section == "Plugins") RefreshPluginCards();
            if (section == "Accounts") RefreshAccountsList();
            if (section == "Updates") RefreshRunningVersions();
            if (section == "Experiments") RefreshBattleBackground();
            DispatcherQueue.TryEnqueue(() => { if (!_closed && _currentSection == section) SettingsScroll.ChangeView(null, _scrollPositions.GetValueOrDefault(section), null, true); });
            return;
        }
        _isRenderingSection = true;
        _settingRefreshers.Remove(section);
        ContentPanel = new StackPanel { Spacing = 20, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Stretch };
        _sections[section] = ContentPanel;
        SettingsScroll.Content = ContentPanel;
        SettingsScroll.ChangeView(null, 0, null, true);

        try
        {
            switch (section)
            {
                case "Channel":
                    RenderChannelSection();
                    break;
                case "General":
                    RenderGeneralSection();
                    if (!Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) RenderChannelSection();
                    break;
                case "Accounts":
                    RenderAccountsSection();
                    if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) RenderChannelSection();
                    break;
                case "Appearance":
                    RenderAppearanceSection();
                    break;
                case "Plugins":
                    RenderPluginsSection();
                    break;
                case "Updates":
                    RenderUpdatesSection();
                    RenderVersionSummary();
                    break;
                case "Performance":
                    RenderPerformanceSection();
                    break;
                case "Permissions":
                    RenderPermissionsSection();
                    break;
                case "Experimental":
                    RenderExperimentalSection();
                    break;
                case "Experiments":
                    RenderExperimentsSection();
                    break;
                case "About":
                    RenderAboutSection();
                    break;
            }
        }
        catch (Exception ex)
        {
            ContentPanel.Children.Clear();
            var errInfoBar = new InfoBar
            {
                IsOpen = true,
                Severity = InfoBarSeverity.Error,
                Title = "设置板块加载受保护",
                Message = $"当前板块 [{section}] 加载失败：{ex.Message}。请重新打开设置；如仍有问题，可导出诊断信息。",
                Margin = new Thickness(0, 0, 0, 12)
            };
            var btnRetry = new Button
            {
                Content = "重新尝试加载此板块",
                Margin = new Thickness(0, 8, 0, 0),
                Style = ResourceHelper.TryGetStyle("HeroPrimaryButton")
            };
            btnRetry.Click += (_, _) => RenderSection(section, force: true);
            var errPanel = new StackPanel { Spacing = 12 };
            errPanel.Children.Add(errInfoBar);
            errPanel.Children.Add(btnRetry);
            ContentPanel.Children.Add(errPanel);

            try
            {
                DiagnosticLog.Write("settings-section", ex.ToString());
            }
            catch { }
        }
        finally
        {
            PrepareContent(ContentPanel);
            AppThemeService.Refresh(this);
            _renderedSection = section;
            _isRenderingSection = false;
            QueueHeroRefresh();
        }
    }

    private void RenderChannelSection()
    {
        ContentPanel.Children.Add(CreateHeader("渠道与登录入口", "设置新开标签页的默认渠道服与登录方式；修改后立即生效。"));

        // 1. 默认新标签页渠道服
        var cardEntry = CreateCard("新标签页默认渠道服", "点击标签条「+」添加新标签时，默认打开的游戏渠道入口。");
        var comboEntry = new ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var entry in EntriesManager.Entries)
        {
            comboEntry.Items.Add(new ComboBoxItem { Content = entry.Label, Tag = entry.Id });
        }
        var curEntry = EntriesManager.GetEntryById(_settings.Current.LastEntry) ?? EntriesManager.Entries[0];
        comboEntry.SelectedIndex = EntriesManager.Entries.ToList().IndexOf(curEntry);
        comboEntry.SelectionChanged += (_, _) =>
        {
            if (!_syncingSettings && comboEntry.SelectedItem is ComboBoxItem selected && selected.Tag is string id)
            {
                _settings.SetDefaultEntry(id);
                ShowToast("已更改新标签页默认渠道服，立即生效！");
            }
        };
        ObserveSetting(() => comboEntry.SelectedItem = comboEntry.Items.Cast<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == _settings.Current.LastEntry));
        cardEntry.Children.Add(comboEntry);
        ContentPanel.Children.Add(cardEntry);

        // 2. 偏好第三方扫码方式
        var cardProvider = CreateCard("新标签页默认扫码方式", "新开标签时是否默认直接进入第三方快捷扫码登录。");
        var comboProvider = new ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Right };
        comboProvider.Items.Add(new ComboBoxItem { Content = "无 (默认普通登录)", Tag = "" });
        foreach (var p in EntriesManager.Providers)
        {
            comboProvider.Items.Add(new ComboBoxItem { Content = p.Label, Tag = p.Id });
        }
        string curProvider = _settings.Current.PreferredProvider ?? "";
        int pIndex = 0;
        for (int i = 0; i < comboProvider.Items.Count; i++)
        {
            if ((comboProvider.Items[i] as ComboBoxItem)?.Tag as string == curProvider)
            {
                pIndex = i;
                break;
            }
        }
        comboProvider.SelectedIndex = pIndex;
        comboProvider.SelectionChanged += (_, _) =>
        {
            if (!_syncingSettings && comboProvider.SelectedItem is ComboBoxItem selected && selected.Tag is string pid)
            {
                _settings.SetPreferredProvider(string.IsNullOrEmpty(pid) ? null : pid);
                ShowToast("已更新默认扫码方式！");
            }
        };
        ObserveSetting(() => comboProvider.SelectedItem = comboProvider.Items.Cast<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == (_settings.Current.PreferredProvider ?? "")));
        cardProvider.Children.Add(comboProvider);
        ContentPanel.Children.Add(cardProvider);

        // 3. 当前活跃标签快速换服
        var cardSwitch = CreateCard("当前标签快速换服", "将主窗口当前激活的游戏标签快速切换至指定渠道服。");
        var panelSwitch = new SettingsActionPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
        var comboSwitch = new ComboBox { Width = 140 };
        foreach (var entry in EntriesManager.Entries)
        {
            comboSwitch.Items.Add(new ComboBoxItem { Content = entry.Label, Tag = entry.Id });
        }
        comboSwitch.SelectedIndex = 0;

        var chkLogout = new CheckBox { Content = "切换时退出登录", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var btnSwitch = new Button { Content = "切换", Style = ResourceHelper.TryGetStyle("HeroPrimaryButton") };

        void DoSwitch()
        {
            if (comboSwitch.SelectedItem is ComboBoxItem selected && selected.Tag is string targetId)
            {
                RequestSwitchActiveTabChannel?.Invoke(targetId, chkLogout.IsChecked ?? true);
                ShowToast($"已提交切换至 {selected.Content} 的请求。");
            }
        }

        btnSwitch.Click += (_, _) => DoSwitch();

        panelSwitch.Children.Add(comboSwitch);
        panelSwitch.Children.Add(chkLogout);
        panelSwitch.Children.Add(btnSwitch);
        cardSwitch.Children.Add(panelSwitch);
        ContentPanel.Children.Add(cardSwitch);
    }

    private void RenderGeneralSection()
    {
        ContentPanel.Children.Add(CreateHeader("启动与标签页设置", "个性化客户端启动行为与多标签操作。"));
        var appearance = CreateCard("界面与主题", "HeroUI 暖灰金色主题，支持跟随系统、浅色或深色，立即生效。");
        var appearanceLink = new Button { Content = "打开外观设置" };
        appearanceLink.Click += (_, _) => NavigateToSection("Appearance");
        appearance.Children.Add(appearanceLink);
        ContentPanel.Children.Add(appearance);

        // 恢复上次打开账号
        var cardRestore = CreateCard("恢复上次打开的账号", "打开客户端时，自动恢复上次关闭前正在游玩的账号标签。");
        var swRestore = new ToggleSwitch { IsOn = _settings.Current.Restore, HorizontalAlignment = HorizontalAlignment.Right };
        swRestore.Toggled += (_, _) => { if (!_syncingSettings) _settings.Update(s => s.Restore = swRestore.IsOn); };
        ObserveSetting(() => swRestore.IsOn = _settings.Current.Restore);
        cardRestore.Children.Add(swRestore);
        ContentPanel.Children.Add(cardRestore);

        // 关闭窗口前确认
        var cardConfirm = CreateCard("关闭窗口前确认", "开有多个账号标签时，关闭客户端主窗口前弹出确认提示。");
        var swConfirm = new ToggleSwitch { IsOn = _settings.Current.ConfirmClose, HorizontalAlignment = HorizontalAlignment.Right };
        swConfirm.Toggled += (_, _) => { if (!_syncingSettings) _settings.Update(s => s.ConfirmClose = swConfirm.IsOn); };
        ObserveSetting(() => swConfirm.IsOn = _settings.Current.ConfirmClose);
        cardConfirm.Children.Add(swConfirm);
        ContentPanel.Children.Add(cardConfirm);

        // 新标签页默认静音
        var cardMute = CreateCard("新标签页默认静音", "新打开的游戏标签页默认静音播放，可点击标签上的声音图标随时恢复。");
        var swMute = new ToggleSwitch { IsOn = _settings.Current.MuteNew, HorizontalAlignment = HorizontalAlignment.Right };
        swMute.Toggled += (_, _) =>
        {
            if (_syncingSettings) return;
            _settings.SetMuteNew(swMute.IsOn);
            ShowToast(swMute.IsOn ? "新标签页默认静音已开启！" : "新标签页默认静音已关闭！");
        };
        ObserveSetting(() => swMute.IsOn = _settings.Current.MuteNew);
        cardMute.Children.Add(swMute);
        ContentPanel.Children.Add(cardMute);

        var acceleration = CreateCard("Steam 与 GitHub 定向加速", "仅对你在此启用的官方登录或客户端更新请求生效。");

        async Task<bool> EnsureAccelerationDisclaimerAsync()
        {
            if (_settings.Current.DirectedAccelerationDisclaimerAccepted &&
                _settings.Current.PublicGithubReleaseMirrorDisclaimerAccepted) return true;
            var dialog = Details("定向加速首次使用说明", DirectedAccelerationDisclaimer + "\n\n" + PublicGithubMirrorDisclaimer);
            dialog.PrimaryButtonText = "我已阅读并同意";
            dialog.CloseButtonText = "暂不开启";
            dialog.DefaultButton = ContentDialogButton.Close;
            if (await ShowSettingsDialogAsync(dialog) != ContentDialogResult.Primary || _closed) return false;
            if (_settings.AcceptAccelerationDisclaimer()) return true;
            ShowToast(_settings.LastPersistenceError ?? "免责声明状态未能保存，加速功能保持关闭。", true);
            return false;
        }

        var wattPort = new NumberBox
        {
            Header = "瓦特工具箱本机 SOCKS5 端口",
            Minimum = 1,
            Maximum = 65535,
            SmallChange = 1,
            Value = _settings.Current.WattLocalSocks5Port,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(wattPort, "瓦特工具箱本机 SOCKS5 端口");
        wattPort.ValueChanged += async (_, args) =>
        {
            if (_syncingSettings || !double.IsFinite(args.NewValue)) return;
            int port = (int)Math.Round(args.NewValue);
            if (Math.Abs(args.NewValue - port) > .0001 || port is < 1 or > 65535)
            {
                _syncingSettings = true; try { wattPort.Value = _settings.Current.WattLocalSocks5Port; } finally { _syncingSettings = false; }
                ShowToast("端口必须是 1 到 65535 的整数。", true);
                return;
            }
            if (_settings.Current.DirectedAccelerationEnabled &&
                !await WattSocks5TlsRelay.ProbeNoAuthListenerAsync(port))
            {
                _syncingSettings = true; try { wattPort.Value = _settings.Current.WattLocalSocks5Port; } finally { _syncingSettings = false; }
                ShowToast("未检测到该端口上的免认证 SOCKS5 服务；定向加速仍关闭。", true);
                return;
            }
            bool saved = _settings.SetDirectedAcceleration(_settings.Current.DirectedAccelerationEnabled, port,
                _settings.Current.DirectedAccelerationDisclaimerAccepted);
            if (!saved)
            {
                _syncingSettings = true; try { wattPort.Value = _settings.Current.WattLocalSocks5Port; } finally { _syncingSettings = false; }
                ShowToast(_settings.LastPersistenceError ?? "端口未能保存，定向加速仍按原配置运行。", true);
            }
        };
        ObserveSetting(() => wattPort.Value = _settings.Current.WattLocalSocks5Port);
        var advanced = new Expander
        {
            Header = "高级连接设置",
            IsExpanded = false,
            Content = wattPort,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(advanced, "高级连接设置，默认折叠");
        acceleration.Children.Add(advanced);

        var publicMirror = new ToggleSwitch
        {
            Header = "GitHub Release 下载备用节点（GH-Proxy）",
            IsOn = _settings.Current.PublicGithubReleaseMirrorEnabled,
            OnContent = "已允许",
            OffContent = "默认关闭",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(publicMirror, "允许 GH-Proxy 作为 GitHub Release 下载备用节点");
        publicMirror.Toggled += async (_, _) =>
        {
            if (_syncingSettings) return;
            bool enabled = publicMirror.IsOn;
            if (enabled && !await EnsureAccelerationDisclaimerAsync())
            { _syncingSettings = true; try { publicMirror.IsOn = false; } finally { _syncingSettings = false; } return; }
            bool accepted = _settings.Current.PublicGithubReleaseMirrorDisclaimerAccepted;
            bool saved = _settings.SetPublicGithubReleaseMirror(enabled, accepted);
            if (!saved)
            {
                _syncingSettings = true; try { publicMirror.IsOn = _settings.Current.PublicGithubReleaseMirrorEnabled; } finally { _syncingSettings = false; }
                ShowToast(_settings.LastPersistenceError ?? "GitHub 公共备用节点设置未能保存。", true);
                return;
            }
            ShowToast(enabled ? "GH-Proxy 仅作为符合条件的 GitHub Release 包备用下载。" : "GH-Proxy 公共备用下载已关闭。");
        };
        ObserveSetting(() => publicMirror.IsOn = _settings.Current.PublicGithubReleaseMirrorEnabled);
        acceleration.Children.Add(publicMirror);

        var enableAcceleration = new ToggleSwitch { IsOn = _settings.Current.DirectedAccelerationEnabled,
            HorizontalAlignment = HorizontalAlignment.Right, OnContent = "已开启", OffContent = "已关闭" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(enableAcceleration, "仅加速 Steam 官方登录页面和 GitHub 客户端 Release 下载");
        enableAcceleration.Toggled += async (_, _) =>
        {
            if (_syncingSettings) return;
            bool enabled = enableAcceleration.IsOn;
            int port = _settings.Current.WattLocalSocks5Port;
            if (enabled && port is < 1 or > 65535)
            {
                _syncingSettings = true; try { enableAcceleration.IsOn = false; } finally { _syncingSettings = false; }
                ShowToast("未配置本机 SOCKS5 端口；请检查“高级连接设置”。", true);
                return;
            }
            if (enabled && !await EnsureAccelerationDisclaimerAsync())
            {
                _syncingSettings = true; try { enableAcceleration.IsOn = false; } finally { _syncingSettings = false; }
                return;
            }
            if (enabled && !await WattSocks5TlsRelay.ProbeNoAuthListenerAsync(port))
            {
                _syncingSettings = true; try { enableAcceleration.IsOn = false; } finally { _syncingSettings = false; }
                ShowToast("未检测到瓦特工具箱本机 SOCKS5 服务（默认端口 8868）；请启动该服务或检查“高级连接设置”。", true);
                return;
            }
            bool accepted = _settings.Current.DirectedAccelerationDisclaimerAccepted;
            bool saved = _settings.SetDirectedAcceleration(enabled, port, accepted);
            if (!saved)
            {
                _syncingSettings = true; try { enableAcceleration.IsOn = _settings.Current.DirectedAccelerationEnabled; } finally { _syncingSettings = false; }
                ShowToast(_settings.LastPersistenceError ?? "定向加速设置未能保存。", true);
                return;
            }
            ShowToast(enabled ? "定向加速已启用；只有指定登录与下载请求会尝试使用本机节点。" : "定向加速已关闭，后续连接使用官方直连。");
        };
        ObserveSetting(() => enableAcceleration.IsOn = _settings.Current.DirectedAccelerationEnabled);
        acceleration.Children.Add(enableAcceleration);
        ContentPanel.Children.Add(acceleration);
    }

    private void RenderAccountsSection()
    {
        ContentPanel.Children.Add(CreateHeader("账号管理", "管理本机 DPAPI 安全存储的账号密码（数据受 Windows 系统加密保护）。"));

        // 账号管理器开关
        var cardMgr = CreateCard("自动保存登录凭据", "自动同步账号与渠道授权到本机加密凭据箱，可通过昵称卡片直接登录。");
        var swMgr = new ToggleSwitch { IsOn = _settings.Current.Manager, HorizontalAlignment = HorizontalAlignment.Right };
        swMgr.Toggled += (_, _) => { if (!_syncingSettings) _settings.Update(s => s.Manager = swMgr.IsOn); };
        ObserveSetting(() => swMgr.IsOn = _settings.Current.Manager);
        cardMgr.Children.Add(swMgr);
        ContentPanel.Children.Add(cardMgr);

        // 退出所有账号操作
        var cardActions = CreateCard("批量操作", "退出当前所有运行中的账号，或清除本机保存的全部账号信息。");
        var panelActions = new SettingsActionPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };

        var btnLogoutAll = new Button { Content = "退出所有账号" };
        btnLogoutAll.Click += (_, _) =>
        {
            _settings.TriggerLogoutAll();
            ShowToast("已向所有标签页发送退出登录指令！");
        };

        var btnClearAll = new Button { Content = "清空已存账号", Style = HeroTheme.Style("HeroDangerButton") };
        btnClearAll.Click += (_, _) =>
        {
            bool saved = _credentials.TryClear();
            RefreshAccountsList();
            ShowToast(saved ? "已清空本机保存的所有账号！" : _credentials.LastPersistenceError ?? "清空失败，请重试。", !saved);
        };

        panelActions.Children.Add(btnLogoutAll);
        panelActions.Children.Add(btnClearAll);
        cardActions.Children.Add(panelActions);
        ContentPanel.Children.Add(cardActions);

        _accountsList = new VirtualSettingsList("已保存账号");
        _accountsEmpty = new TextBlock
        {
            Text = "暂无已保存的账号，登录游戏时将自动提示保存。",
            Foreground = HeroTheme.Brush("HeroTextSecondary"), TextWrapping = TextWrapping.Wrap
        };
        ContentPanel.Children.Add(_accountsList);
        ContentPanel.Children.Add(_accountsEmpty);
        _accountsWarning = new InfoBar { Severity = InfoBarSeverity.Warning, IsClosable = false, Visibility = Visibility.Collapsed };
        _retryAccountSave = new Button { Content = "重试保存账号变更", Visibility = Visibility.Collapsed };
        _retryAccountSave.Click += (_, _) =>
        {
            bool saved = _credentials.RetryPending();
            RefreshAccountsList();
            ShowToast(saved ? "账号变更已写入磁盘。" : _credentials.LastPersistenceError ?? "保存失败。", !saved);
        };
        ContentPanel.Children.Insert(1, _accountsWarning);
        ContentPanel.Children.Insert(2, _retryAccountSave);
        RefreshAccountsList();
    }

    private void RefreshAccountsList()
    {
        if (_closed || _accountsList == null) return;
        var descriptors = new List<SettingsListItem>();
        var summaries = _credentials.ListAllSummaries(verifiedOnly: true);
        foreach (var entry in EntriesManager.Entries)
        foreach (var item in summaries.GetValueOrDefault(entry.Id) ?? Array.Empty<CredentialStore.AccountSummary>())
        {
            descriptors.Add(new(entry.Id + ":" + item.Account, item.ToString(), () =>
            {
                var card = CreateCard(string.IsNullOrWhiteSpace(item.Nick) ? "未获取昵称" : item.Nick, $"账号：{item.Account} · {entry.Label}");
                string time = item.LastUsedAt > 0 && item.LastUsedAt <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
                    ? DateTimeOffset.FromUnixTimeMilliseconds(item.LastUsedAt).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "暂无记录";
                card.Children.Add(new TextBlock { Text = "最近使用：" + time, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                var actions = new SettingsActionPanel();
                var open = new Button { Content = "新标签打开", Style = HeroTheme.Style("HeroSecondaryButton") };
                open.Click += (_, _) => RequestOpenAccountInNewTab?.Invoke(entry.Id, item.Account);
                var remove = new Button { Content = "删除", Style = HeroTheme.Style("HeroDangerButton") };
                remove.Click += (_, _) =>
                {
                    bool saved = _credentials.Remove(entry.Id, item.Account);
                    RefreshAccountsList();
                    ShowToast(saved ? "账号已删除" : _credentials.LastPersistenceError ?? "删除失败", !saved);
                };
                actions.Children.Add(open); actions.Children.Add(remove); card.Children.Add(actions);
                PrepareContent(card);
                return card;
            }));
        }
        _accountsList.Reconcile(descriptors);
        _accountsList.Visibility = descriptors.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_accountsEmpty != null) _accountsEmpty.Visibility = descriptors.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_accountsWarning != null)
        {
            string? warning = _credentials.LastPersistenceError ?? _credentials.LastReadError ?? _credentials.RecoveryNotice;
            _accountsWarning.Message = warning ?? "";
            _accountsWarning.IsOpen = warning != null;
            _accountsWarning.Visibility = warning == null ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_retryAccountSave != null) _retryAccountSave.Visibility = _credentials.HasPendingChanges ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderUpdatesSection()
    {
        ContentPanel.Children.Add(CreateHeader("更新与关于", "客户端与插件更新独立管理，下载完成后由你决定何时应用。"));

        var cardBuiltIns = CreateCard("内置插件自动更新", "锦囊袋与小抄在后台检查并暂存更新；不会自动重载游戏，更新在下次启动或手动重载后应用。下载会校验来源、长度与哈希。");
        var updateSettingRow = new SettingsActionPanel { HorizontalAlignment = HorizontalAlignment.Stretch, Spacing = 12 };
        updateSettingRow.Children.Add(new TextBlock { Text = "自动更新内置插件", VerticalAlignment = VerticalAlignment.Center });
        var autoUpdate = new ToggleSwitch { IsOn = _settings.Current.AutoUpdateBuiltInPlugins, HorizontalAlignment = HorizontalAlignment.Right };
        autoUpdate.Toggled += (_, _) =>
        {
            if (_syncingSettings) return;
            _settings.SetAutoUpdateBuiltInPlugins(autoUpdate.IsOn);
        };
        ObserveSetting(() => autoUpdate.IsOn = _settings.Current.AutoUpdateBuiltInPlugins);
        updateSettingRow.Children.Add(autoUpdate);
        cardBuiltIns.Children.Add(updateSettingRow);
        var pluginUpdateActions = new SettingsActionPanel { HorizontalAlignment = HorizontalAlignment.Left, Spacing = 8 };
        var btnCheckBuiltIns = new Button { Content = "立即检查插件更新" };
        btnCheckBuiltIns.Click += async (_, _) =>
        {
            using var pendingOperation = UiOperationRecord.Current?.Hold();
            if (_closed) { UiOperationRecord.Current?.Cancel(); return; }
            btnCheckBuiltIns.IsEnabled = false;
            try
            {
                if (_builtInUpdates == null) throw new InvalidOperationException("更新服务尚未初始化");
                var result = await _builtInUpdates.CheckWithResultAsync(manual: true, _lifetime.Token);
                if (result == OperationResult.Failure) UiOperationRecord.Current?.Fail();
                else if (result == OperationResult.Cancelled) UiOperationRecord.Current?.Cancel();
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { UiOperationRecord.Current?.Cancel(); }
            catch (Exception ex) { UiOperationRecord.Current?.Fail(); if (!_closed && _builtInUpdateStatusText != null) _builtInUpdateStatusText.Text = "检查失败：" + ex.Message; }
            finally { if (!_closed) btnCheckBuiltIns.IsEnabled = true; }
        };
        pluginUpdateActions.Children.Add(btnCheckBuiltIns);
        cardBuiltIns.Children.Add(pluginUpdateActions);
        _builtInUpdateStatusText = new TextBlock
        {
            Text = _builtInUpdates?.Status ?? "更新服务未初始化",
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = HeroTheme.Brush("HeroTextSecondary"),
            TextWrapping = TextWrapping.Wrap
        };
        cardBuiltIns.Children.Add(_builtInUpdateStatusText);
        ContentPanel.Children.Add(cardBuiltIns);

        ContentPanel.Children.Add(CreateClientUpdateCard());
    }

    private StackPanel CreateClientUpdateCard()
    {
        var card = CreateCard("客户端更新", $"综合微端版本：{_settings.ClientVersion}");
        card.Children.Add(new TextBlock { Text = "在独立窗口检查、下载和安装更新。隐藏或关闭更新窗口会继续后台工作；真正退出应用会停止任务。",
            TextWrapping = TextWrapping.Wrap });
        var open = new Button { Content = "打开独立更新窗口", HorizontalAlignment = HorizontalAlignment.Left };
        open.Click += (_, _) => ClientUpdateWindows.Show(this);
        card.Children.Add(open);
        return card;
    }

    private void RenderPermissionsSection()
    {
        ContentPanel.Children.Add(CreateHeader("权限与安全", "管理网页使用的设备与系统权限。剪贴板读取默认开启，其他权限默认关闭；已保存的选择会保留。"));

        // 安全提示卡片
        var tipCard = new Grid
        {
            Background = HeroTheme.Brush("HeroPrimaryBackground"),
            Padding = new Thickness(16, 12, 16, 12),
            CornerRadius = new CornerRadius(HeroThemeTokens.CardRadius),
            BorderThickness = new Thickness(1),
            BorderBrush = HeroTheme.Brush("HeroBorder"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        tipCard.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tipCard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconShield = new FontIcon
        {
            Glyph = "\uEA18",
            FontSize = 20,
            Foreground = HeroTheme.Brush("HeroPrimary"),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(iconShield, 0);

        var txtTip = new TextBlock
        {
            Text = "微端静默安全沙箱已生效：所有未授权的摄像头、麦克风、地理定位、后台系统通知与剪贴板访问均会被自动静默拦截并丢弃，彻底杜绝网页恶意偷录与广告弹窗骚扰。",
            FontSize = 13,
            Foreground = HeroTheme.Brush("HeroTextPrimary"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(txtTip, 1);

        tipCard.Children.Add(iconShield);
        tipCard.Children.Add(txtTip);
        ContentPanel.Children.Add(tipCard);

        var cur = _settings.Current;

        // 1. 摄像头
        var cardCam = CreateCard("允许使用摄像头", "允许网页向系统申请调用物理摄像头或虚拟视频输入设备（默认关闭）。");
        var swCam = new ToggleSwitch { IsOn = cur.PermCamera, HorizontalAlignment = HorizontalAlignment.Right };
        cardCam.Children.Add(swCam);
        ContentPanel.Children.Add(cardCam);

        // 2. 麦克风
        var cardMic = CreateCard("允许使用麦克风", "允许网页向系统申请调用麦克风或录音音频设备（默认关闭）。");
        var swMic = new ToggleSwitch { IsOn = cur.PermMicrophone, HorizontalAlignment = HorizontalAlignment.Right };
        cardMic.Children.Add(swMic);
        ContentPanel.Children.Add(cardMic);

        // 3. 地理位置
        var cardGeo = CreateCard("允许访问地理位置", "允许网页申请获取当前设备的精确或大致地理定位（默认关闭）。");
        var swGeo = new ToggleSwitch { IsOn = cur.PermGeolocation, HorizontalAlignment = HorizontalAlignment.Right };
        cardGeo.Children.Add(swGeo);
        ContentPanel.Children.Add(cardGeo);

        // 4. 桌面通知
        var cardNotif = CreateCard("允许发送系统与桌面通知", "允许网页向 Windows 任务栏或通知中心推送后台弹窗与消息（默认关闭）。");
        var swNotif = new ToggleSwitch { IsOn = cur.PermNotifications, HorizontalAlignment = HorizontalAlignment.Right };
        cardNotif.Children.Add(swNotif);
        ContentPanel.Children.Add(cardNotif);

        // 5. 剪贴板读取
        var cardClip = CreateCard("允许网页读取系统剪贴板", "允许网页读取系统剪贴板中的内容（默认开启，可随时关闭）。");
        var swClip = new ToggleSwitch { IsOn = cur.PermClipboard, HorizontalAlignment = HorizontalAlignment.Right };
        cardClip.Children.Add(swClip);
        ContentPanel.Children.Add(cardClip);

        // 绑定切换事件
        void SavePermissions()
        {
            if (_suppressPermissionEvents || _syncingSettings || _closed) return;
            _settings.UpdatePermissions(swCam.IsOn, swMic.IsOn, swGeo.IsOn, swNotif.IsOn, swClip.IsOn);
            ShowToast("权限设置已更新，主程序各标签页即时生效！");
        }

        swCam.Toggled += (_, _) => SavePermissions();
        swMic.Toggled += (_, _) => SavePermissions();
        swGeo.Toggled += (_, _) => SavePermissions();
        swNotif.Toggled += (_, _) => SavePermissions();
        swClip.Toggled += (_, _) => SavePermissions();
        ObserveSetting(() =>
        {
            swCam.IsOn = _settings.Current.PermCamera;
            swMic.IsOn = _settings.Current.PermMicrophone;
            swGeo.IsOn = _settings.Current.PermGeolocation;
            swNotif.IsOn = _settings.Current.PermNotifications;
            swClip.IsOn = _settings.Current.PermClipboard;
        });

        // 一键重置全部阻止
        var cardReset = CreateCard("权限重置与安全加固", "一键关闭所有设备与系统权限，包括剪贴板读取。");
        var btnReset = new Button
        {
            Content = "一键全部重置为阻止 (推荐高安全状态)",
            Style = ResourceHelper.TryGetStyle("HeroDangerButton") ?? ResourceHelper.TryGetStyle("HeroPrimaryButton"),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        btnReset.Click += (_, _) =>
        {
            _suppressPermissionEvents = true;
            try
            {
                swCam.IsOn = swMic.IsOn = swGeo.IsOn = swNotif.IsOn = swClip.IsOn = false;
            }
            finally { _suppressPermissionEvents = false; }
            SavePermissions();
        };
        cardReset.Children.Add(btnReset);
        ContentPanel.Children.Add(cardReset);
    }

    private void RenderPerformanceSection()
    {
        ContentPanel.Children.Add(CreateHeader("性能与兼容", "降低多开加载压力，保持后台账号在线。"));
        void AddSwitch(string title, string description, Func<ShellSettings, bool> read, Action<bool> save)
        {
            var card = CreateCard(title, description);
            var toggle = new ToggleSwitch { IsOn = read(_settings.Current), OnContent = "已开启", OffContent = "已关闭" };
            toggle.Toggled += (_, _) => { if (_syncingSettings || _closed) return; save(toggle.IsOn); ShowToast(_settings.LastPersistenceError ?? "设置已保存", _settings.LastPersistenceError != null); };
            ObserveSetting(() => toggle.IsOn = read(_settings.Current));
            card.Children.Add(toggle);
            ContentPanel.Children.Add(card);
        }
        AddSwitch("硬件加速（GPU 渲染）", "默认开启。修改后重启客户端生效；出现驱动兼容问题时可关闭。", s => s.HardwareAccelerationEnabled, _settings.SetHardwareAcceleration);
        if (CoreApp.Current != null)
            ContentPanel.Children.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Informational,
                Title = "本次启动配置", Message = CoreApp.Current.HardwareAccelerationEnabled ? "硬件加速已请求开启；修改开关后需要重启。" : "硬件加速已关闭；修改开关后需要重启。" });
        AddSwitch("错峰加载标签页", "默认开启。依次初始化新标签并编译大型脚本，当前标签优先；关闭后允许并行加载。", s => s.StaggeredTabLoadingEnabled, _settings.SetStaggeredTabLoading);
        AddSwitch("后台内存优化", "默认开启。后台停留 5 秒后申请降低内存占用，切回立即恢复；不冻结、休眠或卸载游戏。", s => s.BackgroundMemoryOptimizationEnabled, _settings.SetBackgroundMemoryOptimization);
        var diagnostics = CreateCard("故障诊断", "日志保存在用户目录，按大小轮转，导出时过滤敏感信息；不会自动上传。");
        if (DiagnosticLog.PreviousFailure != null)
            diagnostics.Children.Add(new TextBlock { Text = "检测到上一次运行存在未处理故障，可导出诊断协助排查。", TextWrapping = TextWrapping.Wrap });
        var export = new Button { Content = "导出诊断报告" };
        export.Click += (_, _) =>
        {
            try
            {
                string path = DiagnosticLog.Export();
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
                ShowToast("诊断报告已导出到用户目录。");
            }
            catch (Exception ex) { ShowToast("导出失败：" + ex.Message, true); }
        };
        diagnostics.Children.Add(export);
        ContentPanel.Children.Add(diagnostics);
    }

    private void RenderAboutSection() { RenderUpdatesSection(); RenderVersionSummary(); }

    private void RefreshRunningVersions()
    {
        if (_closed) return;
        if (_runningVersions == null) return;
        _runningVersions.Text = _builtInUpdates?.DescribeRunningVersions(_settings.ClientVersion, _runtimePageId)
            ?? $"客户端：{_settings.ClientVersion}\n组件运行状态服务尚未初始化";
    }

    private void RenderVersionSummary()
    {
        var card = CreateCard("当前运行版本", "组件版本依据游戏页面实际回报；下载更新后需要重载页面才会应用。");
        _runningVersions = new TextBlock { TextWrapping = TextWrapping.Wrap };
        RefreshRunningVersions();
        card.Children.Add(_runningVersions);
        card.Children.Add(new HyperlinkButton { Content = "GitHub 仓库", NavigateUri = new Uri("https://github.com/Clarrycy/jinnangmiaoji") });
        ContentPanel.Children.Add(card);
    }

    private void RenderExperimentalSection()
    {
        ContentPanel.Children.Add(CreateHeader("游戏显示", "调整游戏内容的显示区域，可随时恢复原有布局。"));
        if (_heroSettings != null) return;

        var card = CreateCard("游戏画面适配", "默认使用智能匹配，每次窗口大小或系统缩放变化时重新计算游戏显示尺寸，并为右侧小抄保留空间。手动调整支持四角调整框、滑块或百分比，调整框可随时显示或隐藏。选择“无”恢复游戏原始布局。");
        var modes = new ComboBox { Header = "显示模式", MinWidth = 220, ItemsSource = new[] { "无", "智能匹配", "手动调整" }, SelectedIndex = (int)_settings.Current.GameViewportMode };
        _viewportModeCombo = modes;
        card.Children.Add(modes);
        var manualPanel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 12, 0, 0),
            Visibility = _settings.Current.GameViewportMode == GameViewportMode.Manual ? Visibility.Visible : Visibility.Collapsed };
        _viewportManualPanel = manualPanel;
        _viewportScaleText = new TextBlock();
        _viewportScaleSlider = new Slider { Minimum = 25, Maximum = 150, StepFrequency = 1, Header = "画面缩放（25%–150%）", HorizontalAlignment = HorizontalAlignment.Stretch };
        _viewportScaleInput = new NumberBox { Header = "缩放比例（%）", Minimum = 25, Maximum = 150, SmallChange = 1, LargeChange = 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 220, HorizontalAlignment = HorizontalAlignment.Left,
            ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten };
        SyncViewportScale(_settings.Current.ExperimentalGameViewportScale);
        _viewportScaleSlider.ValueChanged += (_, e) =>
        {
            if (!_syncingViewportScale) _settings.SetExperimentalGameViewportScale(e.NewValue / 100);
        };
        _viewportScaleInput.ValueChanged += (_, e) =>
        {
            if (_syncingViewportScale) return;
            if (double.IsFinite(e.NewValue)) _settings.SetExperimentalGameViewportScale(e.NewValue / 100);
        };
        _viewportScaleInput.LostFocus += (_, _) => SyncViewportScale(_settings.Current.ExperimentalGameViewportScale);
        var handles = new Button { Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        void RefreshHandles() => handles.Content = _settings.Current.GameViewportHandlesVisible ? "隐藏调整框" : "显示调整框";
        RefreshHandles();
        handles.Click += (_, _) => { _settings.SetGameViewportHandlesVisible(!_settings.Current.GameViewportHandlesVisible); RefreshHandles();
            if (_settings.LastPersistenceError != null) ShowToast("调整框设置尚未保存：" + _settings.LastPersistenceError, true); };
        ObserveSetting(RefreshHandles);
        manualPanel.Children.Add(handles);
        manualPanel.Children.Add(_viewportScaleText);
        manualPanel.Children.Add(_viewportScaleSlider);
        manualPanel.Children.Add(_viewportScaleInput);
        manualPanel.Children.Add(new TextBlock { Text = "100% 为实际游戏内容最大适配尺寸；超过 100% 时，超出游戏区域的部分将被裁剪。", TextWrapping = TextWrapping.Wrap });
        var resetScale = new Button { Content = "恢复最大游戏区域", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        resetScale.Click += (_, _) =>
        {
            _settings.SetExperimentalGameViewportScale(1.0);
            SyncViewportScale(_settings.Current.ExperimentalGameViewportScale);
            ShowToast(_settings.LastPersistenceError == null ? "游戏画面已恢复为最大适配尺寸。" : "设置未能保存到磁盘：" + _settings.LastPersistenceError, _settings.LastPersistenceError != null);
        };
        manualPanel.Children.Add(resetScale);
        card.Children.Add(manualPanel);
        modes.SelectionChanged += (_, _) =>
        {
            if (_syncingSettings || modes.SelectedIndex < 0) return;
            var mode = (GameViewportMode)modes.SelectedIndex;
            _settings.SetExperimentalGameViewportMode(mode);
            manualPanel.Visibility = mode == GameViewportMode.Manual ? Visibility.Visible : Visibility.Collapsed;
            ShowToast(_settings.LastPersistenceError == null ? "游戏画面显示模式已生效。" : "设置未能保存到磁盘：" + _settings.LastPersistenceError, _settings.LastPersistenceError != null);
        };
        ContentPanel.Children.Add(card);
    }

    private static Grid CreateComponentVersionRow(string title, string version, string note)
    {
        var row = new Grid
        {
            Background = HeroTheme.Brush("HeroElevated"),
            Padding = new Thickness(14, 10, 14, 10),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = HeroTheme.Brush("HeroBorder")
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Spacing = 2 };
        left.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Medium });
        left.Children.Add(new TextBlock { Text = note, FontSize = 11, Foreground = HeroTheme.Brush("HeroTextSecondary") });
        Grid.SetColumn(left, 0);

        var badge = new Border
        {
            Background = HeroTheme.Brush("HeroElevated"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 3, 10, 3),
            BorderThickness = new Thickness(1),
            BorderBrush = HeroTheme.Brush("HeroPrimaryBackground"),
            VerticalAlignment = VerticalAlignment.Center
        };
        badge.Child = new TextBlock
        {
            Text = version,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = HeroTheme.Brush("HeroSuccess")
        };
        Grid.SetColumn(badge, 1);

        row.Children.Add(left);
        row.Children.Add(badge);
        return row;
    }

    private static StackPanel CreateHeader(string title, string subtitle)
    {
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 8), Tag = "hero-header" };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.Bold });
        panel.Children.Add(new TextBlock { Text = subtitle, FontSize = 13, Foreground = HeroTheme.Brush("HeroTextSecondary") });
        return panel;
    }

    private StackPanel CreateCard(string title, string desc)
    {
        var panel = new StackPanel
        {
            Tag = "hero-card",
            Background = HeroTheme.Brush("HeroSurface"),
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(HeroThemeTokens.CardRadius),
            BorderThickness = new Thickness(1),
            BorderBrush = HeroTheme.Brush("HeroBorder"),
            Spacing = 6
        };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = desc, FontSize = 13, Foreground = HeroTheme.Brush("HeroTextSecondary") });
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) _searchCards[(_currentSection, title)] = panel;
        return panel;
    }

    // 在有限宽度内重新排版，不靠水平滚动或截断掩盖操作按钮。
    private static void MakeResponsive(Grid grid, FrameworkElement content, FrameworkElement actions)
    {
        grid.RowSpacing = 8;
        if (grid.RowDefinitions.Count == 0)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        void Arrange()
        {
            bool narrow = grid.ActualWidth < 600;
            Grid.SetRow(actions, narrow ? 1 : 0);
            Grid.SetColumn(actions, narrow ? 0 : 1);
            Grid.SetColumnSpan(content, narrow ? 2 : 1);
            Grid.SetColumnSpan(actions, narrow ? 2 : 1);
            actions.HorizontalAlignment = HorizontalAlignment.Left;
        }
        grid.SizeChanged += (_, _) => Arrange();
        Arrange();
    }

    private static void PrepareContent(FrameworkElement element)
    {
        if (element is StackPanel { Children.Count: 3 } card && card.Children[0] is TextBlock title &&
            card.Children[1] is TextBlock description && card.Children[2] is ToggleSwitch toggle)
        {
            card.Children.Clear();
            var labels = new StackPanel { Spacing = 6 };
            labels.Children.Add(title);
            labels.Children.Add(description);
            card.Children.Add(new SettingsRow(labels, toggle));
        }
        if (element is TextBlock text) text.TextWrapping = TextWrapping.Wrap;
        if (element is Button { Content: string label } button) button.Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap };
        if (element is Grid grid && grid.ColumnDefinitions.Count == 2 && grid.ColumnDefinitions[0].Width.IsStar && grid.ColumnDefinitions[1].Width.IsAuto && grid.Children.Count == 2 &&
            grid.Children[0] is FrameworkElement content && grid.Children[1] is FrameworkElement actions) MakeResponsive(grid, content, actions);
        if (element is Panel panel) foreach (var child in panel.Children.OfType<FrameworkElement>()) PrepareContent(child);
        if (element is Border border && border.Child is FrameworkElement childElement) PrepareContent(childElement);
    }

    private void ShowToast(string message, bool error = false)
    {
        if (error) UiOperationRecord.Current?.Fail();
        if (_closed) return;
        if (_heroReady) { _heroSettings?.Post(new { type = "toast", text = message, error }); RecordStatus(error ? "操作失败" : "设置操作", message, error); return; }
        if (_heroPendingToasts.Count >= 3) _heroPendingToasts.Dequeue();
        _heroPendingToasts.Enqueue((message, error));
        RecordStatus(error ? "操作失败" : "设置操作", message, error);
    }
}
