using System.Text.Json;
using System.Runtime.InteropServices;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

internal sealed class ClientUpdateWindow : Window
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(nint window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    private readonly ClientUpdateSession _session;
    private readonly Grid _root = new();
    private readonly WindowDockController _dock;
    private HeroWebSurface? _surface;
    private TextBlock? _fallbackStatus;
    private bool _closed, _ready, _exit;
    private bool _confirmClose, _nativeClosePrompt, _cancelAndClose;
    private volatile bool _visible;
    private int _refreshQueued;
    private int _presentation;
    private Windows.Graphics.RectInt32? _preparedBounds;
    internal ClientUpdateSession Session => _session;
    internal Task FirstPaint => _surface?.FirstPaint ?? Task.CompletedTask;
#if DEBUG || UPDATE_WINDOW_SMOKE
    internal HeroWebSurface? SmokeSurface => _surface;
    internal void SmokeSurfaceFailure() => ShowFallback("injected surface failure");
    internal void SmokeReloadSurface() => LoadSurface();
#endif
    internal ClientUpdateWindow(ClientUpdateSession session)
    {
        _session = session; Title = "锦囊妙计 · 客户端更新"; Content = _root;
        AppThemeService.Register(this);
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = Math.Max(1, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0);
        int width = Math.Min(work.Width, (int)Math.Round(680 * scale)), height = Math.Min(work.Height, (int)Math.Round(700 * scale));
        AppWindow.MoveAndResize(new(work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2, width, height));
        string icon = Path.Combine(AppContext.BaseDirectory, "icon.ico"); if (File.Exists(icon)) AppWindow.SetIcon(icon);
        _dock = new(this, RequestClose, QueueRefresh);
        AppWindow.Closing += OnClosing;
        Closed += OnClosed;
#if DEBUG || UPDATE_WINDOW_SMOKE
        Activated += (_, args) => UpdateActivationTrace.Record("update.activated", this, detail: args.WindowActivationState.ToString());
#endif
        _session.Changed += QueueRefresh;
        SettingsService.Instance.SettingsChanged += OnSettingsChanged;
        LoadSurface();
    }
    internal void ShowProgress(Window? activationSource = null)
    {
        UpdateActivationTrace.Record("update.show.before", this, activationSource, $"closed={_closed}");
        if (_closed) return;
        nint source = activationSource == null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(activationSource);
        bool transferForeground = source != 0 && GetForegroundWindow() == source;
        UpdateActivationTrace.Record("update.show.source-decision", this, activationSource, $"transfer={transferForeground}");
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        _presentation++;
        _visible = true;
        if (_preparedBounds is { } bounds)
        {
            _preparedBounds = null;
            AppWindow.MoveAndResize(bounds);
        }
        _surface?.SetHostVisible(true);
        AppWindow.IsShownInSwitchers = true; Activate();
        UpdateActivationTrace.Record("update.show.after-activate", this, activationSource);
        if (transferForeground)
        {
            nint target = WinRT.Interop.WindowNative.GetWindowHandle(this);
            BringWindowToTop(target);
            SetForegroundWindow(target);
        }
        Publish();
        UpdateActivationTrace.Record("update.show.after", this, activationSource);
    }
    internal async Task PrepareAsync(CancellationToken cancellation)
    {
        if (_closed || _visible || FirstPaint.IsCompletedSuccessfully) return;
        _preparedBounds = new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        AppWindow.IsShownInSwitchers = false;
        AppWindow.MoveAndResize(new(-20000, -20000, 64, 64));
        AppWindow.Show(false);
        try { await FirstPaint.WaitAsync(cancellation); }
        finally
        {
            if (!_closed && !_visible)
            {
                AppWindow.Hide();
                _surface?.SetHostVisible(false);
                AppWindow.IsShownInSwitchers = false;
            }
        }
    }
    internal void HideProgress()
    {
        UpdateActivationTrace.Record("update.hide.before", this);
        if (_closed) return;
        // No session cancellation, disposal or subscription changes here.
        _confirmClose = false;
        _visible = false; AppWindow.Hide(); AppWindow.IsShownInSwitchers = false;
        _surface?.SetHostVisible(false);
        UpdateActivationTrace.Record("update.hide.after", this);
    }
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    { UpdateActivationTrace.Record("update.closing", this, detail: $"exit={_exit}"); if (!_exit) { args.Cancel = true; RequestClose(); } }

    private void RequestClose()
    {
        if (_closed || _cancelAndClose || _session.Snapshot.Phase == "installing") return;
        if (_session.Snapshot.Phase is not ("downloading" or "verifying" or "cancelling"))
        { HideProgress(); return; }
        _confirmClose = true;
        if (_ready) Publish();
        else _ = ConfirmNativeCloseAsync();
    }

    private async Task ConfirmNativeCloseAsync()
    {
        if (_nativeClosePrompt || _root.XamlRoot == null) return;
        _nativeClosePrompt = true;
        try
        {
            var prompt = new ContentDialog { XamlRoot = _root.XamlRoot, Title = "取消下载并关闭更新窗口？",
                Content = "继续下载会保留此窗口。取消后清理本次临时文件，游戏窗口继续运行。",
                PrimaryButtonText = "继续下载", SecondaryButtonText = "取消下载并关闭",
                DefaultButton = ContentDialogButton.Primary };
            if (await prompt.ShowAsync() == ContentDialogResult.Secondary)
                await CancelAndCloseAsync(_session.Snapshot.Revision);
            else _confirmClose = false;
        }
        finally { _nativeClosePrompt = false; }
    }

    private async Task CancelAndCloseAsync(long revision)
    {
        if (_closed || !_confirmClose || _cancelAndClose || revision != _session.Snapshot.Revision) { Publish(); return; }
        _cancelAndClose = true;
        try
        {
            if (_session.Snapshot.Phase is "downloading" or "verifying")
                await _session.CancelDownloadAndWaitAsync(revision);
            if (!_closed && _session.Snapshot.Phase is not ("installing" or "cancelling")) HideProgress();
        }
        finally { _cancelAndClose = false; if (!_closed) Publish(); }
    }
    private void OnSettingsChanged(ShellSettings settings) => QueueRefresh();
    private void QueueRefresh()
    {
        if (_closed || !_visible || Interlocked.Exchange(ref _refreshQueued, 1) != 0) return;
        if (!DispatcherQueue.TryEnqueue(() => { Interlocked.Exchange(ref _refreshQueued, 0); if (!_closed && AppWindow.IsVisible) Publish(); }))
            Interlocked.Exchange(ref _refreshQueued, 0);
    }
    private void Publish()
    {
        if (_closed) return;
        var state = _session.Snapshot;
        if (_fallbackStatus != null) _fallbackStatus.Text = state.Message;
        if (!_ready) return;
        var settings = SettingsService.Instance.Current;
        _surface?.Post(new { type = "state", theme = settings.UiThemeMode, animations = settings.UiAnimationsEnabled,
            version = SettingsService.Instance.ClientVersion, updatePresentation = _presentation, updateCloseRequested = _confirmClose, dockEnabled = _dock.Enabled, windowMaximized = _dock.Maximized, windowActive = _dock.Active,
            update = new { revision = state.Revision, phase = state.Phase, channel = (int)state.Channel, progress = state.Progress,
                message = state.Message, failedAction = state.FailedAction, version = state.Offer?.Version, notes = state.Offer?.Notes,
                bytes = state.DownloadedBytes, totalBytes = state.TotalBytes, bytesPerSecond = state.BytesPerSecond, indeterminate = state.Indeterminate,
                installer = state.Offer?.Installer, hasOffer = state.Offer != null } });
    }
    private void LoadSurface()
    {
        _ready = false; _fallbackStatus = null;
        _surface?.Dispose(); _root.Children.Clear();
        var surface = _surface = new HeroWebSurface("update");
        surface.Message += Handle;
        surface.Failed += error => DispatcherQueue.TryEnqueue(() => { if (!_closed && ReferenceEquals(_surface, surface)) ShowFallback(error); });
        _root.Children.Add(surface);
    }
    private void ShowFallback(string error)
    {
        _ready = false; _dock.Enable(false); _surface?.Dispose(); _surface = null; _root.Children.Clear();
        var panel = new StackPanel { Spacing = 16, Margin = new(24) };
        panel.Children.Add(new TextBlock { Text = "更新界面中断；后台任务仍由应用持有。" + error, TextWrapping = TextWrapping.Wrap });
        _fallbackStatus = new TextBlock { TextWrapping = TextWrapping.Wrap }; panel.Children.Add(_fallbackStatus);
        var retry = new Button { Content = "重新加载更新界面" }; retry.Click += (_, _) => LoadSurface(); panel.Children.Add(retry);
        var cancel = new Button { Content = "取消下载" }; cancel.Click += (_, _) => _session.CancelDownload(_session.Snapshot.Revision); panel.Children.Add(cancel);
        var close = new Button { Content = "关闭更新窗口" }; close.Click += (_, _) => RequestClose(); panel.Children.Add(close);
        _root.Children.Add(panel); Publish();
    }
    private async void Handle(JsonElement message)
    {
        if (_closed || !message.TryGetProperty("action", out var property) || property.ValueKind != JsonValueKind.String) return;
        string action = property.GetString()!;
        if (action == "ready") { _ready = true; _dock.Enable(true); Publish(); return; }
        if (action == "update.close") { RequestClose(); return; }
        if (action == "update.continue") { _confirmClose = false; Publish(); return; }
        if (_dock.Handle(action, message)) return;
        if (!message.TryGetProperty("revision", out var revision) || revision.ValueKind != JsonValueKind.Number || !revision.TryGetInt64(out long expected) || expected != _session.Snapshot.Revision) { Publish(); return; }
        try
        {
            switch (action)
            {
                case "update.channel":
                    if (message.TryGetProperty("channel", out var channel) && channel.TryGetInt32(out int number) &&
                        _session.SetChannel((ClientUpdateChannel)number, expected)) SettingsService.Instance.SetClientUpdateChannel((ClientUpdateChannel)number);
                    break;
                case "update.check": await _session.CheckAsync(expected); break;
                case "update.download": await _session.DownloadAsync(expected); break;
                case "update.cancel": _session.CancelDownload(expected); break;
                case "update.install": await _session.InstallAsync(expected); break;
                case "update.cancel-close": await CancelAndCloseAsync(expected); break;
            }
        }
        catch (Exception ex) { Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("update-window", ex.ToString()); }
        finally { Publish(); }
    }
    internal void CloseForExit() { if (_closed) return; _exit = true; Close(); }
    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;
        _session.Changed -= QueueRefresh; SettingsService.Instance.SettingsChanged -= OnSettingsChanged;
        AppWindow.Closing -= OnClosing; Closed -= OnClosed;
        _dock.Dispose(); _surface?.Dispose(); _surface = null;
    }
}
