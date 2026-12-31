using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Jinnangdai.Common.Security;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Services;
using Microsoft.UI.Xaml.Media;

namespace Jinnangdai.Shell.Helpers;

// Local, bundled UI only. No game script or remote document receives the shell bridge.
internal sealed class HeroWebSurface : Grid, IDisposable
{
    internal const string Origin = "https://shell.jinnang.local";
    private readonly WebView2 _view = new();
    private readonly string _surface;
    private readonly string? _initialTheme;
    private bool _disposed, _initialized;
    private readonly ResponseStreamRegistry _responses = new();
    private readonly Border _placeholder;
    private UiResourceArchive? _resources;
    private static UiResourceArchive? SharedResources;
    private static int ResourceUsers;
    private string? _lastState;
    private bool _hostVisible = true;
    private bool _suspendPending;
    private int _visibilityRevision;
    private readonly TaskCompletionSource _firstPaint = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string _instanceId = Guid.NewGuid().ToString("N");
    private int _navigationCount;
    internal Task FirstPaint => _firstPaint.Task;
    internal CoreWebView2? Core => _disposed ? null : _view.CoreWebView2;
    internal void SetHostVisible(bool visible)
    {
        if (_disposed || _hostVisible == visible) return;
        _hostVisible = visible;
        _visibilityRevision++;
        if (visible)
        {
            _view.Visibility = Visibility.Visible;
            try { Core?.Resume(); }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
            { Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("ui-resource-policy", $"surface={_surface}; resume={error.GetType().Name}; hresult={error.HResult:X8}"); }
        }
        else
        {
            _view.Visibility = Visibility.Collapsed;
            _ = SuspendHiddenAsync();
        }
    }

    private async Task SuspendHiddenAsync()
    {
        if (_suspendPending) return;
        _suspendPending = true;
        try
        {
            int revision;
            do
            {
                revision = _visibilityRevision;
                await TrySuspendHiddenAsync(revision);
            } while (!_disposed && !_hostVisible && revision != _visibilityRevision);
        }
        finally { _suspendPending = false; }
    }

