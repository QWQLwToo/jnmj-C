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
    private bool _disposed, _initialized;
    private readonly ResponseStreamRegistry _responses = new();
    private readonly Border _placeholder;
    private UiResourceArchive? _resources;
    private static UiResourceArchive? SharedResources;
    private static int ResourceUsers;
    private string? _lastState;
    private readonly TaskCompletionSource _firstPaint = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task FirstPaint => _firstPaint.Task;
    internal CoreWebView2? Core => _disposed ? null : _view.CoreWebView2;
    internal event Action<JsonElement>? Message;
    internal event Action<string>? Failed;
    internal event Action? Painted;
    internal HeroWebSurface(string surface)
    {
        _surface = surface;
        _view.DefaultBackgroundColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
        _view.Opacity = 0;
        Children.Add(_view);
        _placeholder = new Border { Background = HeroTheme.Brush("HeroBackground"),
            Child = new TextBlock { Text = surface == "tabs" ? "锦囊妙计 · 正在准备标签…" : "正在准备界面…",
                Foreground = HeroTheme.Brush("HeroTextSecondary"), Margin = new Thickness(24, 18, 24, 0) }, IsHitTestVisible = false };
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
            core.Navigate(Origin + "/index.html?surface=" + _surface + "&theme=" + Uri.EscapeDataString(SettingsService.Instance.Current.UiThemeMode));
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
            if (path == "brand.png")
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
            args.Response = sender.Environment.CreateWebResourceResponse(response.AsRandomAccessStream(), found ? 200 : 404, found ? "OK" : "Not Found",
                "Content-Type: " + mime + "\r\nCache-Control: " + (path.StartsWith("assets/", StringComparison.Ordinal) ? "private, max-age=31536000, immutable" : "no-store") + "\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'none'; frame-src 'none'; object-src 'none'; base-uri 'none'");
        }
        catch (Exception ex) { Failed?.Invoke("界面资源读取失败：" + ex.Message); }
    }
    internal static bool IsTrusted(string source) => Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.Host == "shell.jinnang.local" && uri.IsDefaultPort &&
        uri.AbsolutePath == "/index.html" && uri.UserInfo.Length == 0;
    private void OnNavigation(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    { if (!IsTrusted(args.Uri)) args.Cancel = true; }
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
