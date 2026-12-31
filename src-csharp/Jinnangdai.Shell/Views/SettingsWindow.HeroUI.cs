using System.Text.Json;
using System.Runtime.InteropServices;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private HeroWebSurface? _heroSettings;
    private Microsoft.UI.Dispatching.DispatcherQueue? _heroDispatcherQueue;
    private WindowDockController? _settingsDock;
    private SettingsWebProjection? _heroProjection, _heroDialogProjection;
    private DispatcherTimer? _heroRefreshTimer, _heroOutputTimer;
    private TaskCompletionSource<ContentDialogResult>? _heroDialogResult;
    private ContentDialog? _heroDialog;
    private string? _heroDialogId;
    private readonly Jinnangdai.Common.Presentation.UiOperationGate _heroOperations = new();
    private readonly Queue<(string Text, bool Error)> _heroPendingToasts = new();
    private bool _heroReady, _heroTerminalInline, _heroTerminalOpen;
    private bool _heroViewportPreviewActive;
    private RuntimeSlotSnapshot? _runtimeSlotSnapshot;
    internal void SetRuntimeSlotSnapshot(RuntimeSlotSnapshot snapshot)
    {
        if (_closed || snapshot.Sequence < (_runtimeSlotSnapshot?.Sequence ?? -1)) return;
        if (_runtimeSlotSnapshot == snapshot) return;
        _runtimeSlotSnapshot = snapshot;
        QueueHeroRefresh();
    }
    private long _reportedSettingsInteractiveGeneration = -1;
    private long _reportedTerminalInteractiveGeneration = -1;
    private int _heroTerminalOpenRevision;
    private Windows.Graphics.RectInt32? _heroPreparedBounds;
    private DispatcherTimer? _heroPrepareExpiry;
    private DispatcherTimer? _heroIdleExpiry;
    private long _heroHiddenSince;
    private static TimeSpan HeroIdleRetention => TimeSpan.FromSeconds(
        Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice ? 20 : 90);
    private EventHandler<object>? _heroPrepareTick;
    private CancellationTokenSource? _heroPrepareCancellation;
    private int _heroPrepareLease;
    private bool _keepPrepared;
    private bool _heroShowPending;
    internal bool StartupSurfacesPainted => _heroSettings?.FirstPaint.IsCompletedSuccessfully == true &&
        _heroTerminalSurface?.FirstPaint.IsCompletedSuccessfully == true;
    internal Task WaitForHeroPaintAsync() => _heroSettings!.FirstPaint;
    internal void PrepareHeroOpen(bool startup = false)
    {
        if (_closed || _heroPreparedBounds != null || AppWindow.IsVisible) return;
        _keepPrepared |= startup;
        _heroPreparedBounds = new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        AppWindow.IsShownInSwitchers = false;
        // Initialize the DOM, not a full-size offscreen swap chain. Preserve the
        // actual user bounds for first show; hidden preparation needs no pixels.
        AppWindow.MoveAndResize(new(-20000, -20000, 64, 64)); AppWindow.Show(false);
        if (!startup) ArmHeroPrepareExpiry();
    }
    internal void CompleteStartupPreparation()
    {
        if (_closed || _heroPreparedBounds == null) return;
        AppWindow.Hide();
        AppWindow.IsShownInSwitchers = false;
        _heroRefreshTimer?.Stop();
        UpdateHeroTerminalPlacement();
        _heroSettings?.SetHostVisible(false);
        ArmHeroIdleExpiry();
    }

    private void ArmHeroIdleExpiry()
    {
        if (_heroIdleExpiry == null)
        {
            _heroIdleExpiry = new DispatcherTimer { Interval = HeroIdleRetention };
            _heroIdleExpiry.Tick += OnHeroIdleExpired;
        }
        _heroHiddenSince = System.Diagnostics.Stopwatch.GetTimestamp();
        _heroIdleExpiry.Stop();
        _heroIdleExpiry.Start();
    }

    private void OnHeroIdleExpired(object? sender, object args)
    {
        if (_closed || AppWindow.IsVisible || _heroShowPending || _heroHiddenSince == 0 ||
            System.Diagnostics.Stopwatch.GetElapsedTime(_heroHiddenSince) < HeroIdleRetention ||
            _heroOperations.ActiveAction != null || _heroDialogResult != null || _activeDialog != null) return;
        DiagnosticLog.Write("ui-idle-release", "surfaces=settings,terminal");
        CloseFromOwner();
    }
    private void ArmHeroPrepareExpiry()
    {
        if (_heroPrepareExpiry != null)
        {
            _heroPrepareExpiry.Stop();
            if (_heroPrepareTick != null) _heroPrepareExpiry.Tick -= _heroPrepareTick;
        }
        _heroPrepareCancellation?.Cancel();
        _heroPrepareCancellation?.Dispose();
        _heroPrepareCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        int lease = ++_heroPrepareLease;
        _heroPrepareExpiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _heroPrepareTick = (_, _) => TryExpireHeroPreparation(lease);
        _heroPrepareExpiry.Tick += _heroPrepareTick;
        _heroPrepareExpiry.Start();
        _ = ExpireHeroPreparationAsync(lease, _heroPrepareCancellation.Token);
    }
    private void OnHeroPrepareExpired(object? sender, object args)
    {
        TryExpireHeroPreparation(_heroPrepareLease);
    }
    private async Task ExpireHeroPreparationAsync(int lease, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), cancellation);
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High,
                () => TryExpireHeroPreparation(lease));
        }
        catch (OperationCanceledException) { }
    }
    private void TryExpireHeroPreparation(int lease)
    {
        if (_closed || _keepPrepared || lease != _heroPrepareLease) return;
        _heroPrepareExpiry?.Stop();
        // Startup and explicitly opened settings use the separate hidden idle timer.
        if (_heroPreparedBounds != null || !AppWindow.IsVisible) CloseFromOwner();
    }
    internal void ShowHeroSettings()
    {
        if (_closed) return;
        _heroIdleExpiry?.Stop();
        _heroHiddenSince = 0;
        if (_heroSettings?.FirstPaint.IsCompletedSuccessfully != true)
        {
            // Direct/secondary-window opens share the startup readiness gate.
            // Repeated clicks join one pending show, never allocate another view.
            if (_heroShowPending) return;
            // This is an explicit user-open intent, not speculative prewarming.
            // Mark it before awaiting FirstPaint so the expiry timer and the
            // AppWindow closing handler cannot retire the surface underneath
            // the pending show (the previous race made the next open show
            // "preparing" again and could dispose the WebView).
            _keepPrepared = true;
            _heroPrepareLease++;
            _heroPrepareExpiry?.Stop();
            _heroPrepareCancellation?.Cancel();
            _heroPrepareCancellation?.Dispose();
            _heroPrepareCancellation = null;
            _heroShowPending = true;
            PrepareHeroOpen(startup: true);
            _ = ShowHeroSettingsWhenReadyAsync();
            return;
        }
        ShowHeroSettingsCore();
    }
    private async Task ShowHeroSettingsWhenReadyAsync()
    {
        try { await WaitForHeroPaintAsync().WaitAsync(TimeSpan.FromSeconds(30), _lifetime.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception error)
        {
            DiagnosticLog.Write("settings-first-show", error.GetType().Name);
            // Existing native failure/retry UI must remain reachable.
        }
        finally { _heroShowPending = false; }
        if (!_closed) ShowHeroSettingsCore();
    }
    private void ShowHeroSettingsCore()
    {
        _keepPrepared = true;
        _heroPrepareLease++;
        _heroPrepareExpiry?.Stop();
        _heroPrepareCancellation?.Cancel();
        _heroPrepareCancellation?.Dispose();
        _heroPrepareCancellation = null;
        AppWindow.IsShownInSwitchers = true;
        if (_heroPreparedBounds is { } bounds)
        {
            _heroPreparedBounds = null;
            // Re-show after restoring the window so WinUI also refreshes the
            // offscreen WebView composition and its pointer input bounds.
            AppWindow.Hide();
            AppWindow.MoveAndResize(VisibleSettingsBounds(bounds)); AppWindow.IsShownInSwitchers = true;
        }
        else AppWindow.MoveAndResize(VisibleSettingsBounds(new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height)));
        _heroSettings?.SetHostVisible(true);
        Activate();
        PublishHeroSettings();
        UpdateHeroTerminalPlacement();
    }
    private static Windows.Graphics.RectInt32 VisibleSettingsBounds(Windows.Graphics.RectInt32 bounds)
    {
        var display = Microsoft.UI.Windowing.DisplayArea.GetFromRect(bounds, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
        if (display == null) return bounds;
        var work = display.WorkArea;
        int width = Math.Clamp(bounds.Width, 1, Math.Max(1, work.Width));
        int height = Math.Clamp(bounds.Height, 1, Math.Max(1, work.Height));
        return new(Math.Clamp(bounds.X, work.X, work.X + work.Width - width),
            Math.Clamp(bounds.Y, work.Y, work.Y + work.Height - height), width, height);
    }
    private long _heroOutputCursor;
    private HeroWebSurface? _heroTerminalSurface;
    private bool _heroTerminalReady, _heroTerminalPaused, _heroTerminalErrors, _heroTerminalFollow = true;
    private string _heroTerminalQuery = "";
    private string _heroTerminalSource = "";
    private string _heroTerminalLevel = "", _heroTerminalSlot = "";
    private long _heroWarningCount = -1;
    private sealed record HeroOutputLine(long id, string time, string level, string category, string text,
        string? source, string? action, string? result, int? slot);
    private readonly List<HeroOutputLine> _heroTerminalHistory = new();
    private object HeroTerminalView() => new { query = _heroTerminalQuery, source = _heroTerminalSource, level = _heroTerminalLevel,
        slot = _heroTerminalSlot, paused = _heroTerminalPaused, errors = _heroTerminalErrors, follow = _heroTerminalFollow,
        diagnostics = MainWindow.ScriptDiagnosticsEnabled };
    private readonly Dictionary<string, (string Entry, string Account)> _heroAccounts = new();
    private void InitializeHeroSettings()
    {
        _heroDispatcherQueue ??= DispatcherQueue;
        // The projection only needs the control objects. Connecting the hidden
        // NavigationView/ScrollViewer to every settings HWND gives them a second
        // visual tree, including native focus, scrolling and composition state.
        SettingsRoot.Children.Clear();
        StopSaveStatusTimer();
        _statusTerminal?.Dispose(); _statusTerminal = null;
        _heroSettings = new HeroWebSurface("settings");
        _heroSettings.Painted += ReportSettingsInteractive;
        _settingsDock = new(this, HideOrCloseHeroSettings, QueueHeroRefresh);
        _settingsDock.Enable(true);
        _heroSettings.Message += HandleHeroSettingsMessage;
        _heroSettings.Failed += error =>
        {
            if (_closed) return;
            _settingsDock?.Enable(false);
            _heroSettings.Visibility = Visibility.Collapsed;
            var panel = new StackPanel { Spacing = 16, Margin = new Thickness(32), VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(new TextBlock { Text = error, TextWrapping = TextWrapping.Wrap });
            var retry = new Button { Content = "重新打开设置" };
            retry.Click += (_, _) =>
            {
                // Reload in the same shared HWND; a detached replacement would
                // lose account/channel handlers and allow duplicate warm windows.
                if (_statusDock != null) _statusDock.InteractiveActivated -= OnTerminalDockActivatedInteractively;
                _statusDock?.Dispose(); _statusDock = null;
                CloseHeroSettings();
                _heroReady = _heroTerminalReady = _heroTerminalOpen = false;
                SettingsRoot.Children.Clear();
                InitializeHeroSettings();
            };
            panel.Children.Add(retry); SettingsRoot.Children.Add(panel);
        };
        SettingsRoot.Children.Add(_heroSettings);
        _heroProjection = new(QueueHeroRefresh);
        _heroRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _heroRefreshTimer.Tick += OnHeroRefreshTick;
        _heroOutputTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _heroOutputTimer.Tick += OnHeroOutputTick;
        AppWindow.Changed += OnHeroWindowChanged;
        AppWindow.Closing += OnHeroSettingsClosing;
    }
    private void OnHeroRefreshTick(object? sender, object args)
    { _heroRefreshTimer?.Stop(); PublishHeroSettings(); }
    private void OnHeroOutputTick(object? sender, object args)
    {
        PublishHeroOutput();
        long warnings = DiagnosticLog.WarningCount;
        if (_heroWarningCount == warnings) return;
        _heroWarningCount = warnings;
        _heroSettings?.Post(new { type = "state", warningCount = warnings });
    }
    private void OnHeroSettingsClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (!_keepPrepared) return;
        args.Cancel = true;
        HideOrCloseHeroSettings();
    }
    private void HideOrCloseHeroSettings()
    {
        CancelHeroViewportPreview();
        if (!_keepPrepared) { Close(); return; }
        _heroDialogResult?.TrySetResult(ContentDialogResult.None);
        AppWindow.Hide(); AppWindow.IsShownInSwitchers = false;
        _heroRefreshTimer?.Stop();
        _heroSettings?.SetHostVisible(false);
        UpdateHeroTerminalPlacement();
        ArmHeroIdleExpiry();
    }
    internal void CloseFromOwner()
    {
        _keepPrepared = false;
        Close();
    }
    private void OnHeroWindowChanged(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowChangedEventArgs args)
    { if (_heroTerminalOpen) UpdateHeroTerminalPlacement(); }
    private void OnSettingsWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated) ReportSettingsInteractive();
    }
    private void ReportSettingsInteractive()
    {
        if (Application.Current is not App app) return;
        int generation = app.StartupGeneration;
        if (generation <= 0 || generation == _reportedSettingsInteractiveGeneration) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed || generation != app.StartupGeneration || generation == _reportedSettingsInteractiveGeneration ||
                !AppWindow.IsVisible || _settingsDock?.Active != true || _heroSettings?.FirstPaint.IsCompletedSuccessfully != true ||
                _heroSettings.Visibility != Visibility.Visible || !_heroSettings.IsLoaded || !_heroSettings.IsHitTestVisible ||
                _heroSettings.ActualWidth <= 0 || _heroSettings.ActualHeight <= 0) return;
            if (!app.ReportModulePhase("settings-surface", generation, Jinnangdai.Common.Runtime.StartupReadiness.SurfaceReady)) return;
            app.ReportModulePhase("settings-surface", generation, Jinnangdai.Common.Runtime.StartupReadiness.Interactive);
            _reportedSettingsInteractiveGeneration = generation;
        });
    }
    private void OnTerminalDockActivatedInteractively()
    {
        if (Application.Current is not App app) return;
        int generation = app.StartupGeneration;
        if (generation <= 0 || generation == _reportedTerminalInteractiveGeneration) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed || generation != app.StartupGeneration || generation == _reportedTerminalInteractiveGeneration ||
                _statusDock?.IsVisible != true || _heroTerminalSurface?.FirstPaint.IsCompletedSuccessfully != true ||
                _heroTerminalSurface.Visibility != Visibility.Visible || !_heroTerminalSurface.IsLoaded ||
                !_heroTerminalSurface.IsHitTestVisible || _heroTerminalSurface.ActualWidth <= 0 ||
                _heroTerminalSurface.ActualHeight <= 0) return;
            if (!app.ReportModulePhase("terminal-surface", generation, Jinnangdai.Common.Runtime.StartupReadiness.SurfaceReady)) return;
            app.ReportModulePhase("terminal-surface", generation, Jinnangdai.Common.Runtime.StartupReadiness.Interactive);
            _reportedTerminalInteractiveGeneration = generation;
        });
    }
    private void ReportInlineTerminalInteractive(JsonElement message)
    {
        if (!_heroTerminalOpen || !_heroTerminalInline || !AppWindow.IsVisible || _settingsDock?.Active != true ||
            _heroSettings?.FirstPaint.IsCompletedSuccessfully != true || !_heroSettings.IsLoaded || !_heroSettings.IsHitTestVisible ||
            !message.TryGetProperty("revision", out var paintedRevision) || !paintedRevision.TryGetInt32(out int revision) || revision != _heroTerminalOpenRevision ||
            !message.TryGetProperty("width", out var paintedWidth) || !paintedWidth.TryGetDouble(out double width) || !double.IsFinite(width) || width <= 0 || width > _heroSettings.ActualWidth + 1 ||
            !message.TryGetProperty("height", out var paintedHeight) || !paintedHeight.TryGetDouble(out double height) || !double.IsFinite(height) || height <= 0 || height > _heroSettings.ActualHeight + 1) return;
        if (Application.Current is App app && app.StartupGeneration > 0 && _reportedTerminalInteractiveGeneration != app.StartupGeneration)
        {
            int generation = app.StartupGeneration;
            if (!app.ReportModulePhase("terminal-surface", generation, Jinnangdai.Common.Runtime.StartupReadiness.SurfaceReady)) return;
            app.ReportModulePhase("terminal-surface", generation, Jinnangdai.Common.Runtime.StartupReadiness.Interactive);
            _reportedTerminalInteractiveGeneration = generation;
        }
    }
    private void QueueHeroRefresh()
    {
        if (_closed || !_heroReady || _heroRefreshTimer == null) return;
        TryEnqueueHeroUi(() => { if (AppWindow.IsVisible) _heroRefreshTimer?.Start(); });
    }
    private bool TryEnqueueHeroUi(Action callback)
    {
        var dispatcher = _heroDispatcherQueue;
        if (_closed || dispatcher == null) return false;
        try
        {
            return dispatcher.TryEnqueue(() =>
            {
                if (_closed) return;
                try { callback(); }
                catch (COMException error)
                {
                    DiagnosticLog.Write("settings-refresh", $"窗口关闭期间跳过失效的 UI 刷新 · 0x{error.HResult:X8}", level: DiagnosticLevel.Warning);
                }
            });
        }
        catch (COMException error)
        {
            DiagnosticLog.Write("settings-refresh", $"窗口调度器不可用 · 0x{error.HResult:X8}", level: DiagnosticLevel.Warning);
            return false;
        }
    }
    private async void HandleHeroSettingsMessage(JsonElement message)
    {
        if (_closed || !message.TryGetProperty("action", out var actionValue) || actionValue.ValueKind != JsonValueKind.String) return;
        string action = actionValue.GetString()!;
        if (action.StartsWith("plugin.upload.", StringComparison.Ordinal)) { HandlePluginUpload(action, message); return; }
        string Text(string key) => message.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
        string? description = action switch
        {
            "navigate" => "切换设置分类", "control" => "操作设置控件", "dialog" => "回应设置弹窗",
            "account.login" => "从凭据箱发起登录", "account.remove" => "删除已保存凭据",
            "plugin.toggle" => "切换插件启用状态", "plugin.manage" => "管理插件",
            "market.install" => "安装市场插件", "market.uninstall" => "卸载市场插件",
            "market.toggle" => "切换市场插件状态", "market.update" => "检查市场插件更新",
            "plugin.install" or "plugin.install-url" or "plugin.install-upload" => "安装插件", "plugin.apply" => "应用插件设置",
            "settings.retry" => "重试保存", "viewport.mode" or "viewport.scale" or "viewport.handles" => "调整游戏显示设置",
            "terminal.toggle" => "切换运行终端", "terminal.export" => "导出终端日志",
            "terminal.clear" => "清空终端视图", "terminal.view" => "更改终端显示选项", _ => null
        };
        using var record = description == null ? null : new UiOperationRecord(action, description, Text("operationId"));
        using var recordScope = record?.Activate();
        bool exclusive = action is "account.remove" or "plugin.manage" or "plugin.install" or "plugin.install-url" or "plugin.install-upload" or "plugin.apply" or "market.update" or "settings.retry";
        using var operation = exclusive ? _heroOperations.TryBegin(action) : null;
        if (exclusive && operation == null)
        {
            if (action is "plugin.install-url" or "plugin.install-upload") ReplyPluginInstall(Text("operationId"), "已有设置操作正在处理。");
            return;
        }
        if (exclusive) PublishHeroSettings();
        try
        {
            switch (action)
            {
                case "ready":
                    _heroReady = true; _settingsDock?.Enable(true); PublishHeroSettings();
                    while (_heroPendingToasts.TryDequeue(out var toast)) _heroSettings?.Post(new { type = "toast", text = toast.Text, error = toast.Error });
                    return;
                case "terminal.inline-painted":
                    ReportInlineTerminalInteractive(message);
                    return;
                case "navigate":
                    string section = Text("section");
                    if (!new[] { "General", "Appearance", "Accounts", "Experimental", "Plugins", "Performance", "Permissions", "Updates", "Experiments" }.Contains(section) || _heroDialog != null) return;
                    NavigateToSection(section); break;
                case "control":
                    if (!message.TryGetProperty("value", out var value) || (_heroDialogProjection ?? _heroProjection) is not { } projection ||
                        !await projection.ApplyAsync(Text("id"), value)) return;
                    break;
                case "dialog":
                    if (_heroDialogId == null || Text("id") != _heroDialogId) return;
                    _heroDialogResult?.TrySetResult(Text("result") switch { "primary" => ContentDialogResult.Primary, "secondary" => ContentDialogResult.Secondary, _ => ContentDialogResult.None }); break;
                case "account.login":
                    if (_heroAccounts.TryGetValue(Text("id"), out var selected)) RequestOpenAccountInNewTab?.Invoke(selected.Entry, selected.Account);
                    else return;
                    break;
                case "account.remove":
                    if (_heroAccounts.TryGetValue(Text("id"), out var remove))
                    {
                        var confirm = Details("删除保存的凭据", "移除本机保存的这份登录凭据？已打开的游戏继续运行。"); confirm.PrimaryButtonText = "删除"; confirm.CloseButtonText = "取消";
                        if (await ShowSettingsDialogAsync(confirm) == ContentDialogResult.Primary)
                        { if (!_credentials.Remove(remove.Entry, remove.Account)) record?.Fail(); }
                        else return;
                    }
                    else return;
                    break;
                case "plugin.toggle":
                    if (message.TryGetProperty("enabled", out var enabled) && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        string id = Text("id");
                        if (id == ShellMarketplacePlugin.Id)
                        { ShowToast("插件市场已对所有客户端开放。"); }
                        else if (_plugins.ListSummaries().Any(p => p.Id == id)) MutatePlugin(() => _plugins.SetEnabled(id, enabled.GetBoolean()));
                        else return;
                    }
                    else return;
                    break;
                case "plugin.manage":
                    if (!_plugins.ListSummaries().Any(p => p.Id == Text("id"))) return;
                    await ManageCustomAsync(Text("id")); break;
                case "plugin.install":
                    var file = ScriptFilePicker.Pick(WinRT.Interop.WindowNative.GetWindowHandle(this));
                    if (file == null) return;
                    await InstallCustomAsync(file); break;
                case "plugin.install-upload":
                case "plugin.install-url":
                    string? installError;
                    if (action == "plugin.install-url")
                    {
                        installError = Uri.TryCreate(Text("url"), UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Port == 443 && uri.UserInfo.Length == 0
                            ? await InstallCustomAsync(uri.AbsoluteUri) : "请输入使用标准端口的 HTTPS 脚本链接。";
                    }
                    else if (_pluginUpload is { } upload && upload.Id == Text("uploadId") && upload.Offset == upload.Length)
                    {
                        _pluginUpload = null;
                        try { installError = await InstallCustomAsync(upload.Path); }
                        finally { Jinnangdai.Common.Runtime.TemporaryWorkspace.Release(upload.Path); }
                    }
                    else installError = "脚本文件传输不完整，请重试。";
                    if (installError != null) record?.Fail();
                    ReplyPluginInstall(Text("operationId"), installError);
                    break;
                case "plugin.apply": await ApplyPluginsAsync(); break;
                case "market.install":
                case "market.uninstall":
                case "market.toggle":
                    var catalog = _marketplace.Read();
                    string marketId = Text("id");
                    if (!catalog.Plugins.TryGetValue(marketId, out var marketPlugin) ||
                        !message.TryGetProperty("revision", out var marketRevision) || !marketRevision.TryGetInt64(out long revision) ||
                        revision != catalog.Revision)
                    {
                        ShowToast("插件状态已更新，请重试。", true);
                        break;
                    }
                    if (action == "market.toggle" && message.TryGetProperty("enabled", out var marketEnabled) &&
                        marketEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        _marketplace.SetEnabled(marketId, marketEnabled.GetBoolean(), revision);
                    else if (action == "market.install" && marketPlugin.Available) _marketplace.SetInstalled(marketId, true, revision);
                    else if (action == "market.uninstall") _marketplace.SetInstalled(marketId, false, revision);
                    ShowToast("已保存并同步至游戏页面。需要重载的插件会显示待应用。");
                    break;
                case "market.update":
                    if (_builtInUpdates == null) { ShowToast("更新服务尚未就绪，请重试。", true); break; }
                    await _builtInUpdates.CheckAndDownloadAsync(true, _lifetime.Token);
                    if (!_closed) ShowToast(_builtInUpdates.ComponentSnapshots.Any(c => c.Phase == "error")
                        ? "部分组件检查失败，可在更新与关于重试。" : "更新检查完成。新版已准备时，可选择应用并重载。");
                    break;
                case "market.open": RequestOpenGame?.Invoke(); break;
                case "settings.retry":
                    bool saved = _settings.Save();
                    bool credentialsSaved = _credentials.RetryPending();
                    if (!saved || !credentialsSaved) record?.Fail();
                    break;
                case "terminal.toggle":
                    int terminalRevision = ++_heroTerminalOpenRevision;
                    _heroTerminalOpen = !_heroTerminalOpen;
                    if (_heroTerminalOpen && CanDockHeroTerminal()) await WaitForHeroTerminalAsync(terminalRevision);
                    if (_closed || terminalRevision != _heroTerminalOpenRevision) return;
                    UpdateHeroTerminalPlacement(); PublishHeroOutput(true); break;
                case "terminal.clear":
                    _heroOutputCursor = DiagnosticLog.OutputSequence;
                    _heroTerminalHistory.Clear(); PublishHeroOutput(true); break;
                case "terminal.view":
                    if (message.TryGetProperty("query", out var query) && query.ValueKind == JsonValueKind.String) _heroTerminalQuery = (query.GetString() ?? "")[..Math.Min(query.GetString()?.Length ?? 0, 256)];
                    string source = Text("source");
                    if (message.TryGetProperty("source", out _) && source is "" or "Client" or "Daxiaochao" or "Jinnangdai" or "CustomPlugin" or "ChannelProtocol") _heroTerminalSource = source;
                    string level = Text("level"), slot = Text("slot");
                    if (message.TryGetProperty("level", out _) && level is "" or "INFO" or "OK" or "WARN" or "ERROR") _heroTerminalLevel = level;
                    if (message.TryGetProperty("slot", out _) && (slot == "" || int.TryParse(slot, out int slotNumber) && slotNumber > 0)) _heroTerminalSlot = slot;
                    if (message.TryGetProperty("diagnostics", out var diagnostics) && diagnostics.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        MainWindow.SetScriptDiagnostics(diagnostics.GetBoolean());
                    if (message.TryGetProperty("paused", out var paused) && paused.ValueKind is JsonValueKind.True or JsonValueKind.False) _heroTerminalPaused = paused.GetBoolean();
                    if (message.TryGetProperty("errors", out var errors) && errors.ValueKind is JsonValueKind.True or JsonValueKind.False) _heroTerminalErrors = errors.GetBoolean();
                    if (message.TryGetProperty("follow", out var follow) && follow.ValueKind is JsonValueKind.True or JsonValueKind.False) _heroTerminalFollow = follow.GetBoolean();
                    UpdateHeroTerminalPlacement(); PublishHeroTerminalState(); break;
                case "terminal.export": ShowToast("日志已导出到：" + DiagnosticLog.Export()); break;
                case "viewport.mode":
                    if (message.TryGetProperty("value", out var mode) && mode.TryGetInt32(out int modeNumber) && modeNumber is >= 0 and <= 2)
                    {
                        CancelHeroViewportPreview();
                        _settings.SetExperimentalGameViewportMode((Jinnangdai.Common.Models.GameViewportMode)modeNumber);
                    }
                    else return;
                    break;
                case "viewport.scale":
                    if (_settings.Current.GameViewportMode != Jinnangdai.Common.Models.GameViewportMode.Manual) return;
                    if (message.TryGetProperty("value", out var percent) && percent.TryGetDouble(out var scale) && double.IsFinite(scale))
                    {
                        CancelHeroViewportPreview();
                        _settings.SetExperimentalGameViewportScale(Math.Clamp(scale, 25, 150) / 100);
                    }
                    else return;
                    break;
                case "viewport.previewScale":
                    if (_currentSection != "Experimental" || !AppWindow.IsVisible || _settings.Current.GameViewportMode != Jinnangdai.Common.Models.GameViewportMode.Manual) return;
                    if (message.TryGetProperty("value", out var previewPercent) && previewPercent.TryGetDouble(out var previewScale) && double.IsFinite(previewScale))
                    {
                        _heroViewportPreviewActive = true;
                        _settings.PreviewExperimentalGameViewportScale(Math.Clamp(previewScale, 25, 150) / 100);
                    }
                    else return;
                    break;
                case "viewport.handles":
                    if (_settings.Current.GameViewportMode != Jinnangdai.Common.Models.GameViewportMode.Manual) return;
                    if (message.TryGetProperty("value", out var handles) && handles.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        _settings.SetGameViewportHandlesVisible(handles.GetBoolean());
                    else return;
                    break;
                default: if (_settingsDock?.Handle(action, message) != true) return; break;
            }
            if ((action is "control" or "viewport.mode" or "viewport.scale" or "viewport.handles") && _settings.LastPersistenceError != null) record?.Fail();
            record?.Complete(_closed ? OperationResult.Cancelled : OperationResult.Success);
            if (action != "viewport.previewScale") PublishHeroSettings();
        }
        catch (OperationCanceledException) { record?.Complete(OperationResult.Cancelled); }
        catch (Exception ex)
        {
            record?.Complete(OperationResult.Failure);
            if (action is "plugin.install-url" or "plugin.install-upload") ReplyPluginInstall(Text("operationId"), ex.Message);
            ShowToast("操作未完成：" + ex.Message, true);
        }
        finally
        {
            operation?.Dispose();
            if (exclusive) PublishHeroSettings();
        }
    }
    private void PublishHeroSettings()
    {
        if (_closed || !_heroReady || _heroSettings == null) return;
        PublishHeroTerminalState();
        var accounts = new List<object>();
        if (_currentSection == "Accounts")
        {
            _heroAccounts.Clear();
            foreach (var (entryId, summaries) in _credentials.ListAllSummaries(verifiedOnly: true))
            foreach (var account in summaries)
            {
                string id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(entryId + "\0" + account.Account)));
                _heroAccounts[id] = (entryId, account.Account);
                accounts.Add(new { id, nick = string.IsNullOrWhiteSpace(account.Nick) ? "未获取昵称" : account.Nick,
                    channel = EntriesManager.GetChipLabel(entryId, account.Provider.Length == 0 ? null : account.Provider), lastUsedAt = account.LastUsedAt,
                    kind = string.IsNullOrEmpty(account.Provider) ? "password" : "authorization" });
            }
        }
        var versions = new List<object>();
        var componentUpdates = _currentSection == "Updates" ? CoreApp.Current?.BuiltInPluginUpdates.ComponentSnapshots
            .Select(component => new { component = component.Component, bundledVersion = component.BundledVersion,
                availableVersion = component.AvailableVersion, latestVersion = component.LatestVersion, phase = component.Phase, error = component.Error,
                runningVersions = component.RunningVersions }).ToArray() : null;
        if (_currentSection == "Updates")
        {
            versions.Add(new { name = ".NET 运行时", version = Environment.Version.ToString(), detail = "客户端托管运行时" });
            versions.Add(new { name = "WebView2", version = _heroSettings.Core?.Environment?.BrowserVersionString, detail = "设置页渲染运行时" });
            if (CoreApp.Current?.Injector is { } injector)
            {
                versions.Add(new { name = "锦囊袋", version = injector.BundledRuntimeVersion, detail = "随客户端内置" });
                versions.Add(new { name = "小抄", version = injector.BundledDaxiaochaoVersion, detail = "随客户端内置" });
            }
        }
        _heroSettings.Post(new { type = "state", section = _currentSection, version = _settings.ClientVersion, versions,
            componentUpdates,
            slotSnapshot = _runtimeSlotSnapshot,
            dockEnabled = _settingsDock?.Enabled == true, windowMaximized = _settingsDock?.Maximized == true, windowActive = _settingsDock?.Active != false,
            theme = _settings.Current.UiThemeMode, animations = _settings.Current.UiAnimationsEnabled,
            nodes = _heroProjection?.Read(ContentPanel, n => !ReferenceEquals(n, _accountsEmpty) && !ReferenceEquals(n, _customEmpty) &&
                !ReferenceEquals(n, _nativePluginInstall) && !ReferenceEquals(n, _builtInUpdateStatusPanel)) ?? [], accounts,
            plugins = _currentSection == "Plugins" ? _plugins.ListSummaries().Select(p => new { id = p.Id, name = p.Name, version = p.Version,
                enabled = p.Enabled, source = p.Source, note = p.Note, status = RuntimeState(p.Id, p.Enabled, p.Version) }).ToArray() : [],
            marketAvailable = true, marketEnabled = true,
            market = _currentSection == "Plugins" ? ReadMarketplaceProjection() : null,
            status = _credentials.LastPersistenceError ?? _settings.LastPersistenceError ?? (_settings.HasPendingSave ? "正在保存…" : _settings.Persistence.Phase == "defaults" ? "当前使用默认设置" : "所有更改已保存到本机"),
            persistencePhase = _credentials.LastPersistenceError != null ? "failed" : _settings.Persistence.Phase, savedAt = _settings.Persistence.SavedAt?.ToString("O"),
            busyAction = _heroOperations.ActiveAction,
            viewport = _currentSection == "Experimental" ? new { mode = (int)_settings.Current.GameViewportMode,
                percent = _settings.Current.ExperimentalGameViewportScale * 100, handles = _settings.Current.GameViewportHandlesVisible } : null,
            terminalView = HeroTerminalView(),
            warningCount = DiagnosticLog.WarningCount,
            terminalRevision = _heroTerminalOpenRevision,
            // A cold/offscreen host is not an opened dock. Do not announce the
            // visible state until its single preparation/first-paint gate ends.
            terminal = !_heroTerminalOpen ? "closed" : _heroTerminalInline ? "inline" :
                _heroTerminalSurface?.FirstPaint.IsCompletedSuccessfully == true ? "docked" : "closed",
            pages = PluginWorkspace.Current.Pages.Select(p => new { id = p.Id, title = p.Title }).ToArray(),
            dialog = _heroDialog == null ? null : new { id = _heroDialogId, title = _heroDialog.Title?.ToString() ?? "", nodes = _heroDialog.Content is FrameworkElement content ? new[] { _heroDialogProjection?.Read(content) }.OfType<SettingsWebProjection.Node>().ToArray() : [],
                primary = _heroDialog.PrimaryButtonText, secondary = _heroDialog.SecondaryButtonText, close = _heroDialog.CloseButtonText } });
    }
    private Task<ContentDialogResult> ShowHeroDialogAsync(ContentDialog dialog)
    {
        if (_heroDialogResult != null) return Task.FromResult(ContentDialogResult.None);
        _heroDialog = dialog; _heroDialogId = Guid.NewGuid().ToString("N"); _heroDialogProjection = new(QueueHeroRefresh);
        _heroDialogResult = new(TaskCreationOptions.RunContinuationsAsynchronously); PublishHeroSettings();
        return CompleteHeroDialogAsync(_heroDialogResult.Task);
    }
    private async Task<ContentDialogResult> CompleteHeroDialogAsync(Task<ContentDialogResult> task)
    {
        try { return await task; }
        finally { _heroDialog = null; _heroDialogId = null; _heroDialogResult = null; _heroDialogProjection?.Dispose(); _heroDialogProjection = null; QueueHeroRefresh(); }
    }
    private bool CanDockHeroTerminal()
    {
        var display = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
        var work = display?.WorkArea;
        double scale = Math.Max(1, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0);
        return work is { } area && Jinnangdai.Common.Presentation.TerminalDockPlacement.Below(
            SettingsTerminalDock.VisibleBounds(this), new(area.X, area.Y, area.Width, area.Height), scale) != null;
    }

    private void UpdateHeroTerminalPlacement()
    {
        if (_closed) return;
        bool oldInline = _heroTerminalInline;
        bool visible = AppWindow.IsVisible && AppWindow.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized };
        bool dock = _heroTerminalOpen && visible && CanDockHeroTerminal();
        if (dock)
        {
            EnsureHeroTerminal();
            _statusDock?.SetExpanded(true);
        }
        else _statusDock?.SetExpanded(false);
        _heroTerminalInline = _heroTerminalOpen && (!dock || _heroTerminalSurface?.FirstPaint.IsCompletedSuccessfully != true);
        if (visible) _heroOutputTimer?.Start(); else _heroOutputTimer?.Stop();
        if (oldInline != _heroTerminalInline) { QueueHeroRefresh(); PublishHeroOutput(true); }
        else PublishHeroOutput();
    }
    internal Task PrepareHeroTerminalAsync(CancellationToken cancellation = default)
    {
        EnsureHeroTerminal();
        return _statusDock!.PrepareAsync(_heroTerminalSurface!.FirstPaint, cancellation);
    }
    private async Task WaitForHeroTerminalAsync(int revision)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try { await PrepareHeroTerminalAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            if (_closed || revision != _heroTerminalOpenRevision) return;
            _heroTerminalOpen = false;
            if (!_lifetime.IsCancellationRequested) ShowToast("运行终端准备超时，请重试。", true);
        }
        catch (Exception error)
        {
            DiagnosticLog.Write("terminal-first-show", error.GetType().Name);
            if (_closed || revision != _heroTerminalOpenRevision) return;
            _heroTerminalOpen = false;
            ShowToast("运行终端暂时无法打开，请重试。", true);
        }
    }
    private void EnsureHeroTerminal()
    {
        if (_heroTerminalSurface != null) return;
        var surface = _heroTerminalSurface = new HeroWebSurface("terminal");
        surface.Message += HandleHeroTerminalMessage;
        surface.Painted += () =>
        {
            if (!_closed && ReferenceEquals(_heroTerminalSurface, surface)) UpdateHeroTerminalPlacement();
        };
        surface.Failed += error =>
        {
            ShowToast(error, true);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_closed || !ReferenceEquals(_heroTerminalSurface, surface)) return;
                _heroTerminalOpen = _heroTerminalReady = false;
                _statusDock?.Dispose(); _statusDock = null; _heroTerminalSurface = null;
                QueueHeroRefresh();
            });
        };
        _statusDock = new SettingsTerminalDock(this, surface, insufficient =>
        {
            if (!insufficient) _heroTerminalOpen = false;
            UpdateHeroTerminalPlacement();
            QueueHeroRefresh();
        });
        _statusDock.InteractiveActivated += OnTerminalDockActivatedInteractively;
    }
    private void HandleHeroTerminalMessage(JsonElement message)
    {
        if (_closed || !message.TryGetProperty("action", out var action)) return;
        if (action.GetString() == "ready") { _heroTerminalReady = true; PublishHeroTerminalState(); PublishHeroOutput(true); }
        else HandleHeroSettingsMessage(message);
    }
    private void PublishHeroTerminalState()
    {
        if (!_heroTerminalReady) return;
        _heroTerminalSurface?.Post(new { type = "state", theme = _settings.Current.UiThemeMode, animations = _settings.Current.UiAnimationsEnabled,
            terminalView = HeroTerminalView() });
    }
    private void PublishHeroOutput(bool reset = false)
    {
        if (!_heroReady || !_heroTerminalOpen) return;
        var surface = _heroTerminalInline ? _heroSettings : _heroTerminalReady ? _heroTerminalSurface : null;
        if (surface == null) return;
        HeroOutputLine[] added = [];
        if (!_heroTerminalPaused)
        {
            var batch = DiagnosticLog.ReadOutput(_heroOutputCursor); _heroOutputCursor = batch.Cursor;
            added = batch.Entries.Select(e => new HeroOutputLine(e.Sequence, e.Time.ToString("HH:mm:ss.fff"), e.LevelLabel,
            RuntimeLogPresentation.Group(e.Category), RuntimeLogPresentation.Message(e, false), e.Operation?.Source.ToString() ?? "Client",
                e.Operation?.Action, e.Operation?.Result.ToString(), e.Operation?.DisplaySlot)).ToArray();
            if (batch.Dropped > 0)
                added = [new(_heroOutputCursor - batch.Entries.Length, DateTime.Now.ToString("HH:mm:ss.fff"), "WARN", "终端",
                    $"有 {batch.Dropped} 条较早记录已滚出实时缓冲区，可导出诊断查看。", null, null, null, null), ..added];
            _heroTerminalHistory.AddRange(added);
            if (_heroTerminalHistory.Count > 400) _heroTerminalHistory.RemoveRange(0, _heroTerminalHistory.Count - 400);
        }
        surface.Post(new { type = "operation-counts", counts = DiagnosticLog.OperationCounts });
        if (reset || added.Length > 0) surface.Post(new { type = "output", reset, lines = reset ? _heroTerminalHistory.ToArray() : added });
    }
    private void CancelHeroViewportPreview()
    {
        if (!_heroViewportPreviewActive) return;
        _heroViewportPreviewActive = false;
        _settings.CancelExperimentalGameViewportScalePreview();
    }

    private void CloseHeroSettings()
    {
        CancelHeroViewportPreview();
        ReleasePluginUpload();
        if (_heroIdleExpiry != null)
        {
            _heroIdleExpiry.Stop();
            _heroIdleExpiry.Tick -= OnHeroIdleExpired;
            _heroIdleExpiry = null;
        }
        _heroHiddenSince = 0;
        _heroPrepareLease++;
        _heroPrepareCancellation?.Cancel();
        _heroPrepareCancellation?.Dispose();
        _heroPrepareCancellation = null;
        if (_heroPrepareExpiry != null)
        {
            _heroPrepareExpiry.Stop();
            if (_heroPrepareTick != null) _heroPrepareExpiry.Tick -= _heroPrepareTick;
            _heroPrepareExpiry = null; _heroPrepareTick = null;
        }
        AppWindow.Changed -= OnHeroWindowChanged;
        AppWindow.Closing -= OnHeroSettingsClosing;
        if (_heroRefreshTimer is { } refresh)
        { refresh.Stop(); refresh.Tick -= OnHeroRefreshTick; _heroRefreshTimer = null; }
        if (_heroOutputTimer is { } output)
        { output.Stop(); output.Tick -= OnHeroOutputTick; _heroOutputTimer = null; }
        _heroDialogResult?.TrySetResult(ContentDialogResult.None);
        _heroProjection?.Dispose(); _heroDialogProjection?.Dispose(); _heroAccounts.Clear();
        _heroTerminalHistory.Clear();
        _heroTerminalSurface?.Dispose(); _heroTerminalSurface = null;
        _settingsDock?.Dispose(); _settingsDock = null;
        if (_heroSettings is { } settings)
        { settings.Dispose(); SettingsRoot.Children.Remove(settings); _heroSettings = null; }
    }
}