    private async Task TrySuspendHiddenAsync(int revision)
    {
        try
        {
            // WinUI delays CoreWebView2Controller.IsVisible=false by 200 ms
            // to avoid a composition flash. XAML Visibility is not that state.
            // Respect that delay; retry only ERROR_INVALID_STATE, boundedly.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                await Task.Delay(250);
                if (_disposed || _hostVisible || revision != _visibilityRevision || Core is not { } core) return;
                try
                {
                    bool suspended = core.IsSuspended || await core.TrySuspendAsync();
                    if (!_disposed && _hostVisible && suspended) core.Resume();
                    Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("ui-resource-policy", $"surface={_surface}; suspended={suspended}; visible={_hostVisible}");
                    return;
                }
                catch (System.Runtime.InteropServices.COMException error) when (error.HResult == unchecked((int)0x8007139F) && attempt < 3) { }
            }
        }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
        { Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("ui-resource-policy", $"surface={_surface}; suspend={error.GetType().Name}; hresult={error.HResult:X8}"); }
    }
    internal event Action<JsonElement>? Message;
    internal event Action<string>? Failed;
    internal event Action? Painted;
    internal HeroWebSurface(string surface, string? initialTheme = null)
    {
        _surface = surface;
        _initialTheme = initialTheme;
        Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("ui-surface-created", $"surface={surface}; instance={_instanceId}");
        _view.DefaultBackgroundColor = surface == "settings" && HeroTheme.Brush("HeroBackground") is SolidColorBrush background
            ? background.Color : Windows.UI.Color.FromArgb(0, 0, 0, 0);
        _view.Opacity = 0;
        Children.Add(_view);
        _placeholder = new Border { Background = HeroTheme.Brush("HeroBackground"),
            Child = UiBootPresentation.Create(surface), IsHitTestVisible = false };
        Children.Add(_placeholder);
        Failed += message => _firstPaint.TrySetException(new InvalidOperationException(message));
        Loaded += OnLoaded;
    }
    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (_initialized || _disposed) return;
        _initialized = true;
        try
        {
            _resources = SharedResources ??= new UiResourceArchive(ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory, "UI"));
            ResourceUsers++;
            await WebViewEnvironmentManager.Shared.InitializeShellAsync(_view);
            if (_disposed) return;
            var core = _view.CoreWebView2;
            core.AddWebResourceRequestedFilter(Origin + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += OnResource;
            core.Settings.IsNonClientRegionSupportEnabled = _surface is "tabs" or "settings" or "update";
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.NavigationStarting += OnNavigation;
            core.NewWindowRequested += OnNewWindow;
            core.PermissionRequested += OnPermission;
            core.WebMessageReceived += OnMessage;
            core.ProcessFailed += OnProcessFailed;
            string theme = _initialTheme ?? SettingsService.Instance.Current.UiThemeMode;
            core.Navigate(Origin + "/index.html?surface=" + _surface + "&theme=" + Uri.EscapeDataString(theme));
        }
        catch (Exception ex) { if (!_disposed) Failed?.Invoke(ex.Message); }
    }
    private void OnResource(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        if (_disposed || _resources == null) return;
        try
        {
            var uri = new Uri(args.Request.Uri);
            if (uri.Scheme != "https" || uri.Host != "shell.jinnang.local" || !uri.IsDefaultPort || uri.UserInfo.Length != 0) return;
            string path = uri.AbsolutePath.TrimStart('/');
            byte[] content = [];
            string mime;
            bool found;
            if (path.StartsWith("site-icons/", StringComparison.Ordinal))
            {
                mime = "application/octet-stream";
                Stream? icon = null;
                found = args.Request.Method == "GET" && Jinnangdai.Assets.StaticAssets.TryOpenSiteIcon(path["site-icons/".Length..], out icon, out mime);
                if (found)
                {
                    using (icon)
                    using (var bytes = new MemoryStream()) { icon!.CopyTo(bytes); content = bytes.ToArray(); }
                }
            }
            else if (path == "brand.png")
            {
                using var logo = Jinnangdai.Assets.StaticAssets.OpenLoadingLogo();
                using var bytes = new MemoryStream(); logo.CopyTo(bytes); content = bytes.ToArray(); mime = "image/png"; found = true;
            }
            else
            {
                found = args.Request.Method == "GET" && _resources.TryRead(path, out content!);
                if (!found) content = [];
                mime = Path.GetExtension(path) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8",
                    ".css" => "text/css; charset=utf-8", ".svg" => "image/svg+xml", ".png" => "image/png", ".woff2" => "font/woff2", _ => "application/octet-stream" };
            }
            var response = _responses.Track(new MemoryStream(content, false));
            try
            {
                args.Response = sender.Environment.CreateWebResourceResponse(response.AsRandomAccessStream(), found ? 200 : 404, found ? "OK" : "Not Found",
                    "Content-Type: " + mime + "\r\nCache-Control: " + (path.StartsWith("assets/", StringComparison.Ordinal) ? "private, max-age=31536000, immutable" : "no-store") + "\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'none'; frame-src 'none'; object-src 'none'; base-uri 'none'");
            }
            catch { response.Dispose(); throw; }
        }
        catch (Exception ex) { Failed?.Invoke("界面资源读取失败：" + ex.Message); }
    }
    internal static bool IsTrusted(string source) => Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.Host == "shell.jinnang.local" && uri.IsDefaultPort &&
        uri.AbsolutePath == "/index.html" && uri.UserInfo.Length == 0;
    private void OnNavigation(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (!IsTrusted(args.Uri)) { args.Cancel = true; return; }
        _responses.Clear();
        _navigationCount++;
        Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("ui-surface-navigation", $"surface={_surface}; instance={_instanceId}; count={_navigationCount}");
    }
    private void OnNewWindow(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args) => args.Handled = true;
    private void OnPermission(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args) => args.State = CoreWebView2PermissionState.Deny;
    private void OnProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    { if (!_disposed) Failed?.Invoke("界面进程中断，请重新打开窗口。"); }
    private void OnMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (_disposed || !IsTrusted(args.Source)) return;
        string json = args.WebMessageAsJson;
        if (json.Length > 32768) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("action", out var action) && action.GetString() == "painted")
            { _view.Opacity = 1; _placeholder.Visibility = Visibility.Collapsed; _firstPaint.TrySetResult(); Painted?.Invoke(); if (_surface == "overlay") Message?.Invoke(doc.RootElement.Clone()); return; }
            Message?.Invoke(doc.RootElement.Clone());
        }
        catch (JsonException) { }
    }
    internal void Post(object data)
    {
        if (_disposed || _view.CoreWebView2 == null) return;
        try
        {
            string json = JsonSerializer.Serialize(data);
            if (json.StartsWith("{\"type\":\"state\"", StringComparison.Ordinal))
            { if (_lastState == json) return; _lastState = json; }
            _view.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (InvalidOperationException) { }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; Loaded -= OnLoaded; _firstPaint.TrySetCanceled();
        Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("ui-surface-disposed", $"surface={_surface}; instance={_instanceId}; navigations={_navigationCount}");
        if (_view.CoreWebView2 is { } core)
        {
            core.NavigationStarting -= OnNavigation; core.NewWindowRequested -= OnNewWindow;
            core.PermissionRequested -= OnPermission; core.WebMessageReceived -= OnMessage; core.ProcessFailed -= OnProcessFailed;
            core.WebResourceRequested -= OnResource;
        }
        _view.Close(); _responses.Dispose(); Children.Clear(); Message = null; Failed = null; Painted = null;
        if (_resources != null && --ResourceUsers == 0) { SharedResources?.Dispose(); SharedResources = null; }
        _resources = null; _lastState = null;
    }
}
