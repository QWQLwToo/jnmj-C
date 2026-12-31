using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Threading;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Helpers;
using Windows.Graphics;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Common.Models;
using Jinnangdai.Core;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Plugins;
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
    internal static List<MainWindow> LiveWindows { get; } = new();
    // Hold through native Close/Closed: another window must re-evaluate whether
    // it is last after all asynchronous tab retirement from the previous close.
    private static readonly SemaphoreSlim WindowCloseGate = new(1, 1);
    private class TabModel
    {
        public AuthSessionProjection AuthPresentation { get; } = new();
        public string? SavedAccount { get; set; }
        public long ConfirmedAt { get; set; }
        public long PreviousConfirmedAt { get; set; }
        public string? PreviousUid { get; set; }
        public string? PreferenceToken { get; set; }
        public bool CredentialLoginRequested { get; set; }
        public bool ResumeAuthorizationRequested { get; set; }
        public bool RecoveryPending { get; set; }
        public bool RestoreRequested { get; set; }
        public Dictionary<string, Jinnangdai.Common.Models.PluginMeta> CustomVersions { get; } = new();
        public HashSet<string> RegisteredCustomKeys { get; set; } = new();
        public Dictionary<string, GmRequestHost> CustomRequests { get; } = new();
        public Dictionary<string, (string Token, CoreWebView2Frame? Frame)> CustomMenus { get; } = new();
        public bool Closed { get; set; }
        public ViewLifetimeContext Context { get; } = new();
        public TabModel? Parent { get; init; }
        public string? StorageScriptId { get; set; }
        public List<Jinnangdai.Common.Models.PluginMeta> ScriptPlugins { get; set; } = new();
        public Task StorageRegistration { get; set; } = Task.CompletedTask;
        public int StorageRefreshVersion { get; set; }
        public Dictionary<(CoreWebView2Frame?, string), string> CustomTokens { get; } = new();
        public Dictionary<string, BrowserPopupManager.Popup> ScriptWindows { get; } = new();
        public HashSet<string> PendingScriptWindowCloses { get; } = new();
        public bool Recreating { get; set; }
        public bool BrowserExitDetected { get; set; }
        public CoreWebView2Environment? BrowserEnvironment { get; set; }
        public bool ControllerClosed { get; set; }
        public TaskCompletionSource CloseCompletion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? FailureMessage { get; set; }
        public string? FailureDetail { get; set; }
        public CancellationTokenSource Lifetime { get; } = new();
        public CancellationTokenSource Document { get; set; } = new();
        public IDisposable? StartupLease;
        public bool? AppliedLowMemory { get; set; }
        public string? LoggedQrStage { get; set; }
        public bool QrImageReported { get; set; }
        public CancellationTokenSource? MemoryPolicyCancellation { get; set; }
        public EventSubscriptions Subscriptions { get; set; } = new();
        public Dictionary<CoreWebView2Frame, EventSubscriptions> FrameSubscriptions { get; } = new();
        public FrameLifetimeRegistry<CoreWebView2Frame> Frames { get; } = new();
        public TabRecoveryPolicy Recovery { get; } = new();
        public string? RecoveryAddress { get; set; }
        public bool? NavigationSucceeded { get; set; }
        public string? PendingEntryNavigation { get; set; }
        public string? RetryableEntryNavigation { get; set; }
        public int NetworkRetryAttempts { get; set; }
        public int ResourceFailureCount { get; set; }
        public HashSet<(CoreWebView2Frame?, ulong)> InjectingDocuments { get; } = new();
        public HashSet<(CoreWebView2Frame?, ulong)> AppliedDocuments { get; } = new();
        public Dictionary<(CoreWebView2Frame?, ulong), ScriptInjector.ComponentSnapshot> ComponentSnapshots { get; } = new();
        public int Id { get; set; }
        public int Slot { get; set; }
        public int DisplaySlot { get; set; }
        public bool HadAuthenticatedSession { get; set; }
        public string EntryId { get; set; } = "guanfu";
        public string? ProviderId { get; set; }
        public string Nick { get; set; } = string.Empty;
        public string IdentityUid { get; set; } = string.Empty;
        public bool ConfirmedGameIdentity { get; set; }
        public CredentialLoginCandidate? CredentialCandidate { get; set; }
        public CancellationTokenSource? CredentialExpiry { get; set; }
        public long CredentialFlow { get; set; }
        public long CredentialGameSequence { get; set; }
        public Dictionary<string, long> IdentityDocuments { get; } = new();
        public bool Muted { get; set; }
        public TabViewItem TabItem { get; set; } = null!;
        public WebView2 WebView { get; set; } = null!;
        public GmRequestHost GmRequests { get; set; } = new();
        public ResponseStreamRegistry AssetStreams { get; } = new();
        public BackgroundMediaPublisher? BackgroundPublisher { get; set; }
        public GameAdBlockSession StartupAds { get; } = new();
        public bool Initialized { get; set; }
        public bool Loaded { get; set; }
        public string? ScriptId { get; set; }
        public string? CustomScriptId { get; set; }
        public int BootstrapRegistrationVersion { get; set; }
        public ulong NavigationId { get; set; }
        public long NavigationStartedAt { get; set; }
        public string? RuntimeReportToken { get; set; }
        public Dictionary<CoreWebView2Frame, string> FrameReportTokens { get; } = new();
        public ComponentOperationLedger ComponentOperations { get; } = new();
        public Dictionary<(CoreWebView2Frame? Frame, string Id), (OperationSource Source, string Label)> RunningScripts { get; } = new();
        public HashSet<(CoreWebView2Frame? Frame, string Id)> StartedCustomScripts { get; } = new();
        public long ScriptDiagnosticSecond { get; set; }
        public int ScriptDiagnosticCount { get; set; }
        public Dictionary<string, BackgroundDocument> BackgroundDocuments { get; } = new(StringComparer.Ordinal);
        public int QrRenderVersion { get; set; }
        public bool NeedsWebViewRecreation { get; set; }
        public string? ComponentFallbackAttempt { get; set; }
        public bool UnresponsiveWarningShown { get; set; }
        public DateTime RecoveryWindow { get; set; }
        public int RecoveryAttempts { get; set; }
        public string? PendingLoginProvider { get; set; }
        public System.Text.Json.JsonElement? LastQrState { get; set; }
        public int LoginRequest { get; set; }
        public int LoginStartedFor { get; set; }
        public string? LoginRequestProvider { get; set; }
        public int CompletedQrRequest { get; set; }
        public bool LoginBridgeReady { get; set; }
        public int LoginHandshakeGeneration { get; set; }
        public int WebUrlSeq { get; set; }
        public int ActiveWebUrlRequestId { get; set; }
        public string? ActiveWebUrlProvider { get; set; }
        public int WebUrlGeneration { get; set; }
        public bool WebUrlPending { get; set; }
        public string? LastQrError { get; set; }
        public TextBlock? HeaderSlot { get; set; }
        public TextBlock? HeaderChannel { get; set; }
        public TextBlock? HeaderNick { get; set; }
        public FontIcon? HeaderChannelChevron { get; set; }
        public FontIcon? HeaderSoundIcon { get; set; }
        public MenuFlyout? HeaderChannelFlyout { get; set; }
        public MenuFlyout? HeaderContextFlyout { get; set; }
        public Button? HeaderChannelButton { get; set; }
        public Button? HeaderSoundButton { get; set; }
        public Dictionary<CoreWebView2Frame, string> FrameUrls { get; } = new();
        // WebView2 can deliver DOMContentLoaded/NavigationCompleted for an older
        // document after a fast redirect has already started. Keep the navigation
        // id alongside the URL so enhancement injection never targets stale state.
        public Dictionary<CoreWebView2Frame, ulong> FrameNavigationIds { get; } = new();
    }

    private readonly ICoreApp _core;
    private readonly SettingsService _settings = SettingsService.Instance;
    private readonly List<TabModel> _tabs = new();
    private readonly HashSet<Task> _pendingTabCloses = new();
    private TabModel? _activeTab;
    private SettingsWindow? _settingsWindow;
    private static SettingsWindow? _sharedSettingsWindow;
    private static MainWindow? _settingsOwner;
    private int _nextTabId = 1;
    private string _pendingSaveEntry = "guanfu";
    private TabModel? _pendingSaveTab;
    private bool _allMuted = false;
    private bool _closed;
    private readonly WindowCloseFinalization _windowCloseFinalization = new();
    private bool _minimized;
    private bool _layoutQueued;
    private bool _viewportRefreshRunning, _viewportRefreshPending;
    private bool _viewportStateQueued;
    private double? _viewportPreview;
    private long _viewportRevision;
    private string? _windowStateSignature;
    private readonly CancellationTokenSource _windowLifetime = new();
    private DispatcherTimer? _uiLatencyTimer;
    private long _uiLastTick;
    private double _uiMaximumDelay;
    private readonly Microsoft.UI.Windowing.AppWindow? _resourcePolicyWindow;
    private TabModel? _webSheetTab;
    private string? _webSheetProvider;
    private DispatcherTimer? _vivoCookieTimer;
    private bool _webSheetInitialized;
    private EventSubscriptions _webSheetSubscriptions = new();
    private WebView2 WebSheetWebView { get; set; } = new();
    private PendingWebSheetRetirement? _pendingWebSheetRetirement;
    private AuthorizationAttempt? _authorizationAttempt;
    private readonly SemaphoreSlim _webSheetOperations = new(1, 1);
    private CoreWebView2Environment? _webSheetEnvironment;
    private readonly string _sessionId = Guid.NewGuid().ToString("N");
    private readonly PerformanceSampler _performance = new();
    private readonly System.Diagnostics.Stopwatch _startup = System.Diagnostics.Stopwatch.StartNew();
    private readonly Task _startupRestore = Task.CompletedTask;
    private readonly TaskCompletionSource _shellShown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DispatcherTimer? _performanceTimer;
    private DispatcherTimer? _sessionSelectionTimer;
    private bool _samplingPerformance;
    private bool _memoryPressureActive;
    private bool _nativeTabHeadersEnabled;
    private long _startupMilliseconds;
    private int _recoveries, _processFailures;
    private double _webSheetPreferredWidth = 460, _webSheetPreferredHeight = 620;
    private readonly BrowserPopupManager _popups;
    private readonly Dictionary<BrowserPopupManager.Popup, TabModel> _popupTabs = new();

    public MainWindow(ICoreApp core, string? initialEntry = null, string? providerId = null, int? restoreSlot = null, bool? initialMuted = null, string? initialAccount = null)
        : this(core, initialEntry, providerId, restoreSlot, true, initialMuted, initialAccount) { }

    private MainWindow(ICoreApp core, string? initialEntry, string? providerId, int? restoreSlot, bool initializeBrowser, bool? initialMuted = null, string? initialAccount = null)
    {
        _core = core;
        _nativeTabHeadersEnabled = !initializeBrowser;
        this.InitializeComponent();
        InitializeTrialShell();
        InitializeHeroTabs();
        LiveWindows.Add(this);
        Closed += (_, _) => LiveWindows.Remove(this);
        WebSheetHost.Children.Add(WebSheetWebView);
        _popups = new(DispatcherQueue, InlineBrowserHost, IsPopupOwnerVisible);
        _popups.PresentationChanged += UpdateNavButtons;
        _popups.PresentationChanged += BroadcastBattleBackground;
        _popups.PresentationChanged += QueueHeroTabs;
        _popups.HeroFeedback = true;
        Helpers.AppThemeService.Register(this);
        BrowserSurface.SizeChanged += (_, _) => QueueWindowLayout();
        ShellRoot.SizeChanged += (_, _) => QueueWindowLayout();
        ShellRoot.Loaded += (_, _) =>
        {
            if (ShellRoot.XamlRoot is { } root) root.Changed += OnXamlRootChanged;
        };
        PluginWorkspace.Current.Command += OnPluginCommand;

        // 设定初始窗口大小、居中与窗口图标
        try
        {
            this.AppWindow?.Resize(new SizeInt32(1366, 840));
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic) this.AppWindow?.Move(new(-20000, -20000));
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(iconPath))
            {
                this.AppWindow?.SetIcon(iconPath);
            }
        }
        catch { /* ignored */ }

        _ = LoadLoadingLogoAsync();

        if (!initializeBrowser)
        {
            Closed += (_, _) => { _closed = true; PluginWorkspace.Current.Command -= OnPluginCommand; };
            return;
        }
        WebViewEnvironmentManager.Shared.PreparingRecovery += PrepareEnvironmentRecoveryAsync;
        Closed += (_, _) => WebViewEnvironmentManager.Shared.PreparingRecovery -= PrepareEnvironmentRecoveryAsync;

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
        _settings.BattleBackgroundChanged += OnBattleBackgroundChanged;
        _settings.LobbyBackgroundChanged += OnLobbyBackgroundChanged;
        CoreApp.Current!.Marketplace.Changed += OnMarketplaceStateChanged;
        CoreApp.Current.GmStorage.Changed += OnGmStorageChanged;
        _settings.AutoUpdateBuiltInPluginsChanged += OnAutoUpdateBuiltInPluginsChanged;
        _settings.ExperimentalGameViewportModeChanged += OnExperimentalGameViewportModeChanged;
        _settings.GameViewportHandlesVisibleChanged += OnGameViewportHandlesVisibleChanged;
        _settings.ExperimentalGameViewportScaleChanged += OnExperimentalGameViewportScaleChanged;
        _settings.ExperimentalGameViewportScalePreviewed += OnExperimentalGameViewportScalePreviewed;
        _settings.ExperimentalGameViewportScalePreviewCancelled += OnExperimentalGameViewportScalePreviewCancelled;
        ScriptDiagnosticsChanged += SyncScriptDiagnostics;

        // Window shutdown releases only the slots owned by this window.
        this.Closed += OnWindowClosed;
        AppWindow!.Closing += OnWindowClosing;
        _performanceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice ? 10 : 30)
        };
        _performanceTimer.Tick += SamplePerformance;
        _performanceTimer.Start();
        _uiLastTick = System.Diagnostics.Stopwatch.GetTimestamp();
        _uiLatencyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _uiLatencyTimer.Tick += SampleUiLatency;
        _uiLatencyTimer.Start();
        _settings.PerformanceSettingsChanged += OnPerformanceSettingsChanged;
        _resourcePolicyWindow = AppWindow;
        if (_resourcePolicyWindow != null)
        {
            _resourcePolicyWindow.Changed += OnAppWindowChanged;
            UpdateWindowResourceState(_resourcePolicyWindow);
        }

        // 初始化第一个标签页
        var previous = initialEntry == null ? _settings.ClaimStartupSession() : Array.Empty<ClosedTabRecord>();
        int selectedSlot = _settings.Current.LastSelectedSlot;
        if (initialEntry == null)
        {
            _startupRestore = RestoreStartupTabsAsync(previous, selectedSlot, entry, prov);
        }
        else _ = CreateNewTabAsync(entry, prov, initialAccount, restoreSlot: restoreSlot, initialMuted: initialMuted);
        if (DiagnosticLog.PreviousFailure != null)
            ShowStorageWarning("上次运行异常结束。可在「性能与兼容」导出诊断，并通过标签列表恢复最近关闭的账号。");
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Compatibility)
        {
            ShowStorageWarning("当前为兼容启动：外部脚本已临时关闭，账号依次恢复。");
            var normal = new Button { Content = "恢复正常启动" };
            normal.Click += async (_, _) => { try { await ClientRestart.RestartAsync(true); } catch (Exception ex) { ShowStorageWarning(ex.Message); } };
            PersistenceWarning.ActionButton = normal;
        }
    }

    internal void BeginSessionRestore() => _shellShown.TrySetResult();

    private async Task RestoreStartupTabsAsync(IReadOnlyList<ClosedTabRecord> tabs, int selectedSlot, string entry, string? provider)
    {
        await _shellShown.Task;
        if (_closed) return;
        if (tabs.Count == 0)
        {
            await CreateNewTabAsync(entry, provider);
            return;
        }
        foreach (var saved in tabs.OrderByDescending(item => item.Slot == selectedSlot))
        {
            if (_closed) return;
            var opening = CreateNewTabAsync(saved.EntryId, saved.Provider, saved.Account, restoreSlot: saved.Slot);
            try { await opening.WaitAsync(TimeSpan.FromSeconds(25), _windowLifetime.Token); }
            catch (TimeoutException)
            {
                if (_tabs.FirstOrDefault(t => t.Slot == saved.Slot) is { Closed: false } pending)
                    ShowTabFailure(pending, "账号恢复较慢", "其他账号将继续加载，可等待或在此标签重试。");
            }
            catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested) { return; }
        }
    }

    internal Task CloseForRestartAsync()
        => _windowCloseFinalization.RunRestartRequestAsync(WindowCloseGate, () => _closed, async closeRequestId =>
        {
            if (!_closed) CleanupWindow();
            await _windowCloseFinalization.FinalizeAsync(closeRequestId, EnsureWebSheetRetirementAsync, async markNativeCloseReady =>
            {
                await Task.WhenAll(_pendingTabCloses.Append(_webSheetRetirement).ToArray());
                if (_windowCloseFinalization.NativeCloseReady) return;
                markNativeCloseReady();
                Close();
            });
        });

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        AppWindow.Closing -= OnWindowClosing;
        CleanupWindow();
    }

    private void OnWindowClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_windowCloseFinalization.NativeCloseReady) return;
        args.Cancel = true;
        RequestWindowClose();
    }

    private void RequestWindowClose()
    {
        if (!_windowCloseFinalization.TryBeginOrdinaryRequest(_closed, out var closeRequestId)) return;
        if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
        {
            await WindowCloseGate.WaitAsync();
            try
            {
                if (_windowCloseFinalization.NativeCloseReady) return;
                if (!_closed && ((_settings.Current.ConfirmClose && _tabs.Count > 1) || (LiveWindows.Count == 1 && ClientUpdateWindows.HasActiveWork)))
                {
                    if (_heroTabsReady && _heroStatesEnabled)
                    { if (!await ConfirmHeroCloseAsync()) return; }
                    else
                    {
                    var confirmation = new ContentDialog
                    {
                        XamlRoot = ShellRoot.XamlRoot,
                        Title = "关闭此窗口？",
                        Content = $"此窗口的 {_tabs.Count} 个账号页面将关闭，账号资料和标签记录会保留。" +
                            (LiveWindows.Count == 1 && ClientUpdateWindows.HasActiveWork ? "这是最后一个主窗口，退出会停止后台更新任务。若希望继续更新，请取消并隐藏更新窗口。" : ""),
                        PrimaryButtonText = "关闭窗口", CloseButtonText = "取消",
                        DefaultButton = ContentDialogButton.Close
                    };
                    if (await confirmation.ShowAsync() != ContentDialogResult.Primary) return;
                    }
                }
                if (!_closed)
                {
                    if (LiveWindows.Count == 1) await ClientUpdateWindows.ShutdownAsync();
                    CleanupWindow();
                }
                await _windowCloseFinalization.FinalizeAsync(closeRequestId, EnsureWebSheetRetirementAsync, async markNativeCloseReady =>
                {
                    await Task.WhenAll(_pendingTabCloses.Append(_webSheetRetirement).ToArray());
                    if (_windowCloseFinalization.NativeCloseReady) return;
                    if (LiveWindows.All(window => window._closed)) await ClientUpdateWindows.ShutdownAsync();
                    markNativeCloseReady();
                    Close();
                });
            }
            catch (Exception ex) { DiagnosticLog.Write("window-close", ex.ToString()); }
            finally { WindowCloseGate.Release(); _windowCloseFinalization.ReleaseRequest(closeRequestId); }
        })) _windowCloseFinalization.ReleaseRequest(closeRequestId);
    }

    private void CleanupWindow()
    {
        if (_closed) return;
        _settings.DefaultEntryChanged -= OnDefaultEntryChanged;
        _settings.AudioMuteDefaultChanged -= OnAudioMuteDefaultChanged;
        _settings.RequestLogoutAll -= OnRequestLogoutAll;
        _settings.RequestSwitchActiveTab -= OnRequestSwitchActiveTab;
        _settings.PluginsStateChanged -= OnPluginsStateChanged;
        _settings.BattleBackgroundChanged -= OnBattleBackgroundChanged;
        _settings.LobbyBackgroundChanged -= OnLobbyBackgroundChanged;
        if (CoreApp.Current is { } app)
        {
            app.Marketplace.Changed -= OnMarketplaceStateChanged;
            app.GmStorage.Changed -= OnGmStorageChanged;
        }
        _settings.AutoUpdateBuiltInPluginsChanged -= OnAutoUpdateBuiltInPluginsChanged;
        _settings.ExperimentalGameViewportModeChanged -= OnExperimentalGameViewportModeChanged;
        _settings.GameViewportHandlesVisibleChanged -= OnGameViewportHandlesVisibleChanged;
        _settings.ExperimentalGameViewportScaleChanged -= OnExperimentalGameViewportScaleChanged;
        _settings.ExperimentalGameViewportScalePreviewed -= OnExperimentalGameViewportScalePreviewed;
        _settings.ExperimentalGameViewportScalePreviewCancelled -= OnExperimentalGameViewportScalePreviewCancelled;
        ScriptDiagnosticsChanged -= SyncScriptDiagnostics;
        _closed = true;
        _windowLifetime.Cancel();
        if (ShellRoot.XamlRoot is { } xamlRoot) xamlRoot.Changed -= OnXamlRootChanged;
        if (_uiLatencyTimer != null) { _uiLatencyTimer.Stop(); _uiLatencyTimer.Tick -= SampleUiLatency; _uiLatencyTimer = null; }
        if (_performanceTimer != null) { _performanceTimer.Stop(); _performanceTimer.Tick -= SamplePerformance; _performanceTimer = null; }
        PluginWorkspace.Current.Command -= OnPluginCommand;
        SaveSession();
        if (_sessionSelectionTimer != null)
        {
            _sessionSelectionTimer.Tick -= OnSessionSelectionTick;
            _sessionSelectionTimer = null;
        }
        _settings.CloseWindowSession(_sessionId);
        _settings.PerformanceSettingsChanged -= OnPerformanceSettingsChanged;
        if (_resourcePolicyWindow != null)
            _resourcePolicyWindow.Changed -= OnAppWindowChanged;
        _vivoCookieTimer?.Stop();
        _vivoCookieTimer = null;
        CloseWebSheet();
        foreach (var tab in _tabs.ToArray())
        {
            var record = SnapshotTab(tab);
            record.ClosedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _settings.RememberClosedTab(record);
            DisposeTab(tab);
        }
        _tabs.Clear();
        if (!LiveWindows.Any(window => !window._closed)) _sharedSettingsWindow?.CloseFromOwner();
        else if (ReferenceEquals(_settingsOwner, this))
        {
            _settingsOwner = LiveWindows.LastOrDefault(window => !window._closed);
            _sharedSettingsWindow?.SetRuntimePageContext(_settingsOwner?._activeTab is { } active ? _settingsOwner.PageId(active) : null);
        }
        _settingsWindow = null;
    }

    private void OnPerformanceSettingsChanged() => DispatcherQueue.TryEnqueue(ApplyResourcePolicies);

    private void FitOverlayCards()
    {
        if (BrowserSurface.ActualWidth <= 0 || BrowserSurface.ActualHeight <= 0) return;
        double width = Math.Max(240, BrowserSurface.ActualWidth - 32);
        static void Width(FrameworkElement element, double value) { if (element.Width != value) element.Width = value; }
        Width(SavePromptCard, Math.Min(310, width));
        Width(QrDialogCard, Math.Min(340, width));
        Width(WebSheetContainer, Math.Min(_webSheetPreferredWidth, width));
        double height = Math.Min(_webSheetPreferredHeight, Math.Max(240, BrowserSurface.ActualHeight - 32));
        if (WebSheetContainer.Height != height) WebSheetContainer.Height = height;
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => QueueWindowLayout();

    private void QueueWindowLayout()
    {
        if (_closed || _layoutQueued) return;
        _layoutQueued = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _layoutQueued = false;
            if (_closed) return;
            bool compact = ShellRoot.ActualWidth < (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell ? 920 : 640);
            var visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            BtnBack.Visibility = BtnForward.Visibility = BtnTabList.Visibility = BtnMuteAll.Visibility = visibility;
            MainTabView.Resources["TabViewItemMinWidth"] = compact ? 120.0 : 212.0;
            FitOverlayCards();
            QueueGameViewportRefresh();
            string state = $"presenter={AppWindow.Presenter.Kind}; state={(AppWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter)?.State}; width={ShellRoot.ActualWidth:0.0}; height={ShellRoot.ActualHeight:0.0}; dpi={ShellRoot.XamlRoot?.RasterizationScale:0.00}";
            if (state != _windowStateSignature) { _windowStateSignature = state; DiagnosticLog.Write("window-state", state); }
        });
    }

    // One in-flight native bridge call, latest-size wins. DOM resize remains
    // the primary path; this also covers WinUI composition/DPI restoration.
    private async void QueueGameViewportRefresh()
    {
        if (_closed || CoreApp.Current?.Injector is not { } injector || _settings.Current.GameViewportMode == GameViewportMode.Disabled) return;
        _viewportRefreshPending = true;
        if (_viewportRefreshRunning) return;
        _viewportRefreshRunning = true;
        try
        {
            while (!_closed && _viewportRefreshPending)
            {
                _viewportRefreshPending = false;
                var tab = _activeTab;
                if (tab == null || tab.Closed) continue;
                var view = tab.WebView;
                string script = injector.BuildGameViewportRefreshScript();
                if (view.CoreWebView2 is { } core && IsGameUrl(core.Source))
                    await core.ExecuteScriptAsync(script);
                foreach (var frame in tab.FrameUrls.Keys.ToArray())
                {
                    if (_closed || tab.Closed || !ReferenceEquals(view, tab.WebView) || !ReferenceEquals(tab, _activeTab)) break;
                    if (!tab.Frames.IsCurrent(frame) || !tab.FrameUrls.TryGetValue(frame, out var url) || !IsGameUrl(url)) continue;
                    await frame.ExecuteScriptAsync(script);
                }
            }
        }
        catch (Exception ex) { DiagnosticLog.Write("viewport-refresh", ex.GetType().Name, level: DiagnosticLevel.Warning); }
        finally { _viewportRefreshRunning = false; }
    }

    private void SampleUiLatency(object? sender, object args)
    {
        double delay = Math.Max(0, System.Diagnostics.Stopwatch.GetElapsedTime(_uiLastTick).TotalMilliseconds - 250);
        _uiLastTick = System.Diagnostics.Stopwatch.GetTimestamp();
        _uiMaximumDelay = Math.Max(_uiMaximumDelay, delay);
        if (!_closed && delay > 2000) DiagnosticLog.Write("ui-stall", $"delayMs={delay:0}; tabs={_tabs.Count}; state={_windowStateSignature}", level: DiagnosticLevel.Warning);
    }

    private async void SamplePerformance(object? sender, object args) => await SamplePerformanceAsync();

    private async Task SamplePerformanceAsync()
    {
        if (_closed || _samplingPerformance) return;
        _samplingPerformance = true;
        try
        {
            var environments = _tabs.Where(t => !t.Closed).Select(t => t.BrowserEnvironment)
                .Append(_heroTabs?.Core?.Environment).Append(_webSheetEnvironment).OfType<CoreWebView2Environment>().Distinct();
            var processes = environments.SelectMany(e => e.GetProcessInfos()).GroupBy(p => p.ProcessId)
                .ToDictionary(group => (int)group.Key, group => group.First().Kind.ToString());
            processes[Environment.ProcessId] = "Client";
            int tabs = _tabs.Count, recoveries = _recoveries, failures = _processFailures;
            long startupMilliseconds = _startupMilliseconds;
            double maximumDelay = _uiMaximumDelay;
            _uiMaximumDelay = 0;
            PerformanceSample? captured = null;
            await Task.Run(() =>
            {
                captured = _performance.Capture(processes, tabs, startupMilliseconds, recoveries, failures);
                DiagnosticLog.Write("performance", JsonSerializer.Serialize(captured));
                DiagnosticLog.Write("ui-latency", $"maximumDelayMs={maximumDelay:0}");
            }, _windowLifetime.Token);
            if (captured is { } sample)
            {
                long pressureThreshold = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice
                    ? 640L * 1024 * 1024 : 1024L * 1024 * 1024;
                bool pressure = sample.PrivateBytes >= (_memoryPressureActive ? pressureThreshold * 4 / 5 : pressureThreshold);
                if (pressure != _memoryPressureActive)
                {
                    _memoryPressureActive = pressure;
                    ApplyResourcePolicies();
                    DiagnosticLog.Write("memory-pressure", $"active={pressure}; privateBytes={sample.PrivateBytes}",
                        level: pressure ? DiagnosticLevel.Warning : DiagnosticLevel.Info);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { DiagnosticLog.Write("performance", ex.GetType().Name, level: DiagnosticLevel.Warning); }
        finally { _samplingPerformance = false; }
    }

    private static ClosedTabRecord SnapshotTab(TabModel tab) => new()
    {
        Slot = tab.Slot, DisplaySlot = tab.DisplaySlot, EntryId = tab.EntryId, Provider = tab.ProviderId,
        Nick = tab.Nick,
        Account = tab.ConfirmedGameIdentity || tab.HadAuthenticatedSession ||
            (!string.IsNullOrWhiteSpace(tab.SavedAccount) && CoreApp.Current?.Credentials.Contains(tab.EntryId, tab.SavedAccount) == true) ? tab.SavedAccount : null,
        UserId = tab.IdentityUid,
        ConfirmedAt = tab.ConfirmedAt,
        HasConfirmedIdentity = tab.ConfirmedGameIdentity || tab.HadAuthenticatedSession
    };
    private void SaveSession()
    {
        _sessionSelectionTimer?.Stop();
        _settings.SaveWindowSession(_sessionId, _tabs.Select(SnapshotTab), _activeTab?.Slot ?? 0);
    }

    private void QueueSessionSelectionSave()
    {
        if (_closed) return;
        if (_sessionSelectionTimer == null)
        {
            _sessionSelectionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
            _sessionSelectionTimer.Tick += OnSessionSelectionTick;
        }
        _sessionSelectionTimer.Stop();
        _sessionSelectionTimer.Start();
    }

    private void OnSessionSelectionTick(object? sender, object args)
    {
        if (!_closed) SaveSession();
    }

    private void OnAppWindowChanged(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowChangedEventArgs args)
    { UpdateWindowResourceState(sender); QueueWindowLayout(); }

    private void UpdateWindowResourceState(Microsoft.UI.Windowing.AppWindow window)
    {
        if (_closed) return;
        bool minimized = window.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter &&
            presenter.State == Microsoft.UI.Windowing.OverlappedPresenterState.Minimized;
        if (_minimized == minimized) return;
        _minimized = minimized;
        ApplyResourcePolicies();
    }

    private void ApplyResourcePolicies()
    {
        if (_closed) return;
        BroadcastBattleBackground();
        foreach (var tab in _tabs.ToArray()) ApplyResourcePolicy(tab);
    }

    private async void ApplyResourcePolicy(TabModel tab)
    {
        if (_closed || tab.Closed) return;
        var view = tab.WebView;
        bool visible = tab == _activeTab && !_minimized;
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        int zIndex = visible ? 10 : 0;
        if (view.Visibility != visibility) view.Visibility = visibility;
        if (view.IsHitTestVisible != visible) view.IsHitTestVisible = visible;
        if (view.Opacity != (visible ? 1 : 0)) view.Opacity = visible ? 1 : 0;
        if (Canvas.GetZIndex(view) != zIndex) Canvas.SetZIndex(view, zIndex);

        bool low = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice ||
            _settings.Current.BackgroundMemoryOptimizationEnabled && !visible;
        if (low && tab.MemoryPolicyCancellation != null) return;
        tab.MemoryPolicyCancellation?.Cancel();
        tab.MemoryPolicyCancellation = null;
        if (tab.AppliedLowMemory == low || view.CoreWebView2 is not { } core) return;

        using var cancellation = low ? CancellationTokenSource.CreateLinkedTokenSource(tab.Lifetime.Token, _windowLifetime.Token) : null;
        tab.MemoryPolicyCancellation = cancellation;
        try
        {
            if (cancellation != null && !_memoryPressureActive) await Task.Delay(TimeSpan.FromSeconds(5), cancellation.Token);
            if (_closed || tab.Closed || cancellation?.IsCancellationRequested == true || view != tab.WebView) return;
            core.MemoryUsageTargetLevel = low
                ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
            tab.AppliedLowMemory = low;
            DiagnosticLog.Write("memory-policy", $"{tab.DisplaySlot} · " + (low ? "已请求浏览器降低后台内存占用，网络与登录仍按页面自身逻辑运行。" : "已恢复前台常规内存策略。"));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { DiagnosticLog.Write("memory-policy", ex.Message); }
        finally { if (ReferenceEquals(tab.MemoryPolicyCancellation, cancellation)) tab.MemoryPolicyCancellation = null; }
    }

    private void DisposeTab(TabModel tab)
    {
        if (!tab.Context.TryClose()) return;
        DiagnosticLog.Write("navigation-close", $"{tab.DisplaySlot} · 已关闭，正在取消该页面请求并释放资源。");
        tab.Closed = true;
        tab.ComponentOperations.CancelDocument();
        DiscardCredentialCandidate(tab); tab.IdentityDocuments.Clear();
        if (ReferenceEquals(_pendingSaveTab, tab))
        {
            _pendingSaveTab = null;
            SavePromptCard.Visibility = Visibility.Collapsed;
            TxtSavePassword.Password = string.Empty;
        }
        tab.MemoryPolicyCancellation?.Cancel();
        _popups.CloseOwned(tab);
        tab.CustomTokens.Clear();
        tab.PendingScriptWindowCloses.Clear();
        if (tab.Parent == null) PluginWorkspace.Current.Forget(PageId(tab));
        foreach (var host in tab.CustomRequests.Values) host.Dispose();
        tab.CustomRequests.Clear();
        tab.CustomMenus.Clear();
        tab.CustomVersions.Clear();
        tab.Lifetime.Cancel();
        tab.Document.Cancel();
        Interlocked.Exchange(ref tab.StartupLease, null)?.Dispose();
        tab.GmRequests.Dispose();
        tab.Frames.RetireAll();
        tab.FrameUrls.Clear();
        tab.FrameNavigationIds.Clear();
        tab.AppliedDocuments.Clear();
        tab.ComponentSnapshots.Clear();
        var view = tab.WebView;
        if (tab.Parent == null)
        {
            _pendingTabCloses.Add(tab.CloseCompletion.Task);
            DispatcherQueue.TryEnqueue(async () =>
            {
                await tab.Context.Operations.WaitAsync();
                try
                {
                    await _popups.CloseOwnedAsync(tab);
                    ForgetRuntimeDocuments(tab, detachLive: true);
                    tab.Subscriptions.Dispose();
                    if (!tab.ControllerClosed) { tab.ControllerClosed = true; view.Close(); }
                }
                catch (Exception ex) { DiagnosticLog.Write("view-close", ex.GetType().Name); }
                finally
                {
                    tab.AssetStreams.Dispose();
                    CoreApp.Current?.GmStorage.ReleaseSlot(tab.Slot);
                    _settings.ReleaseSlot(tab.Slot);
                    tab.Context.Operations.Release();
                    tab.CloseCompletion.TrySetResult();
                    _pendingTabCloses.Remove(tab.CloseCompletion.Task);
                }
            });
        }
        else
        {
            // Popup cleanup is already dispatched after the native callback.
            ForgetRuntimeDocuments(tab, detachLive: true);
            tab.Subscriptions.Dispose();
            tab.CloseCompletion.TrySetResult();
        }
    }

    private static async Task ExpireStartupLeaseAsync(TabModel tab, IDisposable lease)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), tab.Lifetime.Token); }
        catch (OperationCanceledException) { }
        finally { if (ReferenceEquals(Interlocked.CompareExchange(ref tab.StartupLease, null, lease), lease)) lease.Dispose(); }
    }

    private void OnRequestSwitchActiveTab(string targetId, bool logout)
    {
        var tab = _activeTab;
        if (tab == null) return;
        _ = RunViewOperationAsync(tab, async () =>
        {
            if (logout && tab.WebView.CoreWebView2 != null) await LogoutTabAsync(tab);
            if (!tab.Closed) await SwitchTabEntryCoreAsync(tab, targetId);
        });
    }

    private void OnPluginsStateChanged()
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (_closed) return;
            foreach (var tab in _tabs.ToArray())
            {
                if (tab.Closed || tab.WebView.CoreWebView2 == null) continue;
                try { await RunViewOperationAsync(tab, () => RegisterBootstrapAsync(tab)); }
                catch (Exception ex) { ShowStorageWarning("插件配置待应用：" + ex.Message); }
            }
        });
    }

    private void OnAutoUpdateBuiltInPluginsChanged(bool enabled)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            string message = JsonSerializer.Serialize(new { type = "jnd-plugin-auto-update-policy", enabled });
            foreach (var tab in _tabs.ToArray())
            {
                try { tab.WebView.CoreWebView2?.PostWebMessageAsJson(message); }
                catch (Exception ex) { DiagnosticLog.Write("component-policy", "策略同步失败：" + ex.Message, level: DiagnosticLevel.Error); }
            }
            if (enabled) CoreApp.Current?.BuiltInPluginUpdates.StartIfEnabled();
        });
    }

    private void OnGameViewportHandlesVisibleChanged(bool visible) => QueueViewportState();
    private void OnExperimentalGameViewportModeChanged(GameViewportMode mode) => QueueViewportState();
    private void OnExperimentalGameViewportScaleChanged(double scale) => QueueViewportState();
    private void OnExperimentalGameViewportScalePreviewed(double scale) => QueueViewportState(scale);
    private void OnExperimentalGameViewportScalePreviewCancelled() => QueueViewportState();

    private string BuildViewportState(ScriptInjector injector) => injector.BuildGameViewportModeScript(
        _settings.Current.GameViewportMode, _viewportPreview ?? _settings.Current.ExperimentalGameViewportScale,
        _settings.Current.GameViewportHandlesVisible, _viewportRevision);

    private void QueueViewportState(double? preview = null)
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(() => QueueViewportState(preview));
            return;
        }
        if (_closed || (preview != null && _settings.Current.GameViewportMode != GameViewportMode.Manual)) return;
        _viewportPreview = preview;
        _viewportRevision++;
        if (_viewportStateQueued) return;
        _viewportStateQueued = DispatcherQueue.TryEnqueue(FlushViewportStateAsync);
    }

    private async void FlushViewportStateAsync()
    {
        long applied = -1;
        try
        {
            while (!_closed && applied != _viewportRevision && CoreApp.Current?.Injector is { } injector)
            {
                applied = _viewportRevision;
                string script = BuildViewportState(injector);
                foreach (var tab in _tabs.Concat(_popupTabs.Values).ToArray())
                {
                    if (_closed || applied != _viewportRevision) break;
                    if (tab.Closed) continue;
                    var view = tab.WebView;
                    if (view.CoreWebView2 is { } core && IsGameUrl(core.Source))
                    {
                        try { await core.ExecuteScriptAsync(script); }
                        catch (Exception ex) { DiagnosticLog.Write("viewport-sync", ex.GetType().Name, level: DiagnosticLevel.Warning); }
                    }
                    foreach (var frame in tab.FrameUrls.Keys.ToArray())
                    {
                        if (_closed || tab.Closed || applied != _viewportRevision || view != tab.WebView) break;
                        if (!tab.Frames.IsCurrent(frame) || !tab.FrameUrls.TryGetValue(frame, out var url) || !IsGameUrl(url)) continue;
                        try { await frame.ExecuteScriptAsync(script); }
                        catch (Exception ex) { DiagnosticLog.Write("viewport-sync", ex.GetType().Name, level: DiagnosticLevel.Warning); }
                    }
                }
            }
        }
        finally { _viewportStateQueued = false; }
    }

    private void OnDefaultEntryChanged(string newEntryId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            var entry = EntriesManager.GetEntryById(newEntryId);
            ToolTipService.SetToolTip(MainTabView, $"新建标签页 (默认: {entry?.Label ?? "官服"})");
        });
    }

    private void OnAudioMuteDefaultChanged(bool mute)
    {
        // The default is read by CreateNewTab. Existing tabs own their mute state.
    }

    private void OnRequestLogoutAll()
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (_closed) return;
            foreach (var tab in _tabs.ToArray())
            {
                ClearTabIdentity(tab);
                if (tab.WebView.CoreWebView2 != null)
                {
                    try
                    {
                        await RunViewOperationAsync(tab, async () =>
                        {
                            await LogoutTabAsync(tab);
                            if (tab.Closed) return;
                            await RegisterBootstrapAsync(tab);
                            var entry = EntriesManager.GetEntryById(tab.EntryId);
                            if (!tab.Closed && entry != null) tab.WebView.CoreWebView2.Navigate(entry.EntryUrl);
                        });
                    }
                    catch { /* ignored */ }
                }
            }
        });
    }

    private async Task LogoutTabAsync(TabModel tab)
    {
        var view = tab.WebView.CoreWebView2;
        if (view == null || tab.Closed) return;
        tab.GmRequests.Dispose();
        tab.GmRequests = new GmRequestHost();
        CoreApp.Current?.GmStorage.DeleteValue(tab.Slot, "unified-login", "wegame.qq.session.v1");
        CoreApp.Current?.GmStorage.DeleteValue(tab.Slot, "unified-login", "unified.steam.pending.v1");
        try
        {
            if (CoreApp.Current?.GmStorage.LastPersistenceError is { } error) throw new IOException(error);
            await RegisterBootstrapAsync(tab);
            string cleanup = await view.ExecuteScriptAsync(AuthenticationCleanupPolicy.PrepareLogoutScript);
            string? officialToken = null;
            using (var result = JsonDocument.Parse(cleanup))
                if (result.RootElement.TryGetProperty("officialToken", out var token) && token.ValueKind == JsonValueKind.String) officialToken = token.GetString();
            if (tab.EntryId == "guanfu" && tab.ProviderId == null)
            {
                var complete = new TaskCompletionSource<bool>();
                void Completed(object? sender, CoreWebView2NavigationCompletedEventArgs e) => complete.TrySetResult(e.IsSuccess);
                view.NavigationCompleted += Completed;
                try
                {
                    string entry = EntriesManager.GetEntryById("guanfu")!.EntryUrl;
                    view.Navigate("https://cas.dobest.cn/cas/logout?url=" + Uri.EscapeDataString(entry) + "&localStorage=" + Uri.EscapeDataString(officialToken ?? ""));
                    await complete.Task.WaitAsync(TimeSpan.FromSeconds(20), tab.Lifetime.Token);
                }
                finally { view.NavigationCompleted -= Completed; }
            }
            var cookies = await view.CookieManager.GetCookiesAsync(null);
            foreach (var cookie in cookies)
            {
                if (AuthenticationCleanupPolicy.IsAuthenticationCookie(cookie.Domain, cookie.Name))
                    view.CookieManager.DeleteCookie(cookie);
            }
        }
        catch (Exception ex) { ShowStorageWarning("退出登录未完成，请在渠道登录页重试：" + ex.Message); }
    }

    private void MainTabView_TabDroppedOutside(TabView sender, TabViewTabDroppedOutsideEventArgs args)
    {
        if (args.Tab?.Tag is TabModel tab) _ = TransferTabAsync(tab);
    }

    private async Task TransferTabAsync(TabModel tab)
    {
        if (_closed || tab.Closed) return;
        SyncTabMute(tab);
        var snapshot = SnapshotTab(tab);
        CloseTab(tab, createReplacement: false);
        try
        {
            await tab.CloseCompletion.Task;
            if (_closed) return;
            var window = new MainWindow(_core, snapshot.EntryId, snapshot.Provider, snapshot.Slot, initialMuted: tab.Muted);
            await window.ShowPreparedAsync();
            if (!_closed && _tabs.Count == 0) RequestWindowClose();
        }
        catch (Exception ex)
        {
            if (!_closed) ShowStorageWarning("窗口转移未完成，可从最近关闭恢复账号：" + ex.Message);
        }
    }

    private void CreateNewTab(string entryId, string? providerId = null, string? account = null, int? restoreSlot = null)
        => _ = CreateNewTabAsync(entryId, providerId, account, restoreSlot);

    private async Task CreateNewTabAsync(string entryId, string? providerId = null, string? account = null, int? restoreSlot = null, bool? initialMuted = null)
    {
        if (_closed) return;
        int allocatedSlot = 0;
        TabModel? created = null;
        try
        {
            if (restoreSlot is > 0 && _settings.IsSlotLeased(restoreSlot.Value))
            {
                foreach (var window in LiveWindows.ToArray())
                {
                    var existing = window._tabs.FirstOrDefault(t => !t.Closed && t.Slot == restoreSlot.Value);
                    if (existing == null) continue;
                    window.MainTabView.SelectedItem = existing.TabItem;
                    window.Activate();
                    return;
                }
                ShowStorageWarning("此账号空间正在关闭，请稍后恢复。");
                return;
            }
            var savedSession = restoreSlot is > 0 ? _settings.FindSession(restoreSlot.Value) : null;
            account ??= savedSession?.Account;
            int slot = _settings.GetNextSlot(restoreSlot);
            allocatedSlot = slot;
            bool resumeAuthorization = false;
            if (account != null && CoreApp.Current?.Credentials.GetAuthorization(entryId, account) is { } authorization)
            {
                providerId = authorization.GetProperty("provider").GetString();
                CoreApp.Current.GmStorage.SetValue(slot, "unified-login", "wegame.qq.session.v1", authorization);
                resumeAuthorization = true;
            }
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
                DisplaySlot = _settings.LeaseDisplaySlot(slot, savedSession?.DisplaySlot ?? 0),
                HadAuthenticatedSession = savedSession?.HasConfirmedIdentity == true || !string.IsNullOrWhiteSpace(savedSession?.UserId),
                EntryId = entryId,
                SavedAccount = account,
                IdentityUid = savedSession?.UserId ?? string.Empty,
                PreviousUid = savedSession?.UserId,
                PreviousConfirmedAt = savedSession?.ConfirmedAt ?? 0,
                ConfirmedAt = savedSession?.ConfirmedAt ?? 0,
                Nick = savedSession?.Nick ?? string.Empty,
                CredentialLoginRequested = account != null && restoreSlot == null,
                ResumeAuthorizationRequested = resumeAuthorization,
                RecoveryPending = restoreSlot is > 0,
                RestoreRequested = restoreSlot is > 0,
                ProviderId = providerId,
                PendingLoginProvider = providerId,
                Muted = initialMuted ?? _settings.Current.MuteNew,
                TabItem = tabItem,
                WebView = webView
            };
            model.Context.SuppressExternalScripts(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.SuppressExternalScripts);
            created = model;

            tabItem.Tag = model;
            UpdateTabHeader(model);

            _tabs.Add(model);
            RefreshGlobalMute();
            PublishPages();
            SaveSession();
            // Active sessions are persisted separately; only a closed account enters recovery history.
            MainTabView.TabItems.Add(tabItem);
            WebViewContainer.Children.Add(webView);

            if (restoreSlot == null || _tabs.Count == 1 || _startupRestore.IsCompleted)
                MainTabView.SelectedItem = tabItem;

            await InitializeTabWebViewAsync(model, account);
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Compatibility)
            {
                var wait = System.Diagnostics.Stopwatch.StartNew();
                while (!_closed && !model.Closed && !model.Loaded && model.FailureMessage == null && wait.Elapsed < TimeSpan.FromSeconds(15))
                    await Task.Delay(100);
                if (!_closed && !model.Closed && !model.Loaded && model.FailureMessage == null)
                    ShowTabFailure(model, "此账号恢复超时", "已保留此页面，可以手动重试；继续恢复下一个账号。");
            }
        }
        catch (Exception ex)
        {
            if (created != null && _tabs.Contains(created)) ShowTabFailure(created, "标签页创建未完成，请重试", ex.Message);
            else if (allocatedSlot > 0) { _settings.ReleaseSlot(allocatedSlot); ShowStorageWarning("标签页创建失败，请重试。"); }
            try
            {
                DiagnosticLog.Write("tab", ex.ToString());
            }
            catch { }
        }
    }

    private void UpdateTabHeader(TabModel tab)
    {
        QueueHeroTabs();
        if (!_nativeTabHeadersEnabled) return;
        string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
        string displayNick = string.IsNullOrEmpty(tab.Nick) ? "未登录" : tab.Nick;
        if (tab.HeaderSlot != null)
        {
            tab.HeaderSlot.Text = tab.DisplaySlot.ToString();
            tab.HeaderChannel!.Text = chipLabel;
            tab.HeaderNick!.Text = displayNick;
            tab.HeaderNick.Foreground = string.IsNullOrEmpty(tab.Nick)
                ? (SolidColorBrush)Application.Current.Resources["HeroTextSecondary"]
                : (SolidColorBrush)Application.Current.Resources["HeroTextPrimary"];
            tab.HeaderSoundIcon!.Glyph = tab.Muted ? "\uE74F" : "\uE767";
            AutomationProperties.SetName(tab.HeaderChannelButton!, $"{chipLabel} 渠道菜单");
            AutomationProperties.SetName(tab.HeaderSoundButton!, tab.Muted ? "取消此标签静音" : "静音此标签");
            ToolTipService.SetToolTip(tab.HeaderSoundButton!, tab.Muted ? "取消静音" : "静音");
            ToolTipService.SetToolTip(tab.HeaderNick, displayNick);
            ToolTipService.SetToolTip(tab.TabItem, $"{tab.DisplaySlot} · {chipLabel} · {displayNick}\n（右键菜单或拖出可独立窗口双开）");
            AutomationProperties.SetName(tab.TabItem, $"{tab.DisplaySlot}，{chipLabel}，{displayNick}");
            return;
        }

        var headerGrid = new Grid { MinHeight = 34, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
        tab.TabItem.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var txtSlot = new TextBlock { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = (SolidColorBrush)Application.Current.Resources["HeroPrimary"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,6,0) };
        var chipButton = new Button { Style = Application.Current.Resources["HeroChipButtonStyle"] as Style, Padding = new Thickness(7,2,7,2), MinWidth = 54, MinHeight = 26, IsTabStop = true, VerticalAlignment = VerticalAlignment.Center };
        var chipContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var txtChannel = new TextBlock { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var chevron = new FontIcon { Glyph = "\uE70D", FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
        chipContent.Children.Add(txtChannel); chipContent.Children.Add(chevron); chipButton.Content = chipContent;
        var txtNick = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,4,0) };
        var soundIcon = new FontIcon { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        var sound = new Button { Content = soundIcon, Padding = new Thickness(2), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), Width = 26, MinHeight = 32, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(txtSlot,0); Grid.SetColumn(chipButton,1); Grid.SetColumn(txtNick,2); Grid.SetColumn(sound,3);
        headerGrid.Children.Add(txtSlot); headerGrid.Children.Add(chipButton); headerGrid.Children.Add(txtNick); headerGrid.Children.Add(sound);
        tab.HeaderSlot = txtSlot; tab.HeaderChannel = txtChannel; tab.HeaderNick = txtNick; tab.HeaderChannelChevron = chevron; tab.HeaderSoundIcon = soundIcon;
        tab.HeaderChannelButton = chipButton; tab.HeaderSoundButton = sound;
        AutomationProperties.SetName(chipButton, $"{chipLabel} 渠道菜单"); ToolTipService.SetToolTip(chipButton, "点击切换此标签的渠道服");
        chipButton.Click += (_, _) => GetTabChannelFlyout(tab).ShowAt(chipButton);
        sound.Click += (_, _) => ToggleTabMute(tab);
        var tabContextFlyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        var itemDualWin = new MenuFlyoutItem { Text = "在独立新窗口打开此账号 (另起双开)", Icon = new FontIcon { Glyph = "\uE78B" } };
        itemDualWin.Click += (_, _) =>
        {
            SyncTabMute(tab);
            var account = tab.ConfirmedGameIdentity && _settings.Current.Manager
                ? CoreApp.Current?.Credentials.ListSummaries(tab.EntryId, verifiedOnly: true)
                    .FirstOrDefault(x => x.Uid == tab.IdentityUid && x.Account == tab.SavedAccount)?.Account : null;
            var newWin = new MainWindow(_core, tab.EntryId, tab.ProviderId, initialMuted: tab.Muted, initialAccount: account);
            _ = newWin.ShowPreparedAsync();
        };
        tabContextFlyout.Items.Add(itemDualWin);
        var itemReload = new MenuFlyoutItem { Text = "重新加载此标签页", Icon = new FontIcon { Glyph = "\uE72C" } }; itemReload.Click += (_, _) => QueueTabReload(tab); tabContextFlyout.Items.Add(itemReload);
        var itemClose = new MenuFlyoutItem { Text = "关闭此标签页", Icon = new FontIcon { Glyph = "\uE711" } }; itemClose.Click += (_, _) => CloseTab(tab); tabContextFlyout.Items.Add(itemClose);
        tab.HeaderContextFlyout = tabContextFlyout; tab.TabItem.ContextFlyout = tabContextFlyout; tab.TabItem.Header = headerGrid;
        UpdateTabHeader(tab);
    }

    private MenuFlyout GetTabChannelFlyout(TabModel tab)
    {
        if (tab.HeaderChannelFlyout is { } existing) return existing;
        var chipFlyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        foreach (var entry in EntriesManager.Entries)
        {
            var item = new MenuFlyoutItem { Text = entry.Label, Tag = entry.Id }; item.Click += (_, _) => SwitchTabEntry(tab, entry.Id); chipFlyout.Items.Add(item);
        }
        chipFlyout.Items.Add(new MenuFlyoutSeparator());
        var subFlyout = new MenuFlyoutSubItem { Text = "快捷扫码登录..." };
        foreach (var p in EntriesManager.Providers) { var item = new MenuFlyoutItem { Text = p.Label, Tag = p.Id }; item.Click += (_, _) => SwitchTabProvider(tab, p.Id); subFlyout.Items.Add(item); }
        chipFlyout.Items.Add(subFlyout);
        var webFlyout = new MenuFlyoutSubItem { Text = "官方网页登录..." };
        foreach (var p in EntriesManager.WebProviders) { var item = new MenuFlyoutItem { Text = p.Label, Tag = p.Id }; item.Click += (_, _) => SwitchTabWebLogin(tab, p.Id); webFlyout.Items.Add(item); }
        chipFlyout.Items.Add(webFlyout);
        return tab.HeaderChannelFlyout = chipFlyout;
    }

    private void QueueTabReload(TabModel tab)
    {
        if (tab.Closed) return;
        _ = ReloadTabAsync(tab);
    }

    private async Task ReloadTabAsync(TabModel tab)
    {
        if (tab.NeedsWebViewRecreation)
        {
            if (tab.Recovery.InProgress) return;
            try { await RecoverTabControllerAsync(tab); }
            catch (Exception error) { ShowTabFailure(tab, "浏览器恢复失败", error.GetBaseException().Message); }
            return;
        }
        await RunViewOperationAsync(tab, async () =>
        {
            await CloseTabPagesAsync(tab);
            if (!tab.Closed && !tab.NeedsWebViewRecreation) tab.WebView.CoreWebView2?.Reload();
        });
    }

    private void SwitchTabEntry(TabModel tab, string entryId) => _ = RunViewOperationAsync(tab, () => SwitchTabEntryCoreAsync(tab, entryId));

    private async Task SwitchTabEntryCoreAsync(TabModel tab, string entryId)
    {
        await CloseTabPagesAsync(tab);
        if (tab.Closed) return;
        tab.EntryId = entryId;
        ClearTabIdentity(tab, clearSavedAccount: true);
        tab.ProviderId = null;
        tab.PendingLoginProvider = null;
        SaveSession();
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
                if (tab.Closed) return;
                NavigateEntry(tab, tab.WebView.CoreWebView2, entry.EntryUrl);
            }
            catch (Exception ex) { ShowTabFailure(tab, "切换渠道失败", ex.Message); }
        }
    }

    private void SwitchTabProvider(TabModel tab, string providerId) => _ = RunViewOperationAsync(tab, () => SwitchTabProviderCoreAsync(tab, providerId));

    private async Task SwitchTabProviderCoreAsync(TabModel tab, string providerId)
    {
        await CloseTabPagesAsync(tab);
        if (tab.Closed) return;
        var prov = EntriesManager.GetProviderById(providerId);
        if (prov != null)
        {
            tab.ProviderId = providerId;
            tab.EntryId = "guanfu";
            ClearTabIdentity(tab, clearSavedAccount: true);
            SaveSession();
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
                    if (tab.Closed || !string.Equals(tab.ProviderId, providerId, StringComparison.OrdinalIgnoreCase)) return;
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

    private void SwitchTabWebLogin(TabModel tab, string providerId) => _ = RunViewOperationAsync(tab, () => SwitchTabWebLoginCoreAsync(tab, providerId));

    private async Task SwitchTabWebLoginCoreAsync(TabModel tab, string providerId)
    {
        await CloseTabPagesAsync(tab);
        if (tab.Closed) return;
        var prov = EntriesManager.GetProviderById(providerId);
        if (prov != null)
        {
            tab.ProviderId = providerId;
            tab.EntryId = "guanfu";
            ClearTabIdentity(tab, clearSavedAccount: true);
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
                    if (tab.Closed) return;
                    tab.PendingLoginProvider = "web:" + providerId;
                    tab.LoginBridgeReady = false;
                    tab.WebView.CoreWebView2.Navigate("https://web.sanguosha.com/login/x/index");
                }
                catch (Exception ex) { ShowTabFailure(tab, "启动网页登录失败", ex.Message); }
            }
        }
    }

    private async Task InitializeTabWebViewAsync(TabModel tab, string? account = null)
        => await RunViewOperationAsync(tab, () => InitializeTabWebViewCoreAsync(tab, account));

    private async Task InitializeTabWebViewCoreAsync(TabModel tab, string? account = null)
    {
        if (tab.Initialized || tab.ControllerClosed) return;
        var targetView = tab.WebView;
        try
        {
            var lease = await TabWorkScheduler.Startup.EnterAsync(() => _activeTab == tab, tab.Lifetime.Token);
            if (tab.Closed || tab.WebView != targetView) { lease.Dispose(); return; }
            Interlocked.Exchange(ref tab.StartupLease, lease)?.Dispose();
            _ = ExpireStartupLeaseAsync(tab, lease);
            // One browser environment with an isolated persistent profile per account.
            // This shares Chromium's base processes without sharing cookies or storage.
            var profilePolicy = WebViewEnvironmentManager.Shared.Profiles;
            bool transitioned = profilePolicy.HasLegacyData(tab.Slot);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            DiagnosticLog.Write("tab-initialize", $"slot={tab.Slot}; stage=profile; restore={tab.RestoreRequested}");
            var initialization = WebViewEnvironmentManager.Shared.InitializeAsync(targetView, tab.Slot);
            try { await initialization.WaitAsync(TimeSpan.FromSeconds(20), tab.Lifetime.Token); }
            catch (TimeoutException)
            {
                DiagnosticLog.Write("tab-timeout", $"slot={tab.Slot}; stage=profile; elapsedMs={clock.ElapsedMilliseconds}", level: DiagnosticLevel.Warning);
                _ = ObserveLateInitializationAsync(initialization);
                throw new TimeoutException("账号浏览器准备超时，原账号资料已保留。请在此标签重试或导出诊断。");
            }
            catch (OperationCanceledException) { _ = ObserveLateInitializationAsync(initialization); throw; }
            if (tab.Closed || tab.WebView != targetView) return;
            var env = targetView.CoreWebView2.Environment;
            tab.BrowserEnvironment = env;
            if (tab.Closed || tab.WebView != targetView) return;

            var coreWv = tab.WebView.CoreWebView2;
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
            {
                var fixture = ReleaseStartupFixture.Attach(coreWv);
                tab.Subscriptions.Add(fixture.Dispose);
            }
            if (transitioned && profilePolicy.TryAcknowledgeLegacyTransition(tab.Slot))
                ShowStorageWarning("已启用独立账号 Profile。旧容器已保留，部分渠道需要重新登录；已保存的账号和密码仍可使用。");
            coreWv.Settings.IsStatusBarEnabled = false;
            coreWv.Settings.AreDevToolsEnabled = CoreApp.Current?.DebugMode == true;
            coreWv.IsMuted = tab.Muted;
            Windows.Foundation.TypedEventHandler<CoreWebView2, object> mutedChanged = (_, _) =>
            {
                if (tab.Closed || tab.WebView != targetView) return;
                SyncTabMute(tab);
                SyncChildMute(tab);
                RefreshGlobalMute();
            };
            coreWv.IsMutedChanged += mutedChanged;
            tab.Subscriptions.Add(() => coreWv.IsMutedChanged -= mutedChanged);

            // 监听网页硬件与系统权限请求：默认全部阻止，根据设置动态裁决
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2PermissionRequestedEventArgs> permissionRequested = (s, e) =>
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
                string permission = e.PermissionKind switch { CoreWebView2PermissionKind.Camera => "摄像头", CoreWebView2PermissionKind.Microphone => "麦克风",
                    CoreWebView2PermissionKind.Geolocation => "位置", CoreWebView2PermissionKind.Notifications => "系统通知", CoreWebView2PermissionKind.ClipboardRead => "剪贴板", _ => "其他系统能力" };
                DiagnosticLog.Write("permission", $"{tab.DisplaySlot} · 请求{permission}：已按隐私设置{(allow ? "允许" : "拒绝")}。可在隐私与权限中调整。");
            };
            coreWv.PermissionRequested += permissionRequested;
            tab.Subscriptions.Add(() => coreWv.PermissionRequested -= permissionRequested);

            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2ProcessFailedEventArgs> processFailed = (s, e) =>
            {
                _processFailures++;
                var kind = e.ProcessFailedKind;
                string details = $"slot={tab.Slot}; kind={kind}; runtime={env.BrowserVersionString}";
                try
                {
                    using var process = System.Diagnostics.Process.GetCurrentProcess();
                    details += $"; client={_settings.ClientVersion}; components={string.Join(",", tab.ComponentSnapshots.Values.Select(v => v.RuntimeVersion + "/" + v.DaxiaochaoVersion).Distinct())}; private={process.PrivateMemorySize64}; working={process.WorkingSet64}";
                }
                catch (System.ComponentModel.Win32Exception) { }
                try { details += $"; reason={e.Reason}; exit={e.ExitCode}"; }
                catch (NotImplementedException) { /* Older WebView2 runtimes omit optional failure details. */ }
                catch (System.Runtime.InteropServices.COMException) { }
                DiagnosticLog.Write("webview-failure", details);
                DispatcherQueue.TryEnqueue(async () =>
                {
                    if (tab.Closed || tab.WebView != targetView) return;
                    var failureAction = TabRecoveryPolicy.Classify(kind.ToString());
                    if (failureAction == PageFailureAction.Wait)
                    {
                        if (!tab.UnresponsiveWarningShown)
                        {
                            tab.UnresponsiveWarningShown = true;
                            ShowStorageWarning("游戏页面暂未响应，已保留现场。可继续等待；如长时间未恢复，请从该标签的右键菜单手动重新加载。");
                        }
                        return;
                    }
                    if (failureAction == PageFailureAction.ObserveGpu)
                    {
                        if (WebViewEnvironmentManager.Shared.ObserveGpuFailure(env))
                            ShowStorageWarning("检测到 GPU 进程异常，已保留当前页面。浏览器退出后将尝试使用软件渲染恢复。");
                        return;
                    }
                    bool recreate = failureAction == PageFailureAction.Recreate;
                    if (!recreate && failureAction != PageFailureAction.Reload) return;
                    tab.BrowserExitDetected |= recreate;
                    tab.NeedsWebViewRecreation |= recreate;
                    if (tab.Recovery.InProgress) return;
                    if (!tab.Recovery.TryBegin(DateTimeOffset.UtcNow, out var delay))
                    {
                        ShowTabFailure(tab, "页面连续恢复失败，请手动重试", details);
                        return;
                    }
                    try
                    {
                        tab.LoginBridgeReady = false;
                        tab.LoginHandshakeGeneration++;
                        tab.LoginRequest++;
                        tab.LoginStartedFor = 0;
                        tab.GmRequests.AbortAll();
                        await Task.Delay(delay, tab.Lifetime.Token);
                        if (tab.Closed || tab.WebView != targetView) return;
                        _recoveries++;
                        if (_activeTab == tab) ShowLoadingOverlay(EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId), "正在恢复当前页面…");
                        if (!tab.NeedsWebViewRecreation)
                        {
                            try { await WaitForRecoveryAsync(tab, reload: true); }
                            catch (Exception) when (tab.NeedsWebViewRecreation) { }
                        }
                        if (tab.NeedsWebViewRecreation && !tab.Closed)
                        {
                            await RecoverTabControllerAsync(tab);
                            await WaitForRecoveryAsync(tab, reload: false);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { ShowTabFailure(tab, "页面恢复失败", ex.Message); }
                    finally { tab.Recovery.Complete(); }
                });
            };
            coreWv.ProcessFailed += processFailed;
            tab.Subscriptions.Add(() => coreWv.ProcessFailed -= processFailed);

            // 监听网页标题变化，实时同步至程序标题栏
            Windows.Foundation.TypedEventHandler<CoreWebView2, object> documentTitleChanged = (s, e) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_activeTab == tab)
                    {
                        UpdateWindowTitle(tab);
                    }
                });
            };
            coreWv.DocumentTitleChanged += documentTitleChanged;
            tab.Subscriptions.Add(() => coreWv.DocumentTitleChanged -= documentTitleChanged);

            // 注入脚本桥 (Greasemonkey GM_* shim + unified-login + 自适应缩放)
            // 注入极速轻量首屏引导脚本 (~350KB，彻底剥离7.36MB运行时以实现毫秒级极速渲染)
            await RegisterBootstrapAsync(tab);

            if (tab.Closed || tab.WebView != targetView) return;

            // 监听前端 WebMessage 通信
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2WebMessageReceivedEventArgs> webMessageReceived = (s, e) => { if (!tab.Closed && tab.WebView == targetView) HandleWebMessage(tab, e.WebMessageAsJson, e.Source); };
            coreWv.WebMessageReceived += webMessageReceived;
            tab.Subscriptions.Add(() => coreWv.WebMessageReceived -= webMessageReceived);

            // Electron 的 preload 会在每个命中的游戏 frame 内注入组件。WebView2 的
            // CoreWebView2.ExecuteScriptAsync 只作用于顶层文档，因此必须单独接管 iframe。
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2FrameCreatedEventArgs> frameCreated = (s, e) => { if (!tab.Closed && tab.WebView == targetView) AttachFrame(tab, e.Frame); };
            coreWv.FrameCreated += frameCreated;
            tab.Subscriptions.Add(() => coreWv.FrameCreated -= frameCreated);

            // 静态资源跨槽位共享缓存 (CDN .sgs / .atlas / .wasm / .png 拦截)
            foreach (string pattern in BrowserRequestFilters.StaticAssets)
                coreWv.AddWebResourceRequestedFilter(pattern, CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            foreach (string pattern in BrowserRequestFilters.StartupAds)
                coreWv.AddWebResourceRequestedFilter(pattern, CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2WebResourceRequestedEventArgs> webResourceRequested = async (s, e) =>
            {
                if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic) return;
                if (tab.Closed || tab.WebView != targetView) return;
                string? requestReferrer = null;
                try { requestReferrer = e.Request.Headers.GetHeader("Referer"); } catch { }
                if (GameAdBlockPolicy.ShouldBlock(e.Request.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), requestReferrer))
                {
                    if (tab.ResourceFailureCount++ < 12)
                        DiagnosticLog.Write("channel-filter", $"entry={tab.EntryId}; slot={tab.DisplaySlot}; type={e.ResourceContext}; reason=startup-ad");
                    e.Response = env.CreateWebResourceResponse(null, 204, "No Content", "Cache-Control: no-store");
                    return;
                }
                if (e.Request.Method.Equals("GET", StringComparison.OrdinalIgnoreCase) &&
                    IsShareableAssetContext(e.ResourceContext) &&
                    IsPublicAssetRequest(e.Request) &&
                    Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri))
                {
                    if (SharedAssetCache.IsSharedAsset(uri))
                    {
                        using var deferral = e.GetDeferral();
                        var requestStamp = tab.Context.Capture();
                        try
                        {
                            var asset = await CoreApp.Current!.SharedAssets.OpenCachedAsync(uri, tab.Document.Token);
                            if (asset != null && tab.Context.IsCurrent(requestStamp) && tab.WebView == targetView)
                            {
                                string headers = $"Content-Type: {asset.ContentType}\r\nCache-Control: no-store";
                                if (asset.AccessControlAllowOrigin != null) headers += "\r\nAccess-Control-Allow-Origin: " + asset.AccessControlAllowOrigin;
                                var stream = tab.AssetStreams.TryTrack(asset.Content, maximumOpenStreams: 128);
                                if (stream == null) return;
                                try { e.Response = env.CreateWebResourceResponse(stream.AsRandomAccessStream(), 200, "OK", headers); }
                                catch { stream.Dispose(); throw; }
                            }
                            else asset?.Content.Dispose();
                        }
                        catch (Exception ex)
                        {
                            // Leave Response unset so Chromium can fetch the original resource.
                            System.Diagnostics.Debug.WriteLine($"[SharedAssets] {ex.Message}");
                        }
                    }
                }
            };
            coreWv.WebResourceRequested += webResourceRequested;
            tab.Subscriptions.Add(() => coreWv.WebResourceRequested -= webResourceRequested);

            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2WebResourceResponseReceivedEventArgs> webResourceResponseReceived = async (_, responseEvent) =>
            {
                if (tab.Closed || tab.WebView != targetView || !Uri.TryCreate(responseEvent.Request.Uri, UriKind.Absolute, out var responseUri)) return;
                int status = responseEvent.Response.StatusCode;
                if (status >= 400 && (responseUri.Scheme is "http" or "https") && tab.ResourceFailureCount++ < 12)
                    DiagnosticLog.Write("channel-response", $"entry={tab.EntryId}; slot={tab.DisplaySlot}; host={responseUri.IdnHost}; method={responseEvent.Request.Method}; status={status}", level: DiagnosticLevel.Warning);
                if (responseEvent.Request.Method != "GET" || !SharedAssetCache.IsSharedAsset(responseUri)) return;
                try
                {
                    if (!IsPublicAssetRequest(responseEvent.Request)) return;
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var header in responseEvent.Response.Headers) headers[header.Key] = header.Value;
                    await CoreApp.Current!.SharedAssets.ObserveResponseAsync(responseUri, responseEvent.Response.StatusCode, headers,
                        async () => (await responseEvent.Response.GetContentAsync())?.AsStreamForRead(), tab.Document.Token);
                }
                catch (Exception ex) { DiagnosticLog.Write("asset-observe", ex.GetType().Name); }
            };
            coreWv.WebResourceResponseReceived += webResourceResponseReceived;
            tab.Subscriptions.Add(() => coreWv.WebResourceResponseReceived -= webResourceResponseReceived);

            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationStartingEventArgs> navigationStarting = (s, e) =>
            {
                if (tab.Closed || tab.WebView != targetView) { e.Cancel = true; return; }
                if (GameAdBlockPolicy.ShouldBlock(e.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), coreWv.Source)) { e.Cancel = true; return; }
                if (TryHandleAppNavigation(tab, e.Uri)) { e.Cancel = true; return; }
                bool isRetryNavigation = tab.PendingEntryNavigation != null &&
                    string.Equals(tab.PendingEntryNavigation, e.Uri, StringComparison.Ordinal);
                if (!isRetryNavigation) tab.NetworkRetryAttempts = 0;
                tab.RetryableEntryNavigation = !e.IsRedirected && isRetryNavigation ? e.Uri : null;
                tab.PendingEntryNavigation = null;
                bool restartLoginAfterNavigation = tab.CompletedQrRequest != tab.LoginRequest && tab.LoginStartedFor > 0 &&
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
                        if (_activeTab == tab) SetLoginOverlayVisibility(QrLoginOverlay, false);
                    }

                    // 1. 安全沙箱：阻断非标准网页外部协议 (cmd:, ms-settings: 等)
                    if (scheme != "http" && scheme != "https" && scheme != "about" && scheme != "data" && scheme != "blob")
                    {
                        e.Cancel = true;
                        System.Diagnostics.Debug.WriteLine($"[Security] Blocked external scheme: {scheme}");

                        return;
                    }
                }

                tab.GmRequests.AbortAll();
                tab.AssetStreams.Clear();
                tab.AppliedDocuments.Clear();
                tab.ComponentSnapshots.Clear();
                tab.Document.Cancel();
                tab.Document.Dispose();
                tab.Document = new CancellationTokenSource();
                tab.Context.BeginDocument();
                tab.CustomTokens.Clear();
                tab.PendingScriptWindowCloses.Clear();
                tab.FailureMessage = tab.FailureDetail = null;
                tab.StartupAds.BeginDocument(e.Uri, DateTimeOffset.UtcNow, topLevel: true);
                // Only a real navigation invalidates the document; cancelled app
                // actions (minimize, etc.) keep the game and its bridges alive.
                tab.LoginBridgeReady = false;
                ForgetRuntimeDocuments(tab);
                tab.NavigationId = e.NavigationId;
                tab.ResourceFailureCount = 0;
                tab.NavigationSucceeded = null;
                tab.RecoveryAddress = IsGameUrl(e.Uri) ? e.Uri : null;
                tab.NavigationStartedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                tab.LoggedQrStage = null; tab.QrImageReported = false;
                DiagnosticLog.Write("navigation-start", $"{tab.DisplaySlot} · 正在连接渠道并加载页面。");
                tab.Loaded = false;
                PluginWorkspace.Current.Reset(PageId(tab));
                foreach (var host in tab.CustomRequests.Values) host.AbortAll();
                tab.CustomMenus.Clear();
                foreach (var key in tab.CustomVersions.Keys.Where(k => !tab.RegisteredCustomKeys.Contains(k)).ToArray()) tab.CustomVersions.Remove(key);
                _ = WatchNavigationAsync(tab, e.NavigationId, tab.Document.Token);
                tab.UnresponsiveWarningShown = false;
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
            coreWv.NavigationStarting += navigationStarting;
            tab.Subscriptions.Add(() => coreWv.NavigationStarting -= navigationStarting);

            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NewWindowRequestedEventArgs> newWindowRequested = (s, e) =>
            {
                e.Handled = true;
                if (GameAdBlockPolicy.ShouldBlock(e.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), coreWv.Source)) return;
                if (TryHandleAppNavigation(tab, e.Uri)) return;
                if (System.Text.RegularExpressions.Regex.IsMatch(e.Uri, @"\.(?:user|meta)\.js(?:[?#]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return;
                _popups.Request(e, tab, coreWv, popup => ConfigurePopupAsync(tab, popup), tab.Lifetime.Token);
            };
            coreWv.NewWindowRequested += newWindowRequested;
            tab.Subscriptions.Add(() => coreWv.NewWindowRequested -= newWindowRequested);

            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2DOMContentLoadedEventArgs> dOMContentLoaded = async (s, e) =>
            {
                if (tab.Closed || tab.WebView != targetView || e.NavigationId != tab.NavigationId) return;
                Interlocked.Exchange(ref tab.StartupLease, null)?.Dispose();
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
            coreWv.DOMContentLoaded += dOMContentLoaded;
            tab.Subscriptions.Add(() => coreWv.DOMContentLoaded -= dOMContentLoaded);

            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationCompletedEventArgs> navigationCompleted = (s, e) =>
            {
                if (tab.Closed || tab.WebView != targetView || e.NavigationId != tab.NavigationId) return;
                Interlocked.Exchange(ref tab.StartupLease, null)?.Dispose();
                DiagnosticLog.Write("navigation-completed", $"entry={tab.EntryId}; slot={tab.Slot}; elapsedMs={System.Diagnostics.Stopwatch.GetElapsedTime(tab.NavigationStartedAt).TotalMilliseconds:0}; success={e.IsSuccess}; error={e.WebErrorStatus}", level: e.IsSuccess ? DiagnosticLevel.Success : DiagnosticLevel.Warning);
                if (e.IsSuccess)
                {
                    CoreApp.Current?.NetworkResilience.ObserveSuccess(coreWv.Source);
                }
                else if (IsTransientNavigationError(e.WebErrorStatus))
                {
                    CoreApp.Current?.NetworkResilience.ObserveFailure(coreWv.Source, e.WebErrorStatus.ToString());
                    if (_settings.Current.WeakNetworkAutoModeEnabled &&
                        CoreApp.Current?.NetworkResilience.ShouldRetry("GET") == true && tab.NetworkRetryAttempts < 2 &&
                        tab.RetryableEntryNavigation is { } retryAddress)
                    {
                        int retry = ++tab.NetworkRetryAttempts;
                        if (ReferenceEquals(_activeTab, tab)) TxtLoadingStage.Text = "网络响应不稳定，正在自动重试...";
                        _ = RetryNavigationAfterNetworkFailureAsync(tab, targetView, e.NavigationId, retryAddress,
                            NetworkResilienceController.RetryDelay(retry), tab.Document.Token);
                        return;
                    }
                }
                UpdateNavButtons();
                tab.Loaded = e.IsSuccess;
                tab.NavigationSucceeded = e.IsSuccess;
                if (e.IsSuccess && tab.RecoveryPending && Uri.TryCreate(coreWv.Source, UriKind.Absolute, out var recoveredUri) && EntriesManager.MatchesEntry(tab.EntryId, recoveredUri))
                {
                    _settings.ForgetClosedTab(tab.Slot);
                    tab.RecoveryPending = false;
                }
                if (_startupMilliseconds == 0 && e.IsSuccess) _startupMilliseconds = _startup.ElapsedMilliseconds;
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
                            var stamp = tab.Context.Capture();
                            try { await Task.Delay(180, tab.Document.Token); } catch (OperationCanceledException) { return; }
                            if (_activeTab == tab && tab.Context.IsCurrent(stamp))
                            {
                                FadeOutLoadingOverlay();
                            }
                        });

                    }
                    else
                    {
                        ShowTabFailure(tab, "网络连接异常", e.WebErrorStatus.ToString());
                        if (!string.IsNullOrEmpty(tab.PendingLoginProvider)) ShowQrError(tab, "NETWORK_ERROR");
                    }
                }
            };
            coreWv.NavigationCompleted += navigationCompleted;
            tab.Subscriptions.Add(() => coreWv.NavigationCompleted -= navigationCompleted);

            var entry = EntriesManager.GetEntryById(tab.EntryId) ?? EntriesManager.Entries[0];
            if (tab.RecoveryAddress is { } address) coreWv.Navigate(address);
            else NavigateEntry(tab, coreWv, entry.EntryUrl);

            tab.Initialized = true;
            ApplyResourcePolicy(tab);
            DiagnosticLog.Write("webview-ready", $"slot={tab.Slot}; runtime={env.BrowserVersionString}; gpuRequested={WebViewEnvironmentManager.Shared.HardwareAccelerationEnabled}");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref tab.StartupLease, null)?.Dispose();
            if (tab.Closed || tab.WebView != targetView) return;
            tab.NeedsWebViewRecreation = true;
            ShowTabFailure(tab, "WebView2 初始化失败", ex.Message);
            try
            {
                DiagnosticLog.Write("tab", ex.ToString());
            }
            catch { }
        }
    }

    private static async Task ObserveLateInitializationAsync(Task initialization)
    {
        try { await initialization; }
        catch (Exception ex) { DiagnosticLog.Write("tab-initialize-retired", ex.GetType().Name); }
    }

    private static void NavigateEntry(TabModel tab, CoreWebView2 core, string address, int retryCount = 0)
    {
        tab.NetworkRetryAttempts = retryCount;
        tab.PendingEntryNavigation = address;
        try { core.Navigate(address); }
        catch { tab.PendingEntryNavigation = null; throw; }
    }

    private async Task RetryNavigationAfterNetworkFailureAsync(TabModel tab, WebView2 view, ulong navigationId,
        string address, TimeSpan delay, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(delay, cancellation);
            if (_closed || tab.Closed || view != tab.WebView || tab.NavigationId != navigationId || tab.NeedsWebViewRecreation) return;
            if (_settings.Current.WeakNetworkAutoModeEnabled && CoreApp.Current?.NetworkResilience.ShouldRetry("GET") == true &&
                view.CoreWebView2 is { } core)
            {
                NavigateEntry(tab, core, address, tab.NetworkRetryAttempts);
                return;
            }
            ShowTabFailure(tab, "网络连接异常", "自动重试已停止；可继续等待或手动重试。");
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!_closed && !tab.Closed && tab.WebView == view)
                ShowTabFailure(tab, "网络重试失败", error.GetBaseException().Message);
        }
    }

    private async Task RegisterBootstrapAsync(TabModel tab)
    {
        var webView = tab.WebView.CoreWebView2;
        if (webView == null) return;
        int version = ++tab.BootstrapRegistrationVersion;
        var prepared = await Task.Run(() =>
        {
            var plugins = tab.Context.ExternalScriptsSuppressed ? Array.Empty<Jinnangdai.Common.Models.PluginMeta>() : CoreApp.Current!.Plugins.GetStartupRecords().Values.ToArray();
            string code = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.BuiltInScriptsEnabled ? CoreApp.Current!.Injector.BuildBootstrapScript(tab.Slot, tab.EntryId, null, tab.ProviderId) : "void 0;";
            return (Plugins: plugins, Code: code, Custom: CustomPluginScript.BuildCode(plugins));
        });
        if (tab.Closed || tab.WebView.CoreWebView2 != webView || version != tab.BootstrapRegistrationVersion) return;
        foreach (var plugin in prepared.Plugins) tab.CustomVersions[plugin.Id + "@" + plugin.Version + "@" + plugin.UpdatedAt] = plugin;
        foreach (var plugin in prepared.Plugins.Where(CustomPluginCompatibilityPolicy.NeedsIdentityPollCoalescing))
            DiagnosticLog.Write("plugin-compatibility", $"slot={tab.Slot}; plugin={plugin.Id}; version={plugin.Version}; identity-poll-coalescing");
        tab.RegisteredCustomKeys = prepared.Plugins.Select(plugin => plugin.Id + "@" + plugin.Version + "@" + plugin.UpdatedAt).ToHashSet();
        tab.ScriptPlugins = prepared.Plugins.ToList();
        await RefreshStorageRegistrationAsync(tab);
        if (tab.Closed || tab.WebView.CoreWebView2 != webView || version != tab.BootstrapRegistrationVersion) return;
        string script = prepared.Code;
        string newId = await webView.AddScriptToExecuteOnDocumentCreatedAsync(script);
        string customId;
        try { customId = await webView.AddScriptToExecuteOnDocumentCreatedAsync(prepared.Custom); }
        catch { webView.RemoveScriptToExecuteOnDocumentCreated(newId); throw; }
        if (tab.Closed || tab.WebView.CoreWebView2 != webView || version != tab.BootstrapRegistrationVersion || (tab.Parent == null && !_tabs.Contains(tab)))
        {
            webView.RemoveScriptToExecuteOnDocumentCreated(newId);
            webView.RemoveScriptToExecuteOnDocumentCreated(customId);
            return;
        }
        string? oldId = tab.ScriptId;
        tab.ScriptId = newId;
        string? oldCustom = tab.CustomScriptId;
        tab.CustomScriptId = customId;
        if (!string.IsNullOrEmpty(oldId)) webView.RemoveScriptToExecuteOnDocumentCreated(oldId);
        if (!string.IsNullOrEmpty(oldCustom)) webView.RemoveScriptToExecuteOnDocumentCreated(oldCustom);
    }

    private static async Task WaitForRecoveryAsync(TabModel tab, bool reload)
    {
        if (tab.Closed) return;
        if (!reload && (tab.NeedsWebViewRecreation || !tab.Initialized || tab.NavigationSucceeded == false))
            throw new IOException(tab.FailureDetail ?? "恢复页面加载失败，请手动重试。");
        if (!reload && tab.Loaded) return;
        var core = tab.WebView.CoreWebView2;
        if (core == null) throw new IOException("浏览器控制器不可用，请手动重试。");
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var previousNavigation = tab.NavigationId;
        void DomReady(object? sender, CoreWebView2DOMContentLoadedEventArgs args)
        { if (args.NavigationId == tab.NavigationId && (!reload || args.NavigationId != previousNavigation)) ready.TrySetResult(true); }
        void Complete(object? sender, CoreWebView2NavigationCompletedEventArgs args)
        { if (args.NavigationId == tab.NavigationId && (!reload || args.NavigationId != previousNavigation)) ready.TrySetResult(args.IsSuccess); }
        void ProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
        {
            if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                tab.BrowserExitDetected = true;
                tab.NeedsWebViewRecreation = true;
                ready.TrySetResult(false);
            }
        }
        core.DOMContentLoaded += DomReady;
        core.NavigationCompleted += Complete;
        core.ProcessFailed += ProcessFailed;
        try
        {
            if (reload) core.Reload();
            if (!await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), tab.Lifetime.Token))
                throw new IOException("恢复页面加载失败，请手动重试。");
        }
        finally
        {
            try { core.DOMContentLoaded -= DomReady; core.NavigationCompleted -= Complete; core.ProcessFailed -= ProcessFailed; } catch { }
        }
    }

    private async Task RecoverTabControllerAsync(TabModel tab)
    {
        if (tab.BrowserExitDetected && tab.BrowserEnvironment is { } environment)
            await WebViewEnvironmentManager.Shared.RecoverAfterBrowserExitAsync(environment);
        await RunViewOperationAsync(tab, () => tab.NeedsWebViewRecreation ? RecreateTabWebViewAsync(tab) : Task.CompletedTask);
    }

    private async Task RecreateTabWebViewAsync(TabModel tab)
    {
        if (tab.Closed || tab.Recreating) return;
        tab.Recreating = true;
        try
        {
        DiscardCredentialCandidate(RootTab(tab) ?? tab);
        tab.Context.ReplaceView();
        await _popups.CloseOwnedAsync(tab);
        if (tab.Closed) return;
        tab.CustomTokens.Clear();
        Interlocked.Exchange(ref tab.StartupLease, null)?.Dispose();
        tab.Document.Cancel();
        tab.Document.Dispose();
        tab.GmRequests.AbortAll();
        tab.Document = new CancellationTokenSource();
        ForgetRuntimeDocuments(tab, detachLive: true);
        tab.FrameUrls.Clear();
        tab.FrameNavigationIds.Clear();
        tab.AppliedDocuments.Clear();
        tab.ComponentSnapshots.Clear();
        tab.Subscriptions.Dispose();
        tab.Subscriptions = new EventSubscriptions();
        var previous = tab.WebView;
        tab.MemoryPolicyCancellation?.Cancel();
        tab.MemoryPolicyCancellation = null;
        tab.BrowserEnvironment = null;
        WebViewContainer.Children.Remove(previous);
        // This method is entered via the dispatcher, outside native event callbacks.
        try { if (!tab.ControllerClosed) { tab.ControllerClosed = true; previous.Close(); } } catch { }
        tab.AssetStreams.Clear();
        tab.WebView = new WebView2
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = _activeTab == tab ? Visibility.Visible : Visibility.Collapsed,
            Opacity = 0, DefaultBackgroundColor = ColorHelper.FromArgb(255, 18, 18, 20)
        };
        tab.ControllerClosed = false;
        tab.StorageRegistration = Task.CompletedTask;
        tab.ScriptId = null;
        tab.CustomScriptId = null;
        tab.StorageScriptId = null;
        tab.Initialized = false;
        tab.Loaded = false;
        tab.NavigationSucceeded = null;
        tab.AppliedLowMemory = null;
        tab.NeedsWebViewRecreation = false;
        tab.BrowserExitDetected = false;
        bool restoreAuthorization = tab.RecoveryAddress != null && tab.EntryId == "guanfu" && tab.ProviderId != null &&
            CoreApp.Current?.GmStorage.GetAll(tab.Slot, "unified-login").ContainsKey("wegame.qq.session.v1") == true;
        tab.ResumeAuthorizationRequested = restoreAuthorization;
        tab.PendingLoginProvider = restoreAuthorization || (!tab.HadAuthenticatedSession && tab.RecoveryAddress == null) ? tab.ProviderId : null;
        if (restoreAuthorization) tab.RecoveryAddress = null;
        WebViewContainer.Children.Add(tab.WebView);
        await InitializeTabWebViewCoreAsync(tab);
        }
        finally { tab.Recreating = false; }
    }

    private void ShowTabFailure(TabModel tab, string message, string detail)
    {
        if (_closed || tab.Closed || !_tabs.Contains(tab)) return;
        tab.FailureMessage = message;
        tab.FailureDetail = detail;
        tab.Loaded = false;
        DiagnosticLog.Write("tab-failure", message + ": " + detail);
        System.Diagnostics.Debug.WriteLine($"[WebView] {message}: {detail}");
        if (_activeTab != tab) return;
        ShowLoadingOverlay(EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId), $"{message}: {detail}");
        LoadingRing.IsActive = false;
        BtnLoadingRetry.Visibility = Visibility.Visible;
        BtnSafeRetry.Visibility = Visibility.Visible;
        BtnFailureDiagnostics.Visibility = Visibility.Visible;
    }

    private async void HandleWebMessage(TabModel tab, string json, string source, CoreWebView2Frame? frame = null)
    {
        try
        {
            if (tab.Closed || (tab.Parent == null && !_tabs.Contains(tab))) return;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            // The popup manager's about:blank handshake is a JSON string.
            if (root.ValueKind != JsonValueKind.Object) return;
            string type = root.TryGetProperty("type", out var tProp) ? tProp.GetString() ?? "" : "";
            if (type == "jnd-custom") { await HandleCustomMessageAsync(tab, root.Clone(), source, frame); return; }
            if ((!IsGameUrl(source) && !IsLoginBridgeUrl(source) && !CredentialOriginPolicy.CanUse(tab.EntryId, source) &&
                !string.Equals(source, EntriesManager.GetEntryById(tab.EntryId)?.EntryUrl, StringComparison.OrdinalIgnoreCase))) return;
            ulong documentNavigationId = frame != null
                ? (tab.FrameNavigationIds.TryGetValue(frame, out var id) ? id : 0)
                : tab.NavigationId;
            var messageView = tab.WebView;
            var messageStamp = tab.Context.Capture();
            bool IsSameDocument() => !_closed && !tab.Closed && RootTab(tab) is { Closed: false } owner &&
                _tabs.Contains(owner) && messageView == tab.WebView && tab.Context.IsCurrent(messageStamp) && (frame == null
                ? tab.NavigationId == documentNavigationId
                : tab.Frames.IsCurrent(frame) && tab.FrameNavigationIds.TryGetValue(frame, out var currentId) && currentId == documentNavigationId);
            if (type == "jnd-preferences")
            {
                if (json.Length > 65536 || !IsGameUrl(source) || !IsSameDocument()) return;
                string token = root.GetProperty("documentToken").GetString() ?? "";
                if (token.Length == 0 || token != (frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame))) return;
                ReceivePreferences(tab, frame, token, root);
            }
            else if (type is "jnd-background-state" or "jnd-background-select" or "jnd-lobby-background-state")
            {
                if (json.Length > 2048 || !IsGameUrl(source) || !IsSameDocument()) return;
                string token = root.GetProperty("documentToken").GetString() ?? "";
                if (token.Length == 0 || token != (frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame))) return;
                if (type == "jnd-background-select") ReceiveBackgroundSelection(tab, root, token);
                else ReceiveBackgroundState(tab, root, token, type == "jnd-lobby-background-state");
            }
            else if (type == "jnd-game-diagnostics")
            {
                string token = root.GetProperty("documentToken").GetString() ?? "";
                if (!IsGameUrl(source) || !IsSameDocument() || token.Length == 0 ||
                    token != (frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame))) return;
                if (json.Length <= 4096) DiagnosticLog.Write("game-document", $"slot={tab.Slot}; webview={tab.WebView.CoreWebView2.Environment.BrowserVersionString}; {json}");
            }
            else if (type == "jnd-market")
            {
                if (!IsGameUrl(source) || !IsSameDocument()) return;
                string token = root.GetProperty("documentToken").GetString() ?? "";
                if (token.Length == 0 || token != (frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame))) return;
                string operation = root.GetProperty("operation").GetString() ?? "";
                int requestId = root.TryGetProperty("requestId", out var request) ? request.GetInt32() : 0;
                string? error = null;
                try
                {
                    var market = CoreApp.Current!.Marketplace;
                    if (operation == "catalog")
                    {
                        string Field(JsonElement p, string key) => p.TryGetProperty(key, out var value) ? value.ToString() : "";
                        var entries = root.GetProperty("plugins").EnumerateArray().Take(1001).ToArray();
                        var names = entries.ToDictionary(p => p.GetProperty("id").GetString()!, p => new MarketplaceCatalogEntry(Field(p, "name"), Field(p, "version"), Field(p, "description"),
                            p.TryGetProperty("installed", out var observed) ? observed.ValueKind == JsonValueKind.True : null));
                        market.UpdateCatalog(root.GetProperty("version").GetString() ?? "", names);
                        foreach (var p in entries)
                        {
                            bool installed = p.TryGetProperty("installed", out var flag) && flag.ValueKind == JsonValueKind.True;
                            bool pending = p.TryGetProperty("pendingReload", out var wait) && wait.ValueKind == JsonValueKind.True;
                            string failure = Field(p, "error");
                            PluginWorkspace.Current.Report(PageId(tab), new("market:" + Field(p, "id"), Field(p, "version"), failure.Length > 0 ? "失败" : pending ? "待应用" : installed ? "正在运行" : "未安装", failure));
                        }
                    }
                    else if (operation == "sync")
                    {
                        var snapshot = market.Read();
                        string sync = JsonSerializer.Serialize(new { type = "jnd-market-sync", documentToken = token, flags = MarketplaceBridgeScript.InstallationFlags(snapshot), revision = snapshot.Revision });
                        if (frame != null) frame.PostWebMessageAsJson(sync); else tab.WebView.CoreWebView2.PostWebMessageAsJson(sync);
                    }
                    else if (operation is "install" or "uninstall")
                    {
                        string pluginId = root.GetProperty("id").GetString() ?? "";
                        if (!market.Read().Plugins.ContainsKey(pluginId)) throw new InvalidDataException("未识别的市场插件，请重载后重试");
                        market.SetInstalled(pluginId, operation == "install");
                    }
                    else return;
                }
                catch (Exception ex)
                {
                    error = "市场插件保存失败，请重试：" + ex.Message;
                    DiagnosticLog.Write("marketplace", ex.Message);
                    ShowStorageWarning(error);
                }
                if (operation is "install" or "uninstall")
                    DiagnosticLog.RecordOperation(OperationSource.Jinnangdai, "marketplace." + operation,
                        error == null ? OperationResult.Success : OperationResult.Failure,
                        operation == "install" ? "安装市场插件" : "卸载市场插件", (RootTab(tab) ?? tab).DisplaySlot);
                if (!IsSameDocument()) return;
                string response = JsonSerializer.Serialize(new { type = "jnd-market-result", documentToken = token, requestId, error });
                if (frame != null) frame.PostWebMessageAsJson(response); else tab.WebView.CoreWebView2.PostWebMessageAsJson(response);
            }
            else if (type == "jnd-runtime-cache")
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
                string hostReqId = $"slot_{tab.Slot}:{(frame == null ? "top" : frame.GetHashCode().ToString())}:{clientReqId}";
                string detailsJson = root.GetProperty("details").GetRawText();
                var connects = new List<string> { "*" };

                string resJson = await tab.GmRequests.ExecuteRequestAsync(hostReqId, detailsJson, connects, declaredOnly: true);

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
                tab.GmRequests.AbortRequest($"slot_{tab.Slot}:{(frame == null ? "top" : frame.GetHashCode().ToString())}:{clientReqId}");
            }
            else if (type == "gm-store-set")
            {
                string key = root.GetProperty("key").GetString() ?? "";
                var val = root.GetProperty("value").Clone();
                if (key == "wegame.qq.session.v1" && _settings.Current.Manager && IsSameDocument())
                {
                    var owner = RootTab(tab) ?? tab;
                    if (IsLoginBridgeUrl(source) && owner.LoginStartedFor != 0 && owner.LoginRequestProvider == owner.ProviderId)
                    {
                        // Capture before the asynchronous checkpoint: a successful authorization may redirect immediately.
                        ClearTabIdentity(owner);
                        SetCredentialCandidate(owner, CredentialLoginCandidate.Authorization(owner.EntryId, owner.ProviderId,
                            owner.Context.Capture().View, owner.CredentialFlow, owner.CredentialGameSequence, DateTimeOffset.UtcNow, val));
                    }
                }
                await CoreApp.Current!.GmStorage.SetValueAsync(tab.Slot, "unified-login", key, val, cancellation: tab.Document.Token);
                if (!IsSameDocument()) return;
                ShowStorageWarning(CoreApp.Current.GmStorage.LastPersistenceError);
            }
            else if (type == "gm-store-delete")
            {
                string key = root.GetProperty("key").GetString() ?? "";
                await CoreApp.Current!.GmStorage.DeleteValueAsync(tab.Slot, "unified-login", key, cancellation: tab.Document.Token);
                if (!IsSameDocument()) return;
                ShowStorageWarning(CoreApp.Current.GmStorage.LastPersistenceError);
            }
            else if (type == "credential-submit")
            {
                if (!CredentialOriginPolicy.CanUse(tab.EntryId, source) || !IsSameDocument() || !root.TryGetProperty("slot", out var credentialSlot) || credentialSlot.GetInt32() != tab.Slot) return;
                if (_settings.Current.Manager)
                {
                    string acc = root.GetProperty("account").GetString() ?? "";
                    string pwd = root.GetProperty("password").GetString() ?? "";
                    var owner = RootTab(tab) ?? tab;
                    ClearTabIdentity(owner);
                    owner.SavedAccount = acc;
                    SetCredentialCandidate(owner, CredentialLoginCandidate.Password(owner.EntryId, owner.ProviderId,
                        owner.Context.Capture().View, owner.CredentialFlow, owner.CredentialGameSequence, DateTimeOffset.UtcNow, acc, pwd));
                }
            }
            else if (type == "credential-query")
            {
                if (!CredentialOriginPolicy.CanUse(tab.EntryId, source) || !IsSameDocument() || !root.TryGetProperty("slot", out var credentialSlot) || credentialSlot.GetInt32() != tab.Slot) return;
                var owner = RootTab(tab) ?? tab;
                var verified = CoreApp.Current!.Credentials.ListSummaries(owner.EntryId, verifiedOnly: true);
                string? selectedAccount = owner.SavedAccount ?? (!tab.RestoreRequested ? verified.FirstOrDefault(x => x.Provider.Length == 0)?.Account : null);
                var cred = selectedAccount != null && verified.Any(x => x.Account.Equals(selectedAccount, StringComparison.OrdinalIgnoreCase))
                    ? CoreApp.Current.Credentials.Get(owner.EntryId, selectedAccount, allowMostRecent: false) : null;
                ShowStorageWarning(CoreApp.Current.Credentials.LastPersistenceError ??
                    CoreApp.Current.Credentials.LastReadError ?? CoreApp.Current.Credentials.RecoveryNotice);
                if (cred != null && !string.IsNullOrEmpty(cred.Account) && !string.IsNullOrEmpty(cred.Password))
                {
                    (RootTab(tab) ?? tab).SavedAccount = cred.Account;
                    string fillMessage = JsonSerializer.Serialize(new
                    {
                        type = "credential-fill",
                        submit = tab.CredentialLoginRequested,
                        account = cred.Account,
                        password = cred.Password
                    });
                    if (frame != null) frame.PostWebMessageAsJson(fillMessage);
                    else tab.WebView.CoreWebView2.PostWebMessageAsJson(fillMessage);
                    tab.CredentialLoginRequested = false;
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
            else if (type == "jnd-login-session")
            {
                if (frame != null || !IsLoginBridgeUrl(source) || !IsSameDocument() ||
                    !IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source)) return;
                AcceptHeroAuthSession(tab, root);
            }
            else if (type == "jnd-login-state")
            {
                if (frame != null || !IsLoginBridgeUrl(source) || !IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source)) return;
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
                    if (!IsSameDocument()) return;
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
                if (!root.TryGetProperty("revision", out var revision) || !revision.TryGetInt64(out long documentRevision) || documentRevision != _viewportRevision) return;
                _settings.SetExperimentalGameViewportScale(scale);
                if (_viewportPreview != null) QueueViewportState();
            }
            else if (type == "open-settings-updates")
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (IsSameDocument()) OpenSettingsAt("Updates");
                });
            }
            else if (type == "jnd-script-diagnostic")
            {
                if (!ScriptDiagnosticsEnabled || json.Length > 2048 || !IsGameUrl(source) || !IsSameDocument()) return;
                string? expected = frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame);
                if (expected == null || root.GetProperty("documentToken").GetString() != expected) return;
                string? component = root.GetProperty("source").GetString();
                if (component is "daxiaochao" or "jinnangdai")
                    ReportScriptDiagnostic(tab, root, component == "daxiaochao" ? OperationSource.Daxiaochao : OperationSource.Jinnangdai);
            }
            else if (type == "jnd-component-operation")
            {
                if (json.Length > 1024 || !IsGameUrl(source) || !IsSameDocument()) return;
                string? Field(string name) => root.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
                string? expectedToken = frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame);
                if (expectedToken == null || Field("documentToken") != expectedToken) return;
                if (tab.ComponentOperations.Accept(root, expectedToken, (RootTab(tab) ?? tab).DisplaySlot) &&
                    Field("action") == "initialize" && Field("result") == "success" && Field("source") is { } component)
                    tab.RunningScripts[(frame, component)] = component == "daxiaochao"
                        ? (OperationSource.Daxiaochao, "小抄") : (OperationSource.Jinnangdai, "锦囊袋");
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
                        {
                            _settings.UpdateComponentVersion(component, ver);
                            PluginWorkspace.Current.Report(PageId(tab), new(component, ver, "正在运行"));
                        }
                    });
                }
            }
            else if (type == "account-identity" || type == "landing-state")
            {
                if (root.TryGetProperty("slot", out var identitySlot) &&
                    (!identitySlot.TryGetInt32(out int slot) || slot != tab.Slot)) return;
                string identityToken = root.TryGetProperty("documentToken", out var it) && it.ValueKind == JsonValueKind.String ? it.GetString() ?? "" : "";
                if (type == "account-identity" && (!IsGameUrl(source) || identityToken.Length == 0 ||
                    identityToken != (frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame)))) return;
                if (type == "landing-state" && IsGameUrl(source)) return;
                string nick = root.TryGetProperty("nickname", out var np) ? np.GetString() ?? "" : "";
                string identityUid = root.TryGetProperty("userId", out var user) ? user.ToString() : "";
                if (!string.IsNullOrEmpty(nick) || type == "account-identity")
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (!IsSameDocument()) return;
                        ApplyTabIdentity(tab, nick, identityUid,
                            confirmedGameIdentity: type == "account-identity" && IsGameUrl(source), identityToken: identityToken);
                        if (type == "account-identity" && identityUid.Length > 0 && identityUid != "0")
                            BindPreferences(tab, frame, identityToken, identityUid);
                    });
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("web-message", "通信消息处理失败：" + ex.GetType().Name, level: DiagnosticLevel.Error);
        }
    }

    private void ApplyTabIdentity(TabModel source, string nickname, string userId, bool confirmedGameIdentity, string identityToken = "")
    {
        var root = RootTab(source) ?? source;
        if (_closed || root.Closed) return;
        if (!confirmedGameIdentity && root.ConfirmedGameIdentity) return;
        nickname = nickname.Trim();
        if (nickname.Length == 0 && !confirmedGameIdentity) return;
        if (confirmedGameIdentity && (userId.Length == 0 || userId == "0"))
        {
            if (root.PreferenceToken == identityToken) ClearTabIdentity(root, clearSavedAccount: true);
            return;
        }
        if (nickname.Length > 128) nickname = nickname[..128];

        // Channel and authorization pages belong to the parent game tab. Keep
        // the identity on the root tab so headers, plugins and settings share it.
        root.Nick = nickname;
        if (confirmedGameIdentity)
        {
            if (root.IdentityUid != userId && root.IdentityUid.Length > 0)
            {
                UnbindPreferences(root);
                root.PreviousUid = root.IdentityUid;
                root.PreviousConfirmedAt = root.ConfirmedAt;
                root.ConfirmedGameIdentity = false;
                root.SavedAccount = null;
            }
            if (!root.ConfirmedGameIdentity) root.ConfirmedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            root.IdentityUid = userId;
            bool wasConfirmed = root.ConfirmedGameIdentity;
            root.ConfirmedGameIdentity = userId.Length > 0;
            if (!wasConfirmed && root.ConfirmedGameIdentity)
                DiagnosticLog.RecordOperation(OperationSource.Client, "login.confirmed", OperationResult.Success, "已确认游戏身份", root.DisplaySlot);
            root.HadAuthenticatedSession = root.ConfirmedGameIdentity;
            SaveSession();
        }
        PublishPages();
        UpdateTabHeader(root);
        if (_activeTab == root) UpdateWindowTitle(root);

        // Only a game-page identity report is authoritative for saved credentials.
        if (confirmedGameIdentity && nickname.Length > 0 && userId.Length > 0 && CoreApp.Current is { } app)
        {
            if (root.CredentialCandidate is { } candidate)
            {
                long view = root.Context.Capture().View, flow = root.CredentialFlow, sequence = root.IdentityDocuments.GetValueOrDefault(identityToken);
                if (candidate.CanVerify(root.EntryId, root.ProviderId, view, flow, sequence, DateTimeOffset.UtcNow, nickname, userId))
                {
                    // Ownership transfers only after proof. Tab cancellation can no longer dispose the worker's ciphertext.
                    root.CredentialCandidate = null;
                    DiscardCredentialCandidate(root);
                    _ = PersistVerifiedCredentialAsync(root, candidate, app.Credentials, nickname, userId, view, flow, sequence, root.CredentialFlow);
                }
                else if (DateTimeOffset.UtcNow >= candidate.ExpiresAt) DiscardCredentialCandidate(root);
                return;
            }
            if (!_settings.Current.Manager) return;
            if (root.SavedAccount == null)
            {
                // Cookie-restored sessions may bypass the login page. Associate
                // only an already known, unambiguous UID; never guess by recency.
                var matches = app.Credentials.ListSummaries(root.EntryId).Where(account => account.Uid == userId).Take(2).ToArray();
                if (matches.Length == 1) root.SavedAccount = matches[0].Account;
            }
            if (root.SavedAccount is { Length: > 0 } saved)
            {
                if (app.Credentials.UpdateIdentity(root.EntryId, saved, nickname, userId)) SaveSession();
            }
        }
    }

    private async Task PersistVerifiedCredentialAsync(TabModel tab, CredentialLoginCandidate candidate, CredentialStore store,
        string nickname, string uid, long view, long flow, long sequence, long completionFlow)
    {
        string entry = tab.EntryId; string? provider = tab.ProviderId;
        try
        {
            var result = await Task.Run(() =>
            {
                using (candidate)
                {
                    bool saved = candidate.TryVerify(store, entry, provider, view, flow, sequence, DateTimeOffset.UtcNow, nickname, uid, out string? account);
                    return (saved, account);
                }
            });
            if (_closed) return;
            if (!result.saved) ShowStorageWarning(store.LastPersistenceError);
            if (!tab.Closed && tab.CredentialFlow == completionFlow && tab.Context.Capture().View == view && tab.EntryId == entry &&
                tab.ProviderId == provider && tab.ConfirmedGameIdentity && tab.IdentityUid == uid && result.account != null)
            { tab.SavedAccount = result.account; SaveSession(); }
        }
        catch (Exception ex) { if (!_closed) ShowStorageWarning("凭据保存未完成，请重新登录后重试：" + ex.Message); }
    }

    private static void DiscardCredentialCandidate(TabModel tab)
    {
        tab.CredentialExpiry?.Cancel(); tab.CredentialExpiry?.Dispose(); tab.CredentialExpiry = null;
        tab.CredentialCandidate?.Dispose(); tab.CredentialCandidate = null; tab.CredentialFlow++;
    }

    private void SetCredentialCandidate(TabModel tab, CredentialLoginCandidate? candidate)
    {
        tab.CredentialCandidate = candidate;
        if (candidate == null) return;
        var expiry = CancellationTokenSource.CreateLinkedTokenSource(tab.Lifetime.Token);
        tab.CredentialExpiry = expiry;
        _ = ExpireCredentialCandidateAsync(tab, candidate, expiry.Token);
    }
    private async Task ExpireCredentialCandidateAsync(TabModel tab, CredentialLoginCandidate candidate, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10), cancellation);
            if (!tab.Closed && ReferenceEquals(tab.CredentialCandidate, candidate)) DiscardCredentialCandidate(tab);
        }
        catch (OperationCanceledException) { }
    }

    private void ClearTabIdentity(TabModel tab, bool clearSavedAccount = false)
    {
        DiscardCredentialCandidate(tab);
        UnbindPreferences(tab);
        if (!string.IsNullOrEmpty(tab.IdentityUid))
        {
            tab.PreviousUid = tab.IdentityUid;
            tab.PreviousConfirmedAt = tab.ConfirmedAt;
        }
        tab.ConfirmedAt = 0;
        tab.Nick = tab.IdentityUid = string.Empty;
        tab.ConfirmedGameIdentity = false;
        tab.HadAuthenticatedSession = false;
        _settings.ForgetClosedTab(tab.Slot);
        if (clearSavedAccount) tab.SavedAccount = null;
        SaveSession();
        UpdateTabHeader(tab);
        PublishPages();
        if (_activeTab == tab) UpdateWindowTitle(tab);
    }

    private bool IsCurrentLoginState(TabModel tab, JsonElement root, out JsonElement state)
    {
        return LoginStatePolicy.TryGetCurrent(root, tab.Slot, tab.LoginRequest, tab.LoginStartedFor, tab.LoginRequestProvider, out state);
    }

    private void PromptSaveCredential(TabModel tab, string account, string password)
    {
        if (!tab.ConfirmedGameIdentity || tab.IdentityUid.Length == 0 || tab.Nick.Length == 0 ||
            !string.Equals(tab.SavedAccount, account, StringComparison.OrdinalIgnoreCase)) return;
        string entryId = tab.EntryId;
        var mode = CoreApp.Current!.Credentials.Compare(entryId, account, password);
        if (mode == null) return;

        _pendingSaveTab = tab;
        _pendingSaveEntry = entryId;
        TxtSaveTitle.Text = mode == "changed" ? "更新密码？" : "保存密码到凭据箱？";
        TxtSaveAccount.Text = account;
        TxtSavePassword.Password = password;
        SavePromptCard.Visibility = Visibility.Visible;
    }

    private void BtnConfirmSave_Click(object sender, RoutedEventArgs e)
    {
        var owner = _pendingSaveTab;
        bool sameAccount = owner is { Closed: false, ConfirmedGameIdentity: true } &&
            owner.EntryId == _pendingSaveEntry && string.Equals(owner.SavedAccount, TxtSaveAccount.Text, StringComparison.OrdinalIgnoreCase);
        if (!sameAccount) { BtnCancelSave_Click(sender, e); return; }
        if (!CoreApp.Current!.Credentials.Set(_pendingSaveEntry, TxtSaveAccount.Text, TxtSavePassword.Password,
            owner!.Nick, owner.IdentityUid, verified: true))
        {
            TxtSaveTitle.Text = CoreApp.Current.Credentials.LastPersistenceError ?? "凭据保存失败，变更仅在当前会话保留，请重试";
            return;
        }
        SavePromptCard.Visibility = Visibility.Collapsed;
        _pendingSaveTab = null;
        TxtSavePassword.Password = string.Empty;
    }

    private void BtnCancelSave_Click(object sender, RoutedEventArgs e)
    {
        SavePromptCard.Visibility = Visibility.Collapsed;
        _pendingSaveTab = null;
        TxtSavePassword.Password = string.Empty;
    }

    private void ShowStorageWarning(string? error)
    {
        if (_closed || string.IsNullOrEmpty(error)) return;
        if (_heroTabs != null) { ShowHeroNotification(error); return; }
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
        SetLoginOverlayVisibility(QrLoginOverlay, true);
        BtnCancelQr.Focus(FocusState.Programmatic);
    }

    private async void UpdateQrLoginState(TabModel tab, JsonElement state)
    {
        if (tab.CompletedQrRequest > 0 && tab.CompletedQrRequest == tab.LoginRequest) return;
        int renderVersion = ++tab.QrRenderVersion;
        tab.LastQrState = state.Clone();
        string observedStage = state.TryGetProperty("stage", out var observed) ? observed.GetString() ?? "" : "";
        bool observedError = state.TryGetProperty("error", out var observedFailure) && observedFailure.ValueKind == JsonValueKind.Object;
        string stateSignature = observedError ? "error:" + (observedFailure.TryGetProperty("code", out var observedCode) ? observedCode.GetString() : "unknown") : observedStage;
        if (tab.LoggedQrStage != stateSignature)
        {
            tab.LoggedQrStage = stateSignature;
            string message = observedError ? "扫码授权暂时不可用，请重新获取二维码或切换其他登录方式。" : observedStage switch
            {
                "ready" or "done" or "logged_in" => "扫码授权流程已完成，等待游戏确认身份。",
                "waiting_confirmation" or "confirm" => "已收到扫码结果，请在手机上确认登录。",
                "exchanging" => "正在向渠道交换授权结果，请稍候。",
                _ => "扫码登录状态已更新；请按二维码页面提示继续。"
            };
            DiagnosticLog.Write("qr-stage", $"{tab.DisplaySlot} · {message}", level: observedError ? DiagnosticLevel.Warning : DiagnosticLevel.Info);
        }
        if (!observedError && observedStage is ("ready" or "done" or "logged_in"))
        {
            tab.CompletedQrRequest = tab.LoginRequest;
            tab.PendingLoginProvider = null;
            tab.LastQrState = null;
            tab.LastQrError = null;
            if (_activeTab == tab) SetLoginOverlayVisibility(QrLoginOverlay, false);
            return;
        }
        if (_activeTab != tab) return;

        string qr = state.TryGetProperty("qr", out var qProp) ? qProp.GetString() ?? "" : "";
        string text = state.TryGetProperty("text", out var tProp) ? tProp.GetString() ?? "" : "";
        string stage = state.TryGetProperty("stage", out var sProp) ? sProp.GetString() ?? "" : "";
        string provider = state.TryGetProperty("provider", out var pProp) ? pProp.GetString() ?? "" : "";
        bool hasError = state.TryGetProperty("error", out var eProp) && eProp.ValueKind == JsonValueKind.Object;

        // 2. 确保弹窗可见
        SetLoginOverlayVisibility(QrLoginOverlay, true);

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
            DiscardCredentialCandidate(RootTab(tab) ?? tab);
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
            TxtQrStage.Text = "正在交换授权结果";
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
                if (!tab.QrImageReported)
                {
                    tab.QrImageReported = true;
                    DiagnosticLog.RecordOperation(OperationSource.Client, "login.qr-display", OperationResult.Success, "登录二维码已显示", tab.DisplaySlot);
                }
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
                DiagnosticLog.Write("qr-decode", "二维码解码失败：" + ex.Message, level: DiagnosticLevel.Error);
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
            DiscardCredentialCandidate(_activeTab);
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
        SetLoginOverlayVisibility(QrLoginOverlay, false);
        if (_activeTab != null)
        {
            DiscardCredentialCandidate(_activeTab);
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
        if (ReferenceEquals(e.OriginalSource, QrLoginOverlay))
        {
            BtnCancelQr_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void RootGrid_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape && _popups.Presented is { } popup)
        {
            _popups.QueueClose(popup); e.Handled = true; return;
        }
        if (e.Key == Windows.System.VirtualKey.Escape && WebSheetOverlay.Visibility == Visibility.Visible)
        {
            CloseWebSheet(); e.Handled = true; return;
        }
        if (e.Key == Windows.System.VirtualKey.Escape && SavePromptCard.Visibility == Visibility.Visible)
        {
            SavePromptCard.Visibility = Visibility.Collapsed; e.Handled = true; return;
        }
        if (e.Key == Windows.System.VirtualKey.F12 && CoreApp.Current?.DebugMode == true)
        {
            e.Handled = true;
            if (e.KeyStatus.WasKeyDown) return;
            // WebView focus uses Chromium's native F12 accelerator; native-control focus
            // reaches this handler instead. Do not also register a browser accelerator.
            var view = _popups.Presented?.View ?? (WebSheetOverlay.Visibility == Visibility.Visible ? WebSheetWebView : _activeTab?.WebView);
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

    private void CloseTab(TabModel tab, bool createReplacement = true)
    {
        QueueHeroTabs();
        if (tab.Closed) return;
        DisposeTab(tab);
        _tabs.Remove(tab);
        RefreshGlobalMute();
        MainTabView.TabItems.Remove(tab.TabItem);
        WebViewContainer.Children.Remove(tab.WebView);
        tab.TabItem.Tag = null;
        tab.TabItem.ContextFlyout = null;
        tab.TabItem.Header = null;
        SaveSession();

        var closedRecord = SnapshotTab(tab);
        closedRecord.ClosedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _settings.RememberClosedTab(closedRecord);

        if (createReplacement && !_closed && !_tabs.Any())
        {
            CreateNewTab(_settings.Current.LastEntry);
        }
    }

    private void MainTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        QueueHeroTabs();
        if (MainTabView.SelectedItem is TabViewItem selectedItem && selectedItem.Tag is TabModel tab)
        {
            _activeTab = tab;
            QueueGameViewportRefresh();
            if (ReferenceEquals(_settingsOwner, this)) _settingsWindow?.SetRuntimePageContext(PageId(tab));
            if (_webSheetTab != null && !ReferenceEquals(RootTab(_webSheetTab), tab)) CloseWebSheet();
            _popups.RefreshPresentation();
            BroadcastBattleBackground();
            PublishPages();
            QueueSessionSelectionSave();
            foreach (var other in _tabs) ApplyResourcePolicy(other);
            UpdateWindowTitle(tab);
            UpdateNavButtons();

            if (tab.LastQrState != null)
            {
                UpdateQrLoginState(tab, tab.LastQrState.Value);
            }
            else
            {
                SetLoginOverlayVisibility(QrLoginOverlay, false);
            }

            if (tab.FailureMessage is { } failure)
            {
                ShowTabFailure(tab, failure, tab.FailureDetail ?? "");
            }
            else if (tab.Loaded)
            {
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
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.IsTrial) this.Title += " · " + Jinnangdai.Common.Runtime.ClientLaunchContext.Current.TrialLabel;
    }

    private async Task InjectGameEnhancementsAsync(TabModel tab, CoreWebView2Frame? frame = null, string? documentUrl = null, ulong navigationId = 0)
    {
        if (!Jinnangdai.Common.Runtime.ClientLaunchContext.Current.BuiltInScriptsEnabled) return;
        if (tab.Closed) return;
        if (navigationId == 0) navigationId = frame != null
            ? tab.FrameNavigationIds.GetValueOrDefault(frame) : tab.NavigationId;
        var key = (frame, navigationId);
        if (tab.AppliedDocuments.Contains(key) || !tab.InjectingDocuments.Add(key)) return;
        try { await InjectGameEnhancementsCoreAsync(tab, frame, documentUrl, navigationId); }
        finally { tab.InjectingDocuments.Remove(key); }
    }

    private async Task InjectGameEnhancementsCoreAsync(TabModel tab, CoreWebView2Frame? frame, string? documentUrl, ulong navigationId)
    {
        if (navigationId == 0) navigationId = frame != null
            ? (tab.FrameNavigationIds.TryGetValue(frame, out var frameId) ? frameId : 0)
            : tab.NavigationId;
        string currentUrl = documentUrl ?? tab.WebView.CoreWebView2?.Source ?? string.Empty;
        if (!IsGameUrl(currentUrl)) return;
        if (frame != null && !tab.Frames.IsCurrent(frame)) return;

        if (tab.Closed) return;
        var targetView = tab.WebView;
        var injectionStamp = tab.Context.Capture();
        var frameLifetime = frame == null ? null : tab.Frames.Find(frame);
        long frameDocument = frameLifetime?.Capture() ?? 0;
        bool CurrentDocument() => tab.Context.IsCurrent(injectionStamp) && targetView == tab.WebView &&
            (frame == null ? tab.NavigationId == navigationId : frameLifetime?.IsCurrentDocument(frameDocument) == true && tab.FrameNavigationIds.GetValueOrDefault(frame) == navigationId);
        using var documentToken = CancellationTokenSource.CreateLinkedTokenSource(tab.Lifetime.Token, tab.Document.Token, frameLifetime?.DocumentToken ?? tab.Lifetime.Token);
        IDisposable lease;
        try { lease = await TabWorkScheduler.Injection.EnterAsync(() => _activeTab == tab, documentToken.Token); }
        catch (OperationCanceledException) { return; }
        using var injectionLease = lease;
        var injectionTime = System.Diagnostics.Stopwatch.StartNew();
        if (tab.Closed || documentToken.IsCancellationRequested || targetView != tab.WebView) return;

        // WebView2 also returns JSON null if a script could not run before
        // ContentLoading. Require the explicit result from the injected script.
        const int maxAttempts = 3;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (tab.Closed || documentToken.IsCancellationRequested || targetView != tab.WebView) return;
            if (frame != null)
            {
                if (!tab.Frames.IsCurrent(frame) ||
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
                string ready = frame != null ? await frame.ExecuteScriptAsync(GameDocumentScript.Ready)
                    : await tab.WebView.CoreWebView2!.ExecuteScriptAsync(GameDocumentScript.Ready);
                if (!CurrentDocument() || ready != "true") return;
                if (!tab.ComponentSnapshots.TryGetValue((frame, navigationId), out var components))
                {
                    components = await Task.Run(() => CoreApp.Current!.Injector.CaptureComponents(), documentToken.Token);
                    if (!CurrentDocument()) return;
                    tab.ComponentSnapshots[(frame, navigationId)] = components;
                }
                var viewportMode = _settings.Current.GameViewportMode;
                double viewportScale = _settings.Current.ExperimentalGameViewportScale;
                string enhScript = await Task.Run(() => CoreApp.Current!.Injector.BuildGameEnhancementsScript(
                    tab.Slot, tab.EntryId, Array.Empty<PluginMeta>(), viewportMode, viewportScale, components), documentToken.Token);
                if (!CurrentDocument()) return;
                if (string.IsNullOrEmpty(enhScript)) return;
                string? token = frame == null ? tab.RuntimeReportToken : tab.FrameReportTokens.GetValueOrDefault(frame);
                if (token == null)
                {
                    token = Guid.NewGuid().ToString("N");
                    if (frame == null) tab.RuntimeReportToken = token; else tab.FrameReportTokens[frame] = token;
                    var rootTab = RootTab(tab) ?? tab;
                    rootTab.IdentityDocuments[token] = ++rootTab.CredentialGameSequence;
                    while (rootTab.IdentityDocuments.Count > 32) rootTab.IdentityDocuments.Remove(rootTab.IdentityDocuments.Keys.First());
                    CoreApp.Current?.BuiltInPluginUpdates.RegisterDocument(token, PageId(rootTab), rootTab.DisplaySlot,
                        frame == null ? (tab.Parent == null ? "主页面" : "渠道子页面") : "iframe");
                }
                // Global market installation flags are hydrated before runtime startup.
                // Account preferences wait for the confirmed game identity.
                string legacyJson = frame != null
                    ? await frame.ExecuteScriptAsync(MarketplaceBridgeScript.ReadLegacy)
                    : await tab.WebView.CoreWebView2!.ExecuteScriptAsync(MarketplaceBridgeScript.ReadLegacy);
                if (tab.Closed || documentToken.IsCancellationRequested || targetView != tab.WebView ||
                    (frame == null ? tab.NavigationId != navigationId : !tab.Frames.IsCurrent(frame) || tab.FrameNavigationIds.GetValueOrDefault(frame) != navigationId)) return;
                using var legacy = JsonDocument.Parse(legacyJson);
                if (legacy.RootElement.TryGetProperty("error", out var legacyError)) throw new InvalidDataException(legacyError.GetString());
                var flags = new Dictionary<string, bool>();
                foreach (var flag in legacy.RootElement.GetProperty("installed").EnumerateObject())
                    if (flag.Value.ValueKind is JsonValueKind.True or JsonValueKind.False) flags[flag.Name] = flag.Value.GetBoolean();
                var marketSnapshot = CoreApp.Current!.Marketplace.Migrate($"slot_{tab.Slot}:{legacy.RootElement.GetProperty("origin").GetString()}", flags);
                // Keep the large, account-independent bundle intact. Sending a
                // separate small context script avoids allocating another 20 MiB
                // concatenated string for every document and retry.
                string contextScript = "window.__JND_REPORT_TOKEN = " + JsonSerializer.Serialize(token) + ";\n" +
                    MarketplaceBridgeScript.Hydrate(marketSnapshot, components.RuntimeVersion) + ";\n" +
                    BuildViewportState(CoreApp.Current!.Injector) + ";\n" + BuildScriptDiagnosticsPolicy();
                if (frame != null) await frame.ExecuteScriptAsync(contextScript);
                else await tab.WebView.CoreWebView2!.ExecuteScriptAsync(contextScript);
                if (!CurrentDocument()) return;
                string result = frame != null
                    ? await frame.ExecuteScriptAsync(enhScript)
                    : await tab.WebView.CoreWebView2!.ExecuteScriptAsync(enhScript);
                if (!CurrentDocument()) return;
                using var status = JsonDocument.Parse(result);
                if (status.RootElement.ValueKind == JsonValueKind.Object &&
                    status.RootElement.TryGetProperty("failedComponents", out var failed) && failed.ValueKind == JsonValueKind.Array &&
                    status.RootElement.TryGetProperty("initialized", out var initialized) && initialized.ValueKind == JsonValueKind.Array)
                {
                    var app = CoreApp.Current!;
                    foreach (string id in new[] { "runtime", "daxiaochao" })
                    {
                        bool success = initialized.EnumerateArray().Any(value => value.GetString() == id);
                        if (!success && !failed.EnumerateArray().Any(value => value.GetString() == id)) continue;
                        if (!app.Injector.RecordComponentResult(components, id, success)) continue;
                        app.BuiltInPluginUpdates.ReportActivation(id == "runtime" ? "jinnangdai" : id, success,
                            id == "runtime" ? components.RuntimeVersion : components.DaxiaochaoVersion);
                        if (!success)
                        {
                            string fallbackKey = id == "runtime" ? components.RuntimeHash : components.DaxiaochaoHash;
                            if (tab.ComponentFallbackAttempt == fallbackKey)
                            {
                                ShowTabFailure(tab, "组件回退未完成", "已保留账号资料，可以手动重试或导出诊断。");
                                return;
                            }
                            tab.ComponentFallbackAttempt = fallbackKey;
                            ShowStorageWarning("组件初始化失败，已自动回退，正在重载以应用可用版本。");
                            _ = RunViewOperationAsync(tab, async () =>
                            {
                                if (!CurrentDocument()) return;
                                await CloseTabPagesAsync(tab);
                                if (tab.Closed || targetView != tab.WebView) return;
                                await RegisterBootstrapAsync(tab);
                                if (!tab.Closed && targetView == tab.WebView) targetView.CoreWebView2?.Reload();
                            });
                            return;
                        }
                    }
                }
                if (status.RootElement.ValueKind == JsonValueKind.Object &&
                    status.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                {
                    if (!tab.Closed && !documentToken.IsCancellationRequested && targetView == tab.WebView)
                        tab.AppliedDocuments.Add((frame, navigationId));
                    SendBattleBackground(tab, frame, token);
                    DiagnosticLog.Write("component-injection", $"slot={tab.Slot}; elapsedMs={injectionTime.ElapsedMilliseconds}; runtime={components.RuntimeVersion}; small={components.DaxiaochaoVersion}");
                    return;
                }
                DiagnosticLog.Write("component-injection", $"slot={tab.Slot}; attempt={attempt}/{maxAttempts}; 等待组件完成初始化", level: DiagnosticLevel.Warning);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write("component-injection", $"slot={tab.Slot}; attempt={attempt}/{maxAttempts}; {ex.Message}", level: DiagnosticLevel.Error);
                if (attempt == 1 && ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                    ShowStorageWarning("市场插件迁移或恢复失败，请保留用户数据并重试：" + ex.Message);
            }
            if (attempt < maxAttempts) await Task.Delay(TimeSpan.FromMilliseconds(attempt * 250));
        }
        if (frame != null && (!tab.Frames.IsCurrent(frame) || !tab.FrameNavigationIds.TryGetValue(frame, out var finalId) || finalId != navigationId)) return;
        if (frame == null && navigationId != 0 && tab.NavigationId != navigationId) return;
        ShowTabFailure(tab, "小抄或锦囊袋加载失败，请重试", "组件未完成初始化");
    }

    private void AttachFrame(TabModel tab, CoreWebView2Frame frame, CoreWebView2Frame? parent = null)
    {
        if (tab.Closed || frame == null || parent != null && !tab.Frames.IsCurrent(parent)) return;
        if (tab.Frames.Find(frame) != null) return;
        var ownerView = tab.WebView;
        var lifetime = tab.Frames.Register(frame, tab.Context, parent);
        string requestPrefix = $"slot_{tab.Slot}:{frame.GetHashCode()}:";
        bool IsCurrentFrame() => !tab.Closed && tab.WebView == ownerView && lifetime.IsCurrent;
        var subscriptions = new EventSubscriptions();
        tab.FrameSubscriptions[frame] = subscriptions;
        tab.FrameUrls[frame] = string.Empty;
        Windows.Foundation.TypedEventHandler<CoreWebView2Frame, CoreWebView2FrameCreatedEventArgs> onFrameCreated = (s, e) => { if (IsCurrentFrame()) AttachFrame(tab, e.Frame, frame); };
        Windows.Foundation.TypedEventHandler<CoreWebView2Frame, CoreWebView2NavigationStartingEventArgs> onNavigationStarting = (s, e) =>
        {
            if (!IsCurrentFrame()) { e.Cancel = true; return; }
            string? frameSource = tab.FrameUrls.TryGetValue(frame, out var currentFrameUrl) ? currentFrameUrl : null;
            if (GameAdBlockPolicy.ShouldBlock(e.Uri, tab.StartupAds.IsActive(DateTimeOffset.UtcNow), frameSource)) { e.Cancel = true; return; }
                if (TryHandleAppNavigation(tab, e.Uri)) { e.Cancel = true; return; }
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var destination) &&
                destination.Scheme != "http" && destination.Scheme != "https" && destination.Scheme != "about" &&
                destination.Scheme != "data" && destination.Scheme != "blob") { e.Cancel = true; return; }
            lifetime.BeginDocument();
            EndScriptReporting(tab, frame);
            tab.AppliedDocuments.RemoveWhere(key => key.Item1 == frame);
            foreach (var key in tab.ComponentSnapshots.Keys.Where(k => k.Item1 == frame).ToArray()) tab.ComponentSnapshots.Remove(key);
            tab.GmRequests.AbortPrefix($"slot_{tab.Slot}:{frame.GetHashCode()}:");
            foreach (var key in tab.CustomTokens.Keys.Where(k => k.Item1 == frame).ToArray()) tab.CustomTokens.Remove(key);
            foreach (var key in tab.CustomMenus.Where(p => p.Value.Frame == frame).Select(p => p.Key).ToArray()) tab.CustomMenus.Remove(key);
            tab.StartupAds.BeginDocument(e.Uri, DateTimeOffset.UtcNow, topLevel: false);
            if (tab.FrameReportTokens.Remove(frame, out var oldToken)) { UnbindPreferences(tab, oldToken); tab.ComponentOperations.CancelDocument(oldToken); CoreApp.Current?.BuiltInPluginUpdates.ForgetDocument(oldToken); ForgetBackgroundDocument(tab, oldToken); }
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
                if (_activeTab == tab) SetLoginOverlayVisibility(QrLoginOverlay, false);
            }
        };
        Windows.Foundation.TypedEventHandler<CoreWebView2Frame, CoreWebView2DOMContentLoadedEventArgs> onDOMContentLoaded = async (s, e) =>
        {
            if (!IsCurrentFrame() || !tab.Frames.IsCurrent(frame) || !tab.FrameUrls.TryGetValue(frame, out var url) || !IsGameUrl(url) ||
                !tab.FrameNavigationIds.TryGetValue(frame, out var navigationId) || navigationId != e.NavigationId) return;
            await InjectGameEnhancementsAsync(tab, frame, url, e.NavigationId);
        };
        Windows.Foundation.TypedEventHandler<CoreWebView2Frame, CoreWebView2NavigationCompletedEventArgs> onNavigationCompleted = async (s, e) =>
        {
            if (!IsCurrentFrame() || !tab.Frames.IsCurrent(frame) || !tab.FrameUrls.TryGetValue(frame, out var url) ||
                !tab.FrameNavigationIds.TryGetValue(frame, out var navigationId) || navigationId != e.NavigationId) return;
            if (!e.IsSuccess)
            {
                DiagnosticLog.Write("channel-frame", $"entry={tab.EntryId}; slot={tab.DisplaySlot}; error={e.WebErrorStatus}", level: DiagnosticLevel.Warning);
                return;
            }
            if (!IsGameUrl(url)) return;
            // DOMContentLoaded is normally sufficient; this second guarded attempt covers
            // about:blank -> game redirects where WebView2 can omit the frame event.
            await InjectGameEnhancementsAsync(tab, frame, url, e.NavigationId);
        };
        Windows.Foundation.TypedEventHandler<CoreWebView2Frame, CoreWebView2WebMessageReceivedEventArgs> onWebMessageReceived = (s, e) =>
        {
            if (!IsCurrentFrame() || !tab.Frames.IsCurrent(frame)) return;
            HandleWebMessage(tab, e.WebMessageAsJson, e.Source, frame);
        };
        Windows.Foundation.TypedEventHandler<CoreWebView2Frame, object> onDestroyed = (s, e) =>
        {
            lifetime.Destroy();
            subscriptions.Abandon();
            tab.GmRequests.AbortPrefix(requestPrefix);
            foreach (var destroyed in tab.Frames.Destroy(frame).Prepend(frame).Distinct())
            {
                EndScriptReporting(tab, destroyed);
                foreach (var key in tab.CustomTokens.Keys.Where(k => ReferenceEquals(k.Item1, destroyed)).ToArray())
                {
                    string customPrefix = "custom:" + tab.CustomTokens[key] + ":";
                    foreach (var host in tab.CustomRequests.Values) host.AbortPrefix(customPrefix);
                    tab.CustomTokens.Remove(key);
                }
                foreach (var key in tab.CustomMenus.Where(p => ReferenceEquals(p.Value.Frame, destroyed)).Select(p => p.Key).ToArray()) tab.CustomMenus.Remove(key);
                tab.AppliedDocuments.RemoveWhere(key => ReferenceEquals(key.Item1, destroyed));
                foreach (var key in tab.ComponentSnapshots.Keys.Where(k => ReferenceEquals(k.Item1, destroyed)).ToArray()) tab.ComponentSnapshots.Remove(key);
                if (tab.FrameReportTokens.Remove(destroyed, out var token)) { UnbindPreferences(tab, token); tab.ComponentOperations.CancelDocument(token); CoreApp.Current?.BuiltInPluginUpdates.ForgetDocument(token); ForgetBackgroundDocument(tab, token); }
                tab.FrameUrls.Remove(destroyed);
                tab.FrameNavigationIds.Remove(destroyed);
                if (tab.FrameSubscriptions.Remove(destroyed, out var owned)) owned.Abandon();
            }
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
                DiagnosticLog.Write("frame-destroyed", $"slot={tab.Slot}; view={tab.Context.Capture().View}; remaining={tab.Frames.Count}");
        };
        frame.FrameCreated += onFrameCreated;
        subscriptions.Add(() => frame.FrameCreated -= onFrameCreated);
        frame.NavigationStarting += onNavigationStarting;
        subscriptions.Add(() => frame.NavigationStarting -= onNavigationStarting);
        frame.DOMContentLoaded += onDOMContentLoaded;
        subscriptions.Add(() => frame.DOMContentLoaded -= onDOMContentLoaded);
        frame.NavigationCompleted += onNavigationCompleted;
        subscriptions.Add(() => frame.NavigationCompleted -= onNavigationCompleted);
        frame.WebMessageReceived += onWebMessageReceived;
        subscriptions.Add(() => frame.WebMessageReceived -= onWebMessageReceived);
        frame.Destroyed += onDestroyed;
        subscriptions.Add(() => frame.Destroyed -= onDestroyed);
    }

    private static void ForgetRuntimeDocuments(TabModel tab, bool detachLive = false)
    {
        UnbindPreferences(tab);
        tab.Frames.RetireAll();
        foreach (var pair in tab.FrameSubscriptions.ToArray())
        {
            var lifetime = tab.Frames.Find(pair.Key);
            if (detachLive && lifetime?.CanDetach == true) pair.Value.Dispose();
            else pair.Value.Abandon();
            tab.Frames.Remove(pair.Key);
        }
        tab.FrameSubscriptions.Clear();
        foreach (var document in tab.RunningScripts.Keys.Select(key => key.Frame).Distinct().ToArray()) EndScriptReporting(tab, document);
        tab.AppliedDocuments.Clear();
        tab.ComponentSnapshots.Clear();
        var updates = CoreApp.Current?.BuiltInPluginUpdates;
        if (tab.RuntimeReportToken != null) updates?.ForgetDocument(tab.RuntimeReportToken);
        foreach (string token in tab.FrameReportTokens.Values) updates?.ForgetDocument(token);
        foreach (string token in tab.BackgroundDocuments.Keys.Select(k => k.StartsWith("lobby:", StringComparison.Ordinal) ? k[6..] : k).Distinct().ToArray()) ForgetBackgroundDocument(tab, token);
        tab.RuntimeReportToken = null;
        tab.ComponentOperations.CancelDocument();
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
                    if (action.Target != null) _ = RunViewOperationAsync(tab, () => { tab.WebView.CoreWebView2?.Navigate(action.Target.AbsoluteUri); return Task.CompletedTask; });
                    break;
            }
        });
        return true;
    }

    private static bool IsPublicAssetRequest(CoreWebView2WebResourceRequest request)
    {
        try
        {
            var headers = request.Headers;
            return !headers.Contains("Authorization") && !headers.Contains("Cookie") && !headers.Contains("Range") &&
                !headers.Contains("If-Range") && !headers.Contains("If-None-Match") && !headers.Contains("If-Modified-Since") &&
                !headers.Contains("Cache-Control") && !headers.Contains("Pragma") && !headers.Contains("Origin");
        }
        catch { return false; }
    }

    // Fetch/XHR, media and unknown contexts require Chromium's original status,
    // headers, streaming behavior and per-profile cookie handling.
    private static bool IsShareableAssetContext(CoreWebView2WebResourceContext context) =>
        context is CoreWebView2WebResourceContext.Image or CoreWebView2WebResourceContext.Font or CoreWebView2WebResourceContext.Stylesheet;

    private Task ClearTabCacheAsync(TabModel tab) => RunViewOperationAsync(tab, () => ClearTabCacheCoreAsync(tab));

    private async Task ClearTabCacheCoreAsync(TabModel tab)
    {
        try
        {
            if (tab.WebView.CoreWebView2?.Profile != null)
            {
                await tab.WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.DiskCache);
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

    private static bool IsTransientNavigationError(CoreWebView2WebErrorStatus status) => status switch
    {
        CoreWebView2WebErrorStatus.Timeout or
        CoreWebView2WebErrorStatus.HostNameNotResolved or
        CoreWebView2WebErrorStatus.CannotConnect or
        CoreWebView2WebErrorStatus.ConnectionAborted or
        CoreWebView2WebErrorStatus.ConnectionReset or
        CoreWebView2WebErrorStatus.ServerUnreachable or
        CoreWebView2WebErrorStatus.UnexpectedError => true,
        _ => false
    };

    private void UpdateNavButtons()
    {
        if (_closed) { BtnBack.IsEnabled = BtnForward.IsEnabled = false; return; }
        var core = (_popups?.Presented?.View ?? _activeTab?.WebView)?.CoreWebView2;
        bool returnToParent = _popups?.Presented != null && core?.CanGoBack != true;
        BtnBack.IsEnabled = _popups?.Presented != null || core?.CanGoBack == true;
        BtnForward.IsEnabled = core?.CanGoForward == true;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(BtnBack, returnToParent ? "返回原页面" : "后退");
        ToolTipService.SetToolTip(BtnBack, returnToParent ? "返回原页面 (Alt+←)" : "后退 (Alt+←)");
        QueueHeroTabs();
    }

    private void BtnBack_Click(object sender, RoutedEventArgs e)
    {
        if (TryRunPopupOperation(p => { if (p.View.CoreWebView2.CanGoBack) p.View.CoreWebView2.GoBack(); else _popups.QueueClose(p); })) return;
        if (_activeTab is { } tab) _ = RunViewOperationAsync(tab, () => { if (tab.WebView.CoreWebView2?.CanGoBack == true) tab.WebView.CoreWebView2.GoBack(); return Task.CompletedTask; });
    }
    private void BtnForward_Click(object sender, RoutedEventArgs e)
    {
        if (TryRunPopupOperation(p => { if (p.View.CoreWebView2.CanGoForward) p.View.CoreWebView2.GoForward(); })) return;
        if (_activeTab is { } tab) _ = RunViewOperationAsync(tab, () => { if (tab.WebView.CoreWebView2?.CanGoForward == true) tab.WebView.CoreWebView2.GoForward(); return Task.CompletedTask; });
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (TryRunPopupOperation(p => p.View.CoreWebView2.Reload())) return;
        if (_activeTab?.WebView.CoreWebView2 != null)
        {
            _activeTab.PendingEntryNavigation = _activeTab.RetryableEntryNavigation = null;
            _activeTab.NetworkRetryAttempts = 0;
            _activeTab.Loaded = false;
            string chipLabel = EntriesManager.GetChipLabel(_activeTab.EntryId, _activeTab.ProviderId);
            ShowLoadingOverlay(chipLabel, "正在重新加载游戏页面与运行组件...");
            QueueTabReload(_activeTab);
        }
    }

    private async Task LoadLoadingLogoAsync()
    {
        try
        {
            // Keep the supplied 512px PNG intact; ICO decoding can select a small frame.
            using var source = Jinnangdai.Assets.StaticAssets.OpenLoadingLogo();
            using var stream = source.AsRandomAccessStream();
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            if (!_closed) ImgLoadingLogo.Source = bitmap;
        }
        catch (Exception ex) { DiagnosticLog.Write("loading-icon", ex.GetType().Name); }
    }

    private void ShowLoadingOverlay(string entryLabel, string stageText = "正在加载游戏核心资源与微端组件...")
    {
        LoadingRing.IsActive = !_heroStatesEnabled;
        LoadingOverlay.Opacity = 1.0;
        LoadingOverlay.Visibility = Visibility.Visible;
        TxtLoadingEntry.Text = $"正在连接：{entryLabel}";
        TxtLoadingStage.Text = stageText;
        BtnLoadingRetry.Visibility = Visibility.Collapsed;
        BtnSafeRetry.Visibility = Visibility.Collapsed;
        BtnFailureDiagnostics.Visibility = Visibility.Collapsed;
    }

    private void FadeOutLoadingOverlay()
    {
        if (LoadingOverlay.Visibility == Visibility.Collapsed) return;
        if (_heroStatesEnabled) { LoadingOverlay.Visibility = Visibility.Collapsed; LoadingRing.IsActive = false; return; }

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
        if (tab == null || tab.Recovery.InProgress) return;
        tab.RecoveryAttempts = 0;
        tab.Recovery.Reset();
        tab.PendingEntryNavigation = tab.RetryableEntryNavigation = null;
        tab.NetworkRetryAttempts = 0;
        if (tab.NeedsWebViewRecreation) { await ReloadTabAsync(tab); return; }
        if (tab.WebView.CoreWebView2 != null)
        {
            tab.Loaded = false;
            string chipLabel = EntriesManager.GetChipLabel(tab.EntryId, tab.ProviderId);
            ShowLoadingOverlay(chipLabel, "正在重新尝试连接渠道服...");
            QueueTabReload(tab);
        }
        else await InitializeTabWebViewAsync(tab);
    }

    private void BtnTabList_Click(object sender, RoutedEventArgs e)
    {
        if (!_heroTabsReady && Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) { ShowRecoverySearch(BtnTabList.Visibility == Visibility.Visible ? BtnTabList : BtnMore); return; }
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        var headOpen = new MenuFlyoutItem { Text = "── 正在运行的标签页 ──", IsEnabled = false };
        flyout.Items.Add(headOpen);

        foreach (var t in _tabs)
        {
            string chip = EntriesManager.GetChipLabel(t.EntryId, t.ProviderId);
            string title = string.IsNullOrEmpty(t.Nick) ? "未登录" : t.Nick;
            var item = new MenuFlyoutItem
            {
                Text = $"{t.DisplaySlot} · {chip} · {title}{(t.Muted ? " [已静音]" : "")}",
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
                string title = string.IsNullOrEmpty(c.Nick) ? (c.HasConfirmedIdentity == null ? "历史会话 · 待验证" : "需要重新登录") : c.Nick;
                var item = new MenuFlyoutItem
                {
                    Text = c.DisplaySlot > 0 ? $"{c.DisplaySlot} · 恢复 {chip} · {title}" : $"恢复 {chip} · {title}",
                    Icon = new FontIcon { Glyph = "\uE777" }
                };
                item.Click += (_, _) =>
                {
                    CreateNewTab(c.EntryId, c.Provider, c.Account, restoreSlot: c.Slot);
                };
                flyout.Items.Add(item);
            }
        }

        ShowHeroDockFlyout(flyout, BtnTabList.Visibility == Visibility.Visible ? BtnTabList : BtnMore, searchable: true);
    }

    private void BtnMuteAll_Click(object sender, RoutedEventArgs e)
    {
        RefreshGlobalMute();
        var targets = _tabs.Where(tab => !tab.Closed).Select(tab => (Tab: tab, Muted: !tab.Muted)).ToArray();
        foreach (var target in targets) SetTabMuted(target.Tab, target.Muted);
    }

    private bool PartiallyMuted => !_allMuted && _tabs.Any(tab => !tab.Closed && tab.Muted);
    private string MuteAction => PartiallyMuted ? "切换各标签静音" : _allMuted ? "取消全体静音" : "全体静音";

    private void RefreshGlobalMute()
    {
        foreach (var tab in _tabs) SyncTabMute(tab);
        _allMuted = _tabs.Count > 0 && _tabs.All(tab => tab.Muted);
        IconMuteAll.Glyph = _allMuted ? "\uE74F" : "\uE767";
        IconMuteAll.Opacity = PartiallyMuted ? 0.6 : 1;
        string label = MuteAction;
        AutomationProperties.SetName(BtnMuteAll, label);
        ToolTipService.SetToolTip(BtnMuteAll, label);
        QueueHeroTabs();
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) OpenSettingsWindow();
        else OpenSettingsAt("Channel");
    }

    private void BtnMore_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var commandTab = _activeTab;
        bool design = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell;
        if (ShellRoot.ActualWidth < 1050)
        {
            var back = new MenuFlyoutItem { Text = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(BtnBack), IsEnabled = BtnBack.IsEnabled }; back.Click += (_, _) => BtnBack_Click(BtnBack, new RoutedEventArgs()); flyout.Items.Add(back);
            var forward = new MenuFlyoutItem { Text = "前进", IsEnabled = BtnForward.IsEnabled }; forward.Click += (_, _) => BtnForward_Click(BtnForward, new RoutedEventArgs()); flyout.Items.Add(forward);
            var tabs = new MenuFlyoutItem { Text = "所有标签页与最近关闭" }; tabs.Click += (_, _) => DispatcherQueue.TryEnqueue(() => BtnTabList_Click(BtnMore, new RoutedEventArgs())); flyout.Items.Add(tabs);
            RefreshGlobalMute();
            var mute = new MenuFlyoutItem { Text = MuteAction }; mute.Click += (_, _) => BtnMuteAll_Click(BtnMuteAll, new RoutedEventArgs()); flyout.Items.Add(mute);
            flyout.Items.Add(new MenuFlyoutSeparator());
        }
        if (ShellRoot.ActualWidth <= 480)
        {
            var addTab = new MenuFlyoutItem { Text = "新建标签 (Ctrl+T)" };
            addTab.Click += (_, _) => CreateNewTab(_settings.Current.LastEntry, _settings.Current.PreferredProvider);
            flyout.Items.Add(addTab);
            var refresh = new MenuFlyoutItem { Text = "刷新当前标签 (Ctrl+R)" };
            refresh.Click += (_, _) => BtnRefresh_Click(BtnRefresh, new());
            flyout.Items.Add(refresh);
        }
        if (_activeTab?.Context.ExternalScriptsSuppressed == true)
        {
            var restore = new MenuFlyoutItem { Text = "恢复此标签的外部脚本并重试" };
            restore.Click += async (_, _) => { if (commandTab is { Closed: false } tab) { tab.Context.SuppressExternalScripts(false); await RetryWithScriptsAsync(tab); } };
            flyout.Items.Add(restore);
        }
        if (_popups.Presented is { } currentPage)
        {
            var closePage = new MenuFlyoutItem { Text = "关闭当前渠道网页并返回", Icon = new FontIcon { Glyph = "\uE711" } };
            closePage.Click += (_, _) =>
            {
                if (ReferenceEquals(_popups.Presented, currentPage)) _popups.QueueClose(currentPage);
            };
            flyout.Items.Add(closePage);
        }
        var channelPages = _popups.AvailablePages.ToArray();
        if (channelPages.Length > 0)
        {
            var pages = new MenuFlyoutSubItem { Text = "此标签的渠道网页" };
            foreach (var popup in channelPages)
            {
                var page = new MenuFlyoutItem { Text = popup.View.CoreWebView2.DocumentTitle is { Length: > 0 } title ? title : "渠道网页" };
                page.Click += (_, _) => _popups.Show(popup);
                pages.Items.Add(page);
            }
            flyout.Items.Add(pages);
        }

        var mAccounts = new MenuFlyoutItem { Text = "账号凭据箱 (Ctrl+Shift+M)", Icon = new FontIcon { Glyph = "\uE77B" } };
        mAccounts.Click += (_, _) => OpenSettingsAt("Accounts");

        var mSettings = new MenuFlyoutItem { Text = "偏好与渠道设置 (Ctrl+Shift+S)", Icon = new FontIcon { Glyph = "\uE713" } };
        mSettings.Click += (_, _) => OpenSettingsAt("Channel");

        var mPlugins = new MenuFlyoutItem { Text = "脚本与插件管理", Icon = new FontIcon { Glyph = "\uE82D" } };
        mPlugins.Click += (_, _) => OpenSettingsAt("Plugins");

        var mUpdates = new MenuFlyoutItem { Text = "客户端更新窗口", Icon = new FontIcon { Glyph = "\uE896" } };
        mUpdates.Click += (_, _) => {
            var source = _heroOverlay is { IsShown: true } overlay ? overlay.ActivationSource : this;
            UpdateActivationTrace.Record("update.command.received", this, source);
            ClientUpdateWindows.Show(source);
            UpdateActivationTrace.Record("update.command.returned", this, source);
        };

        var mAbout = new MenuFlyoutItem { Text = "关于 锦囊妙计", Icon = new FontIcon { Glyph = "\uE946" } };
        mAbout.Click += (_, _) => OpenSettingsAt("About");

        if (design) AddSessionCommands(flyout, commandTab);
        {
            flyout.Items.Add(mAccounts);
            flyout.Items.Add(mSettings);
            flyout.Items.Add(mPlugins);
            flyout.Items.Add(new MenuFlyoutSeparator());
            flyout.Items.Add(mUpdates);
            flyout.Items.Add(mAbout);
        }

        ShowHeroDockFlyout(flyout, BtnMore);
    }

    private void OpenSettingsAt(string section)
    {
        OpenSettingsWindow();
        _settingsWindow?.NavigateToSection(section);
    }

    private void OpenSettingsWindow(bool prepareOnly = false) => GetSettingsWindow(prepareOnly);

    private SettingsWindow GetSettingsWindow(bool prepareOnly, bool startup = false)
    {
        _settingsOwner = this;
        if (_sharedSettingsWindow == null)
        {
            var settingsWindow = new SettingsWindow(this);
            _sharedSettingsWindow = settingsWindow;
            settingsWindow.RequestSwitchActiveTabChannel += (entry, logout) => _settingsOwner?.OnRequestSwitchActiveTab(entry, logout);
            settingsWindow.RequestOpenGame += () =>
            {
                var owner = _settingsOwner;
                if (owner is { _closed: false })
                {
                    owner.CreateNewTab(owner._settings.Current.LastEntry);
                    owner.Activate();
                }
            };
            settingsWindow.Closed += (_, _) =>
            {
                foreach (var window in LiveWindows)
                    if (ReferenceEquals(window._settingsWindow, settingsWindow)) window._settingsWindow = null;
                if (ReferenceEquals(_sharedSettingsWindow, settingsWindow)) _sharedSettingsWindow = null;
            };

            settingsWindow.RequestOpenAccountInNewTab += (entryId, account) =>
            {
                _settingsOwner?.CreateNewTab(entryId, null, account);
            };
        }

        _settingsWindow = _sharedSettingsWindow;
        _settingsWindow.SetRuntimeSlotSnapshot(CaptureRuntimeSlotSnapshot(this));
        _settingsWindow.SetRuntimePageContext(_activeTab == null ? null : PageId(_activeTab));
        if (prepareOnly) _settingsWindow.PrepareHeroOpen(startup);
        else _settingsWindow.ShowHeroSettings();
        return _settingsWindow;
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
        bool resume = tab.ResumeAuthorizationRequested;
        tab.ResumeAuthorizationRequested = false;
        tab.WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "jnd-login-start",
            provider = providerId,
            resume,
            requestId
        }));
        StartQrRequestTimeout(tab, requestId, providerId);
    }

    private void StartQrRequestTimeout(TabModel tab, int requestId, string providerId)
    {
        DelayForTab(tab, TimeSpan.FromSeconds(40), () =>
        {
                if (tab.LoginRequest == requestId && tab.LoginStartedFor == requestId && tab.CompletedQrRequest != requestId &&
                    string.Equals(tab.LoginRequestProvider, providerId, StringComparison.OrdinalIgnoreCase) &&
                    (tab.LastQrState == null || !tab.LastQrState.Value.TryGetProperty("qr", out var qr) || string.IsNullOrEmpty(qr.GetString())))
                {
                    ShowQrError(tab, "REQUEST_TIMEOUT");
                }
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
        DelayForTab(tab, TimeSpan.FromSeconds(12), () =>
        {
                if (tab.LoginHandshakeGeneration == generation &&
                    !tab.LoginBridgeReady && !string.IsNullOrEmpty(tab.PendingLoginProvider))
                {
                    ShowQrError(tab, "BRIDGE_TIMEOUT");
                }
        });
    }

    private async void DelayForTab(TabModel tab, TimeSpan delay, Action action)
    {
        try
        {
            await Task.Delay(delay, tab.Lifetime.Token);
            if (!_closed && !tab.Closed) action();
        }
        catch (OperationCanceledException) { }
    }

    private void ShowQrError(TabModel tab, string code, string? detail = null)
    {
        tab.QrRenderVersion++;
        tab.LastQrError = code;
        string reason = QrCopyHelper.ResolveReason(code, tab.ProviderId);
        DiagnosticLog.RecordOperation(OperationSource.Client, "login.qr", OperationResult.Failure, $"扫码登录失败：{reason}", tab.DisplaySlot);
        if (!string.IsNullOrWhiteSpace(detail)) reason = $"{reason}: {detail}";
        if (_activeTab != tab) return;
        SetLoginOverlayVisibility(QrLoginOverlay, true);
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
        DiagnosticLog.RecordOperation(OperationSource.Client, "login.web", OperationResult.Accepted, "打开渠道官方授权页面", tab.DisplaySlot);
        _webSheetTab = tab;
        _webSheetProvider = providerId;
        TxtWebSheetTitle.Text = WebLoginOAuthHelper.GetTitle(providerId);
        ImgWebSheetBrand.Source = Helpers.BrandIconHelper.GetBrandIcon(providerId);
        _webSheetPreferredWidth = WebLoginOAuthHelper.GetWidth(providerId);
        _webSheetPreferredHeight = WebLoginOAuthHelper.GetHeight(providerId);
        FitOverlayCards();
        WebSheetProgressBar.Visibility = Visibility.Visible;
        WebSheetLoadingPanel.Visibility = Visibility.Visible;
        TxtWebSheetLoadingMsg.Text = "正在获取官方安全授权链接...";
        BtnWebSheetRetry.Visibility = Visibility.Collapsed;
        WebSheetWebView.Visibility = Visibility.Collapsed;
        SetLoginOverlayVisibility(WebSheetOverlay, true);
        _popups.RefreshPresentation();
        BroadcastBattleBackground();
        BtnCloseWebSheet.Focus(FocusState.Programmatic);
    }

    private void RequestWebUrlForTab(TabModel tab, string providerId)
    {
        CloseWebSheet();
        ShowWebSheetLoading(tab, providerId);
        int reqId = ++tab.WebUrlSeq;
        tab.ActiveWebUrlRequestId = reqId;
        tab.ActiveWebUrlProvider = providerId;
        tab.WebUrlGeneration = tab.LoginHandshakeGeneration;
        tab.WebUrlPending = true;
        _authorizationAttempt = new(tab.Slot, providerId, reqId, tab.Context.Capture());
        tab.WebView.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "jnd-login-web-url",
            provider = providerId,
            reqId = reqId
        }));
        DelayForTab(tab, TimeSpan.FromSeconds(15), () =>
        {
            if (tab.WebUrlPending && _webSheetTab == tab && tab.ActiveWebUrlRequestId == reqId)
                OnWebUrlResult(tab, providerId, reqId, null, "授权链接请求超时，请重试");
        });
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

    private Task _webSheetRetirement = Task.CompletedTask;

    private sealed record PendingWebSheetRetirement(CoreWebView2Environment? Environment, RetryableRetirement Retirement);

    private bool IsAuthorizationCurrent(TabModel tab, AuthorizationAttempt attempt) => !_closed &&
        ReferenceEquals(_authorizationAttempt, attempt) && _webSheetTab == tab &&
        attempt.Matches(tab.Slot, _webSheetProvider ?? "", tab.ActiveWebUrlRequestId, tab.Context) &&
        tab.WebUrlGeneration == tab.LoginHandshakeGeneration;

    private async Task OpenWebSheetUrlAsync(TabModel tab, string provider, string url)
    {
        var attempt = _authorizationAttempt;
        if (attempt == null) return;
        await EnsureWebSheetRetirementAsync();
        await _webSheetOperations.WaitAsync();
        var view = WebSheetWebView;
        try
        {
            if (!IsAuthorizationCurrent(tab, attempt)) return;
            if (!_webSheetInitialized)
            {
                await WebViewEnvironmentManager.Shared.InitializeLoginAsync(view, attempt);
                if (!IsAuthorizationCurrent(tab, attempt) || view != WebSheetWebView) return;
                var core = view.CoreWebView2;
                _webSheetEnvironment = core.Environment;
                AttachAuthorizationController(tab, attempt, core, _webSheetSubscriptions);
                _webSheetInitialized = true;
            }
            if (!IsAuthorizationCurrent(tab, attempt)) return;
            if (provider.Equals("vivo", StringComparison.OrdinalIgnoreCase)) StartVivoCookieWatcher(tab);
            view.Visibility = Visibility.Visible;
            WebSheetLoadingPanel.Visibility = Visibility.Collapsed;
            WebSheetProgressBar.Visibility = Visibility.Visible;
            view.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            if (!IsAuthorizationCurrent(tab, attempt)) return;
            TxtWebSheetLoadingMsg.Text = $"加载登录页失败: {ex.Message}";
            WebSheetProgressBar.Visibility = Visibility.Collapsed;
            BtnWebSheetRetry.Visibility = Visibility.Visible;
        }
        finally { _webSheetOperations.Release(); }
    }

    private void AttachAuthorizationController(TabModel tab, AuthorizationAttempt attempt, CoreWebView2 core, EventSubscriptions subscriptions)
    {
        core.IsMuted = (RootTab(tab) ?? tab).Muted;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = CoreApp.Current?.DebugMode == true;
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationStartingEventArgs> starting = (_, e) =>
        {
            if (!IsAuthorizationCurrent(tab, attempt)) { e.Cancel = true; return; }
            var payload = WebLoginOAuthHelper.CheckCallback(attempt.Provider, e.Uri);
            if (payload != null)
            {
                e.Cancel = true;
                DispatcherQueue.TryEnqueue(() => { if (IsAuthorizationCurrent(tab, attempt)) FinishWebLogin(tab, attempt.Provider, payload); });
            }
            else if (!BrowserPopupManager.Allowed(e.Uri)) e.Cancel = true;
        };
        core.NavigationStarting += starting; subscriptions.Add(() => core.NavigationStarting -= starting);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationCompletedEventArgs> completed = (_, e) =>
        {
            if (!IsAuthorizationCurrent(tab, attempt)) return;
            DiagnosticLog.Write("authorization-page", e.IsSuccess ? "渠道授权页面加载完成，请在页面中完成登录。" : $"渠道授权页面加载失败（{e.WebErrorStatus}），请检查网络后重试。", level: e.IsSuccess ? DiagnosticLevel.Success : DiagnosticLevel.Warning);
            WebSheetProgressBar.Visibility = Visibility.Collapsed;
            if (!e.IsSuccess)
            {
                TxtWebSheetLoadingMsg.Text = e.WebErrorStatus == CoreWebView2WebErrorStatus.ValidProxyAuthenticationRequired &&
                    attempt.Provider.Equals("steam", StringComparison.OrdinalIgnoreCase)
                    ? "Steam 登录连接的代理认证未完成，请重试；若仍失败，请导出诊断信息。"
                    : $"登录页面加载失败: {e.WebErrorStatus}";
                WebSheetLoadingPanel.Visibility = Visibility.Visible;
                BtnWebSheetRetry.Visibility = Visibility.Visible;
            }
        };
        core.NavigationCompleted += completed; subscriptions.Add(() => core.NavigationCompleted -= completed);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NewWindowRequestedEventArgs> popup = (_, e) =>
            _popups.Request(e, attempt, core, child =>
            {
                AttachAuthorizationController(tab, attempt, child.View.CoreWebView2, child.Subscriptions);
                return Task.CompletedTask;
            }, attempt.Token);
        core.NewWindowRequested += popup; subscriptions.Add(() => core.NewWindowRequested -= popup);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2ProcessFailedEventArgs> failed = (_, e) =>
        {
            var environment = core.Environment;
            var kind = e.ProcessFailedKind;
            DiagnosticLog.Write("authorization-failure", $"slot={tab.Slot}; request={attempt.Request}; kind={e.ProcessFailedKind}; runtime={environment.BrowserVersionString}");
            DispatcherQueue.TryEnqueue(async () =>
            {
                if (!IsAuthorizationCurrent(tab, attempt)) return;
                try
                {
                    if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                        await WebViewEnvironmentManager.Shared.RecoverAsync(environment);
                    else
                    {
                        CloseWebSheet();
                        await EnsureWebSheetRetirementAsync();
                    }
                    if (!_closed) ShowStorageWarning("授权页面已失效，请重新发起网页登录；旧授权请求已取消。");
                }
                catch (Exception retirementError)
                {
                    DiagnosticLog.Write("authorization-retirement", retirementError.GetType().Name);
                    if (!_closed) ShowStorageWarning("授权页面清理未完成，请稍后重试；旧授权请求已取消。");
                }
            });
        };
        core.ProcessFailed += failed; subscriptions.Add(() => core.ProcessFailed -= failed);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2PermissionRequestedEventArgs> permission = (_, e) =>
        { e.State = CoreWebView2PermissionState.Deny; e.Handled = true; };
        core.PermissionRequested += permission; subscriptions.Add(() => core.PermissionRequested -= permission);
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
            subscriptions.Add(Helpers.ReleaseStartupFixture.Attach(core).Dispose);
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
        var attempt = _authorizationAttempt;
        var view = WebSheetWebView;
        if (attempt == null) return;
        bool reading = false;
        _vivoCookieTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _vivoCookieTimer.Tick += async (s, e) =>
        {
            if (!IsAuthorizationCurrent(tab, attempt) || WebSheetOverlay.Visibility != Visibility.Visible)
            {
                _vivoCookieTimer?.Stop();
                return;
            }

            try
            {
                if (reading) return;
                reading = true;
                if (view.CoreWebView2 != null)
                {
                    var cookies = await view.CoreWebView2.CookieManager.GetCookiesAsync("https://joint.vivo.com.cn");
                    if (!IsAuthorizationCurrent(tab, attempt) || _webSheetProvider != "vivo" || WebSheetOverlay.Visibility != Visibility.Visible) return;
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
            catch (Exception ex) { DiagnosticLog.Write("authorization-cookie", ex.GetType().Name); }
            finally { reading = false; }
        };
        _vivoCookieTimer.Start();
    }

    private void FinishWebLogin(TabModel tab, string provider, WebCallbackPayload payload)
    {
        if (_authorizationAttempt is not { } attempt || !IsAuthorizationCurrent(tab, attempt) || _webSheetProvider != provider || !tab.LoginBridgeReady ||
            tab.WebUrlGeneration != tab.LoginHandshakeGeneration || !IsLoginBridgeUrl(tab.WebView.CoreWebView2?.Source)) return;
        CloseWebSheet();

        if (tab.WebView.CoreWebView2 != null)
        {
            DiagnosticLog.RecordOperation(OperationSource.Client, "login.web-result", OperationResult.Success, "已收到渠道授权结果，等待游戏确认", tab.DisplaySlot);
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
        var attempt = _authorizationAttempt;
        attempt?.Dispose();
        _authorizationAttempt = null;
        _webSheetInitialized = false;
        if (_webSheetTab != null) _webSheetTab.ActiveWebUrlRequestId = 0;
        _vivoCookieTimer?.Stop(); _vivoCookieTimer = null;
        SetLoginOverlayVisibility(WebSheetOverlay, false);
        _popups.RefreshPresentation();
        BroadcastBattleBackground();
        _webSheetTab = null; _webSheetProvider = null;
        if (_pendingWebSheetRetirement == null)
        {
            var oldView = WebSheetWebView;
            var replacementView = new WebView2();
            var subscriptions = _webSheetSubscriptions;
            var oldEnvironment = _webSheetEnvironment;
            _pendingWebSheetRetirement = new(oldEnvironment, new RetryableRetirement(oldView,
                () => attempt != null ? _popups.CloseOwnedAsync(attempt) : Task.CompletedTask,
                () => { subscriptions.Dispose(); return Task.CompletedTask; },
                () => { oldView.Close(); return Task.CompletedTask; },
                () => { WebSheetHost.Children.Remove(oldView); return Task.CompletedTask; },
                () =>
                {
                    if (!_closed && !WebSheetHost.Children.Contains(replacementView)) WebSheetHost.Children.Add(replacementView);
                    return Task.CompletedTask;
                }));
            WebSheetWebView = replacementView;
            _webSheetSubscriptions = new();
        }
        else if (attempt != null)
        {
            _webSheetSubscriptions.Dispose();
            _webSheetSubscriptions = new();
        }

        _webSheetRetirement = QueueWebSheetRetirement(_pendingWebSheetRetirement);
    }

    private Task EnsureWebSheetRetirementAsync()
    {
        if (_pendingWebSheetRetirement == null || !_webSheetRetirement.IsCompleted) return _webSheetRetirement;
        _webSheetRetirement = QueueWebSheetRetirement(_pendingWebSheetRetirement);
        return _webSheetRetirement;
    }

    private Task QueueWebSheetRetirement(PendingWebSheetRetirement state)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
        {
            await _webSheetOperations.WaitAsync();
            try
            {
                await state.Retirement.RunAsync();
                if (ReferenceEquals(_pendingWebSheetRetirement, state))
                {
                    _pendingWebSheetRetirement = null;
                    if (ReferenceEquals(_webSheetEnvironment, state.Environment)) _webSheetEnvironment = null;
                }
                completion.TrySetResult();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write("authorization-close", ex.GetType().Name);
                completion.TrySetException(ex);
            }
            finally { _webSheetOperations.Release(); }
        })) completion.TrySetException(new InvalidOperationException("Unable to queue authorization view retirement."));
        return completion.Task;
    }

    private void BtnCloseWebSheet_Click(object sender, RoutedEventArgs e)
    {
        CloseWebSheet();
    }

    private void WebSheetOverlay_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, WebSheetOverlay))
        {
            CloseWebSheet();
            e.Handled = true;
        }
    }

}
