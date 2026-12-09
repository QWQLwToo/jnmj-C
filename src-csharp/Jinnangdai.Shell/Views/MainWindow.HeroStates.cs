using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private sealed record HeroMainState(string id, string kind, string title, string text, string status = "",
        string image = "", bool retry = false, bool safeRetry = false, bool diagnostics = false,
        bool loading = false, bool confirmed = false, double width = 460, double height = 500);
    private readonly List<(DependencyObject Owner, DependencyProperty Property, long Token)> _heroStateWatches = new();
    private HeroMainState? _heroMainState;
    private string? _heroExitingId;
    private TaskCompletionSource<bool>? _heroCloseConfirmation;
    private string _heroStateSignature = "", _heroStateId = "", _heroQrPayload = "", _heroQrImage = "";
    private Grid? _heroWebOriginalParent;
    private bool _heroStatesEnabled = true;
    private long _heroStateSequence;

    private void InitializeHeroStates()
    {
        void Watch(DependencyObject owner, DependencyProperty property)
        { _heroStateWatches.Add((owner, property, owner.RegisterPropertyChangedCallback(property, (_, _) => QueueHeroTabs()))); }
        foreach (var element in new UIElement[] { LoadingOverlay, QrLoginOverlay, WebSheetOverlay, BtnLoadingRetry,
            BtnSafeRetry, BtnFailureDiagnostics, QrLoadingPanel, ImgQrCode, QrConfirmedPanel, BtnQrRetry,
            WebSheetLoadingPanel, WebSheetProgressBar, BtnWebSheetRetry }) Watch(element, UIElement.VisibilityProperty);
        foreach (var text in new[] { TxtLoadingEntry, TxtLoadingStage, TxtQrProvider, TxtQrStage, TxtQrSubStage,
            TxtQrErrorMsg, TxtWebSheetTitle, TxtWebSheetLoadingMsg }) Watch(text, TextBlock.TextProperty);
        Watch(ImgQrCode, Image.SourceProperty);
        ShellRoot.SizeChanged += OnHeroMainSizeChanged;
        // The native controls remain the backing state of the existing login
        // state machine. Only the encrypted local React document displays it.
        foreach (var overlay in new[] { LoadingOverlay, QrLoginOverlay, WebSheetOverlay })
        { overlay.Clip = new RectangleGeometry { Rect = new(0, 0, 0, 0) }; overlay.IsHitTestVisible = false; }
        LoadingRing.IsActive = false; WebSheetProgressBar.IsIndeterminate = false;
        foreach (var ring in QrLoadingPanel.Children.Concat(WebSheetLoadingPanel.Children).OfType<ProgressRing>()) ring.IsActive = false;
        _heroWebOriginalParent = ((Grid)WebSheetContainer.Child).Children.OfType<Grid>().First(grid => grid.Children.Contains(WebSheetHost));
        _heroWebOriginalParent.Children.Remove(WebSheetHost);
        Grid.SetRow(WebSheetHost, 0); Grid.SetRowSpan(WebSheetHost, 2); Canvas.SetZIndex(WebSheetHost, 10);
        WebSheetHost.HorizontalAlignment = HorizontalAlignment.Left; WebSheetHost.VerticalAlignment = VerticalAlignment.Top;
        WebSheetHost.Visibility = Visibility.Collapsed;
        ShellRoot.Children.Add(WebSheetHost);
        Closed += (_, _) => DisposeHeroStates();
    }
    private void OnHeroMainSizeChanged(object sender, SizeChangedEventArgs args)
    {
        // Do not leave the old native viewport over the dialog's buttons during resize.
        if (_heroMainState?.kind == "web") WebSheetHost.Visibility = Visibility.Collapsed;
        QueueHeroTabs();
    }
    private static bool Shown(UIElement element) => element.Visibility == Visibility.Visible;
    private string HeroQrImage()
    {
        string payload = _activeTab?.LastQrState is { } state && state.TryGetProperty("qr", out var qr) && qr.ValueKind == JsonValueKind.String ? qr.GetString() ?? "" : "";
        if (payload == _heroQrPayload) return _heroQrImage;
        _heroQrPayload = payload; _heroQrImage = "";
        if (QrPayloadDecoder.TryDecode(payload, out var bytes, out bool svg, out _))
            _heroQrImage = "data:" + (svg ? "image/svg+xml" : "image/png") + ";base64," + Convert.ToBase64String(bytes);
        return _heroQrImage;
    }
    private HeroMainState? BuildHeroMainState()
    {
        if (!_heroStatesEnabled) return null;
        string kind = _heroCloseConfirmation != null ? "close" : _popups?.Presented is { Surface.Failure.Length: > 0 } or { Surface.IsLoading: true } ? "popup"
            : _popups?.Presented != null ? "" : Shown(WebSheetOverlay) ? "web" : Shown(QrLoginOverlay) ? "qr"
            : Shown(LoadingOverlay) ? "loading" : "";
        string signature = $"{kind}:{_activeTab?.Id}:{_activeTab?.LoginRequest}:{_activeTab?.QrRenderVersion}:{_webSheetTab?.ActiveWebUrlRequestId}:{_heroCloseConfirmation?.GetHashCode()}:{_popups?.Presented?.GetHashCode()}";
        if (signature != _heroStateSignature)
        { _heroStateSignature = signature; _heroStateId = (++_heroStateSequence).ToString(System.Globalization.CultureInfo.InvariantCulture); WebSheetHost.Visibility = Visibility.Collapsed; }
        return kind switch
        {
            "close" => new(_heroStateId, kind, "关闭此窗口？", $"此窗口的 {_tabs.Count} 个账号页面将关闭，账号资料和标签记录会保留。" +
                (LiveWindows.Count == 1 && Helpers.ClientUpdateWindows.HasActiveWork ? "这是最后一个主窗口，退出会停止后台更新任务。若希望继续更新，请取消并隐藏更新窗口。" : "")),
            "popup" => new(_heroStateId, kind, _popups!.Presented!.Surface.IsLoading ? "正在打开渠道网页" : "渠道网页未能加载",
                _popups.Presented.Surface.IsLoading ? "正在连接，请稍候…" : _popups.Presented.Surface.Failure,
                retry: !_popups.Presented.Surface.IsLoading, loading: _popups.Presented.Surface.IsLoading),
            "loading" => new(_heroStateId, kind, TxtLoadingEntry.Text, TxtLoadingStage.Text,
                retry: Shown(BtnLoadingRetry), safeRetry: Shown(BtnSafeRetry), diagnostics: Shown(BtnFailureDiagnostics), loading: !Shown(BtnLoadingRetry)),
            "qr" => new(_heroStateId, kind, TxtQrProvider.Text, Shown(BtnQrRetry) ? TxtQrErrorMsg.Text : TxtQrSubStage.Text,
                TxtQrStage.Text, Shown(ImgQrCode) ? HeroQrImage() : "", retry: Shown(BtnQrRetry),
                loading: Shown(QrLoadingPanel), confirmed: Shown(QrConfirmedPanel)),
            "web" => new(_heroStateId, kind, TxtWebSheetTitle.Text, TxtWebSheetLoadingMsg.Text,
                retry: Shown(BtnWebSheetRetry), loading: Shown(WebSheetLoadingPanel) || Shown(WebSheetProgressBar),
                width: _webSheetPreferredWidth, height: Math.Max(120, _webSheetPreferredHeight - 100)),
            _ => null
        };
    }
    private void SynchronizeHeroMainState()
    {
        if (!_heroStatesEnabled) ApplyNativeLoadingMotion();
        var previous = _heroMainState;
        _heroMainState = BuildHeroMainState();
        if (_heroMainState != null) _heroExitingId = null;
        else if (previous is { kind: "qr" or "web" } && Helpers.UiMotionPolicy.AnimationsEnabled)
        {
            _heroExitingId = previous.id;
            _ = ReleaseHeroPresentationAfterExitAsync(previous.id);
        }
        if (_heroTabs != null)
        {
            bool expanded = _heroMainState != null || _heroExitingId != null;
            _heroTabs.VerticalAlignment = expanded ? VerticalAlignment.Stretch : VerticalAlignment.Top;
            _heroTabs.Height = expanded ? double.NaN : 64;
        }
        if (_heroMainState?.kind != "web" || _heroMainState.loading || _heroMainState.retry || _popups?.Presented != null)
            WebSheetHost.Visibility = Visibility.Collapsed;
        if (_heroMainState?.kind != "qr") { _heroQrPayload = ""; _heroQrImage = ""; }
    }
    private async Task ReleaseHeroPresentationAfterExitAsync(string id)
    {
        await Task.Delay(270);
        FinishHeroPresentation(id);
    }
    private void FinishHeroPresentation(string? id)
    {
        if (_closed || _heroExitingId == null || _heroExitingId != id) return;
        _heroExitingId = null;
        QueueHeroTabs();
    }
    private bool HandleHeroMainMessage(string? action, JsonElement message)
    {
        if (action == null || !action.StartsWith("main.", StringComparison.Ordinal)) return false;
        if (action == "main.exited")
        {
            if (message.TryGetProperty("mainId", out var exited) && exited.ValueKind == JsonValueKind.String)
                FinishHeroPresentation(exited.GetString());
            return true;
        }
        // Recompute target identity, rather than trusting the last rendered UI.
        var current = BuildHeroMainState();
        if (current == null || !message.TryGetProperty("mainId", out var id) || id.ValueKind != JsonValueKind.String || id.GetString() != current.id) return true;
        switch (action)
        {
            case "main.cancel":
                DiagnosticLog.RecordOperation(OperationSource.Client, "main." + current.kind, OperationResult.Cancelled,
                    current.kind switch { "qr" => "取消扫码登录", "web" => "取消官方网页登录", "close" => "取消关闭窗口", _ => "返回游戏" },
                    _activeTab?.DisplaySlot);
                if (current.kind == "close") _heroCloseConfirmation?.TrySetResult(false);
                else if (current.kind == "qr") BtnCancelQr_Click(BtnCancelQr, new());
                else if (current.kind == "web") CloseWebSheet();
                else if (current.kind == "popup") _popups.Presented?.Surface.CloseRequested?.Invoke();
                break;
            case "main.confirm" when current.kind == "close":
                DiagnosticLog.RecordOperation(OperationSource.Client, "window.confirm-close", OperationResult.Success, "确认关闭窗口");
                _heroCloseConfirmation?.TrySetResult(true); break;
            case "main.retry" when current.retry:
                DiagnosticLog.RecordOperation(OperationSource.Client, "main.retry", OperationResult.Accepted, "重试当前页面", _activeTab?.DisplaySlot);
                if (current.kind == "qr") BtnQrRetry_Click(BtnQrRetry, new());
                else if (current.kind == "web") BtnWebSheetRetry_Click(BtnWebSheetRetry, new());
                else if (current.kind == "popup") _popups.Presented?.Surface.RetryRequested?.Invoke();
                else BtnLoadingRetry_Click(BtnLoadingRetry, new());
                break;
            case "main.safe-retry" when current.safeRetry: BtnSafeRetry_Click(BtnSafeRetry, new()); break;
            case "main.diagnostics" when current.diagnostics: BtnFailureDiagnostics_Click(BtnFailureDiagnostics, new()); break;
            case "main.qr-image-error" when current.kind == "qr" && _activeTab != null: ShowQrError(_activeTab, "QR_ENCODING_FAILED"); break;
            case "main.web-viewport" when current.kind == "web":
                if (!HeroCoordinate(message, "x", out double x) || !HeroCoordinate(message, "y", out double y) ||
                    !HeroCoordinate(message, "width", out double width) || !HeroCoordinate(message, "height", out double height) ||
                    x < 0 || y < 64 || width < 100 || height < 100 || x + width > ShellRoot.ActualWidth + 1 || y + height > ShellRoot.ActualHeight + 1) return true;
                WebSheetHost.Margin = new(x, y, 0, 0); WebSheetHost.Width = width; WebSheetHost.Height = height;
                WebSheetHost.Visibility = !current.loading && !current.retry && _popups.Presented == null ? Visibility.Visible : Visibility.Collapsed;
                return true;
        }
        QueueHeroTabs(); return true;
    }
    private static bool HeroCoordinate(JsonElement message, string name, out double value)
    { value = 0; return message.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out value) && double.IsFinite(value); }
    private async Task<bool> ConfirmHeroCloseAsync()
    {
        var confirmation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _heroCloseConfirmation = confirmation; _heroOverlay?.Dispose(); QueueHeroTabs();
        try { return await confirmation.Task; }
        finally { _heroCloseConfirmation = null; QueueHeroTabs(); }
    }
    private void RestoreNativeMainStates()
    {
        _heroStatesEnabled = false; _heroCloseConfirmation?.TrySetResult(false);
        if (_popups != null) { _popups.HeroFeedback = false; _popups.RefreshPresentation(); }
        foreach (var overlay in new[] { LoadingOverlay, QrLoginOverlay, WebSheetOverlay }) { overlay.Clip = null; overlay.IsHitTestVisible = true; }
        ApplyNativeLoadingMotion();
        ShellRoot.Children.Remove(WebSheetHost); Grid.SetRowSpan(WebSheetHost, 1);
        WebSheetHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        WebSheetHost.VerticalAlignment = VerticalAlignment.Stretch; WebSheetHost.Width = WebSheetHost.Height = double.NaN;
        WebSheetHost.Margin = new(0); WebSheetHost.Visibility = Visibility.Visible;
        _heroWebOriginalParent?.Children.Add(WebSheetHost);
    }
    private void ApplyNativeLoadingMotion()
    {
        bool enabled = Helpers.UiMotionPolicy.AnimationsEnabled;
        LoadingRing.IsActive = enabled; WebSheetProgressBar.IsIndeterminate = enabled;
        foreach (var ring in QrLoadingPanel.Children.Concat(WebSheetLoadingPanel.Children).OfType<ProgressRing>()) ring.IsActive = enabled;
    }
    private void DisposeHeroStates()
    {
        StopLoginOverlayTransitions();
        _heroCloseConfirmation?.TrySetResult(false); _heroCloseConfirmation = null;
        foreach (var watch in _heroStateWatches) watch.Owner.UnregisterPropertyChangedCallback(watch.Property, watch.Token);
        _heroStateWatches.Clear(); ShellRoot.SizeChanged -= OnHeroMainSizeChanged;
        _heroQrPayload = _heroQrImage = ""; _heroMainState = null;
    }
}
