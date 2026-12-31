using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jinnangdai.Core.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Helpers;

internal sealed record HeroMenuItem(string id, string text, bool selected = false, bool danger = false, string? group = null, bool disabled = false, bool submenu = false, string? icon = null, string? siteIcon = null);

// One popup host per owner: unused speculative preparations expire after 30s;
// startup/actually-used menus remain suspended and reusable until owner exit.
// The HWND region follows the actual HeroUI surfaces, not their canvas.
internal sealed class HeroOverlayWindow : IDisposable
{
    private static readonly ConditionalWeakTable<Window, Host> IdleHosts = new();
    private readonly Window _owner, _window;
    private readonly Host _host;
    private Action<string> _choose;
    private readonly Action _closed;
    private readonly Action? _focusReturned;
    private JsonObject _content;
    private readonly bool _interactive, _bottomEnd;
    private readonly Queue<(string Text, bool Error)> _notifications = new();
    private string _revision = Guid.NewGuid().ToString("N");
    private readonly double _x, _y;
    private readonly List<Shape> _shapes = new();
    private int _width, _height;
    private bool _disposed, _shown, _painted, _measured, _closing, _returnFocus;
    private bool _ownerUpdateQueued;
    private sealed record Shape(double X, double Y, double Width, double Height, double Radius);
    internal HeroWebSurface Surface => _host.Surface;
    internal string Token { get; }
    internal bool Interactive => _interactive;
    internal bool AcceptsPageChange => _interactive && !_disposed && !_closing;
    internal bool IsShown => _shown && !_disposed;
    internal void DismissForOwnerChange() => Dismiss(false);
    internal nint Handle => WinRT.Interop.WindowNative.GetWindowHandle(_window);
    // A menu command originates in this tool window, not its main-window owner.
    // Pass the actual source so a foreground-only transfer can remain scoped.
    internal Window ActivationSource => _window;
    internal static void Prepare(Window owner)
    {
        if (IdleHosts.TryGetValue(owner, out _)) return;
        var host = new Host(owner);
        IdleHosts.Add(owner, host); host.StartExpiry();
    }
    internal static async Task PrepareStartupAsync(Window owner)
    {
        Prepare(owner);
        if (!IdleHosts.TryGetValue(owner, out var host)) throw new InvalidOperationException("菜单初始化失败。");
        host.KeepPrepared();
        await host.Surface.FirstPaint;
        if (!host.Disposed) { host.Window.AppWindow.Hide(); host.Surface.SetHostVisible(false); }
    }
#if DEBUG
    internal static object DescribeIdleHost(Window owner, HeroWebSurface? expected)
    {
        bool found = IdleHosts.TryGetValue(owner, out var host);
        return new
        {
            found,
            expectedMatches = found && ReferenceEquals(host!.Surface, expected),
            disposed = found ? host!.Disposed : null as bool?,
            corePresent = found ? host!.Surface.Core != null : null as bool?,
            expiryEnabled = found ? host!.ExpiryEnabled : null as bool?,
            keepPrepared = found ? host!.KeepPreparedEnabled : null as bool?,
            attached = found ? host!.Attached : null as bool?
        };
    }
#endif
    internal HeroOverlayWindow(Window owner, string token, double x, double y, object content, bool interactive, Action<string> choose, Action closed, bool bottomEnd = false, Action? focusReturned = null)
    {
        _owner = owner; Token = token; _x = x; _y = y; _interactive = interactive; _choose = choose; _closed = closed; _bottomEnd = bottomEnd; _focusReturned = focusReturned;
        _content = JsonSerializer.SerializeToNode(content)!.AsObject(); _content["id"] = _revision;
        if (!bottomEnd && IdleHosts.TryGetValue(owner, out var cached)) { IdleHosts.Remove(owner); _host = cached; }
        else _host = new Host(owner);
        _window = _host.Window;
        double scale = Scale;
        _width = (int)((bottomEnd ? 380 : 360) * scale); _height = (int)((bottomEnd ? 280 : 600) * scale);
        _host.Attach(this, _width, _height);
        _owner.AppWindow.Changed += OnOwnerChanged;
        if (_host.Ready) Publish();
    }
    private double Scale => Math.Max(1, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(_owner)) / 96.0);
    private void Publish()
    {
        var settings = SettingsService.Instance.Current;
        var work = DisplayArea.GetFromWindowId(_owner.AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        _content["maxWidth"] = Math.Min(424, Math.Max(72, work.Width / Scale - 12));
        _content["maxHeight"] = Math.Min(560, Math.Max(40, work.Height / Scale - 12));
        _content["closing"] = _closing;
        Surface.Post(new { type = "state", theme = settings.UiThemeMode, animations = settings.UiAnimationsEnabled, overlay = _content });
        while (_notifications.TryDequeue(out var notification)) Notify(notification.Text, notification.Error);
    }
    internal void ChangePage(object content, Action<string> choose)
    {
        _revision = Guid.NewGuid().ToString("N");
        _content = JsonSerializer.SerializeToNode(content)!.AsObject();
        _content["id"] = _revision;
        _choose = choose;
        Publish();
    }
    private async void Dismiss(bool returnFocus)
    {
        UpdateActivationTrace.Record("menu.dismiss.request", _window, _owner, $"disposed={_disposed};closing={_closing};returnFocus={returnFocus}");
        if (_disposed || _closing) return;
        _closing = true; _returnFocus = returnFocus;
        if (_shown && _interactive && UiMotionPolicy.AnimationsEnabled)
        {
            Publish();
            await Task.Delay(270);
        }
        FinishDismissal();
    }
    private void FinishDismissal()
    {
        if (_disposed) return;
        UpdateActivationTrace.Record("menu.dismiss.finish", _window, _owner);
        bool focus = _returnFocus && _owner.AppWindow.IsVisible;
        Dispose();
        if (focus) { _owner.Activate(); _focusReturned?.Invoke(); }
    }
    internal void Notify(string text, bool error)
    {
        if (_disposed) return;
        if (_host.Ready) Surface.Post(new { type = "toast", text, error });
        else { if (_notifications.Count >= 3) _notifications.Dequeue(); _notifications.Enqueue((text, error)); }
    }
    private void OnMessage(JsonElement message)
    {
        if (_disposed || !message.TryGetProperty("action", out var value)) return;
        if (value.GetString() is "overlay.choose" or "overlay.close")
            UpdateActivationTrace.Record("menu.message.received", _window, _owner, $"action={value.GetString()};closing={_closing}");
        if (value.GetString() == "ready") { Publish(); return; }
        // A delayed animation, close or click from the previous lease cannot
        // resize, dismiss or execute a command in the next popup.
        if (!message.TryGetProperty("overlayId", out var revision) || revision.GetString() != _revision) return;
        switch (value.GetString())
        {
            case "painted": _painted = true; Reveal(); break;
            case "overlay.size":
                if (!Number(message, "width", out double width) || !Number(message, "height", out double height) ||
                    !message.TryGetProperty("regions", out var regions) || regions.ValueKind != JsonValueKind.Array || regions.GetArrayLength() is < 1 or > 3) return;
                var next = new List<Shape>();
                foreach (var region in regions.EnumerateArray())
                {
                    if (!Number(region, "x", out double x) || !Number(region, "y", out double y) || !Number(region, "width", out double w) ||
                        !Number(region, "height", out double h) || !Number(region, "radius", out double radius) || w <= 0 || h <= 0) return;
                    next.Add(new(Math.Clamp(x, -440, 440), Math.Clamp(y, -640, 640), Math.Clamp(w, 1, 440), Math.Clamp(h, 1, 640), Math.Clamp(radius, 0, 64)));
                }
                _width = (int)Math.Ceiling(Math.Clamp(width, 80, 440) * Scale); _height = (int)Math.Ceiling(Math.Clamp(height, 24, 640) * Scale);
                _shapes.Clear(); _shapes.AddRange(next); _measured = true;
                if (_shown) { Place(); ApplyRegion(); } else Reveal();
                break;
            case "overlay.choose" when !_closing:
                if (message.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String)
                {
                    string revisionBeforeChoice = _revision;
                    UpdateActivationTrace.Record("menu.choose.received", _window, _owner, key.GetString());
                    _choose(key.GetString()!);
                    UpdateActivationTrace.Record("menu.choose.returned", _window, _owner);
                    if (_revision == revisionBeforeChoice)
                        Dismiss(message.TryGetProperty("keyboard", out var keyboard) && keyboard.ValueKind == JsonValueKind.True);
                }
                break;
            case "overlay.close": Dismiss(message.TryGetProperty("restoreFocus", out var restore) && restore.ValueKind == JsonValueKind.True); break;
            case "overlay.exited" when _closing: FinishDismissal(); break;
        }
    }
    private static bool Number(JsonElement value, string key, out double result)
    { result = 0; return value.TryGetProperty(key, out var number) && number.TryGetDouble(out result) && double.IsFinite(result); }
    private void Reveal()
    {
        if (_disposed || _shown || !_painted || !_measured) return;
        _shown = true; Place(); ApplyRegion();
        if (_interactive) _window.Activate();
    }
    private void Place()
    {
        double scale = Scale;
        var origin = new ScreenPoint { X = (int)(_x * scale), Y = (int)(_y * scale) };
        ClientToScreen(WinRT.Interop.WindowNative.GetWindowHandle(_owner), ref origin);
        var work = DisplayArea.GetFromWindowId(_owner.AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        int width = Math.Min(_width, work.Width), height = Math.Min(_height, work.Height);
        if (_bottomEnd)
        {
            var visible = Views.SettingsTerminalDock.VisibleBounds(_owner);
            origin.X = visible.X + visible.Width - width - (int)(12 * scale);
            origin.Y = visible.Y + visible.Height - height - (int)(12 * scale);
        }
        else if (_interactive && origin.Y + height > work.Y + work.Height && origin.Y - work.Y > work.Y + work.Height - origin.Y)
            origin.Y -= height + (int)(32 * scale);
        if (!_bottomEnd && origin.X + width > work.X + work.Width && origin.X - work.X > work.X + work.Width - origin.X)
            origin.X -= width;
        var bounds = new Windows.Graphics.RectInt32(Math.Clamp(origin.X, work.X, work.X + work.Width - width),
            Math.Clamp(origin.Y, work.Y, work.Y + work.Height - height), width, height);
        if (_window.AppWindow.Position.X != bounds.X || _window.AppWindow.Position.Y != bounds.Y ||
            _window.AppWindow.Size.Width != width || _window.AppWindow.Size.Height != height) _window.AppWindow.MoveAndResize(bounds);
    }
    private void ApplyRegion()
    {
        var origin = new ScreenPoint(); ClientToScreen(Handle, ref origin); GetWindowRect(Handle, out var window);
        nint combined = CreateRectRgn(0, 0, 0, 0);
        if (combined == 0) return;
        try
        {
            foreach (var shape in _shapes)
            {
                int x = (int)Math.Round(shape.X * Scale) + origin.X - window.Left, y = (int)Math.Round(shape.Y * Scale) + origin.Y - window.Top;
                int width = (int)Math.Ceiling(shape.Width * Scale), height = (int)Math.Ceiling(shape.Height * Scale);
                int diameter = (int)Math.Round(Math.Min(shape.Radius, Math.Min(shape.Width, shape.Height) / 2) * Scale * 2);
                nint part = CreateRoundRectRgn(x, y, x + width, y + height, diameter, diameter);
                if (part == 0) continue;
                CombineRgn(combined, combined, part, 2); DeleteObject(part);
            }
            if (SetWindowRgn(Handle, combined, true) != 0) combined = 0; // The OS owns a successfully assigned HRGN.
        }
        finally { if (combined != 0) DeleteObject(combined); }
    }
    private void OnOwnerChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_disposed) return;
        if (_bottomEnd)
        {
            // Let native owned-window visibility settle after the owner event.
            // The toast lease can be disposed while that event is in flight.
            if (_ownerUpdateQueued) return;
            _ownerUpdateQueued = _owner.DispatcherQueue.TryEnqueue(() =>
            {
                _ownerUpdateQueued = false;
                if (_disposed || _host.Disposed || _window.AppWindow is not { } popup) return;
                if (!_owner.AppWindow.IsVisible || IsIconic(WinRT.Interop.WindowNative.GetWindowHandle(_owner)))
                {
                    if (popup.IsVisible) popup.Hide();
                }
                else if (_shown) { Place(); ApplyRegion(); if (IsShown && !popup.IsVisible) popup.Show(false); }
            });
        }
        else if (args.DidPositionChange || args.DidSizeChange || !_owner.AppWindow.IsVisible) Dispose();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _shown = false;
        UpdateActivationTrace.Record("menu.dispose.before", _window, _owner);
        _owner.AppWindow.Changed -= OnOwnerChanged;
        _host.Detach(this);
        if (!_bottomEnd && !_host.Disposed && _owner.AppWindow.IsVisible)
        {
            if (IdleHosts.TryGetValue(_owner, out var previous)) { IdleHosts.Remove(_owner); previous.Dispose(); }
            IdleHosts.Add(_owner, _host); _host.StartExpiry();
        }
        else _host.Dispose();
        _closed();
        UpdateActivationTrace.Record("menu.dispose.after", _window, _owner);
    }
    private sealed class Host : IDisposable
    {
        internal readonly Window Window;
        internal readonly HeroWebSurface Surface = new("overlay");
        internal bool Ready, Disposed;
        private readonly Window _owner;
        private readonly DispatcherTimer _expiry = new() { Interval = TimeSpan.FromSeconds(30) };
        private bool _keepPrepared;
        private HeroOverlayWindow? _current;
#if DEBUG
        internal bool ExpiryEnabled => _expiry.IsEnabled;
        internal bool KeepPreparedEnabled => _keepPrepared;
        internal bool Attached => _current != null;
#endif
        internal Host(Window owner)
        {
            _owner = owner;
            Surface.RequestedTheme = owner.Content is FrameworkElement root ? root.ActualTheme : ElementTheme.Default;
            Window = new Window { Content = Surface, Title = "锦囊妙计" };
            var presenter = OverlappedPresenter.CreateForToolWindow();
            presenter.SetBorderAndTitleBar(false, false); presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
            Window.AppWindow.SetPresenter(presenter); Window.AppWindow.IsShownInSwitchers = false;
            nint handle = WinRT.Interop.WindowNative.GetWindowHandle(Window);
            int border = unchecked((int)0xFFFFFFFE), corners = 1;
            _ = DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
            _ = DwmSetWindowAttribute(handle, 33, ref corners, sizeof(int));
            SetWindowLongPtrW(handle, -8, WinRT.Interop.WindowNative.GetWindowHandle(owner));
            Surface.Message += OnMessage;
            Surface.Failed += _ => { _current?.Dispose(); Dispose(); };
            Window.Activated += OnActivated; owner.Closed += OnOwnerClosed;
            _expiry.Tick += OnExpiry;
            Conceal(); Window.AppWindow.MoveAndResize(new(-20000, -20000, 64, 64)); Window.AppWindow.Show(false);
        }
        internal void Attach(HeroOverlayWindow current, int width, int height)
        {
            // Expiring a used menu forced runtime/React initialization on the
            // next click after a long idle. Retain ONE warm, suspended host per
            // owner, not one per menu/page. Tooltip-only speculation still expires.
            _keepPrepared |= current.Interactive && !Jinnangdai.Common.Runtime.ClientLaunchContext.Current.LowResourceDevice;
            _expiry.Stop(); _current = current; Conceal();
            Surface.SetHostVisible(true);
            Window.AppWindow.MoveAndResize(new(-20000, -20000, width, height)); Window.AppWindow.Show(false);
        }
        internal void Detach(HeroOverlayWindow current)
        {
            if (_current != current) return;
            UpdateActivationTrace.Record("menu.detach.before", Window, _owner);
            _current = null; Conceal(); Window.AppWindow.Hide();
            Window.AppWindow.Resize(new(64, 64));
            UpdateActivationTrace.Record("menu.detach.after", Window, _owner);
            if (Ready) Surface.Post(new { type = "state", overlay = (object?)null, toast = (object?)null });
            Surface.SetHostVisible(false);
        }
        private void Conceal()
        {
            nint region = CreateRectRgn(0, 0, 0, 0);
            if (region != 0 && SetWindowRgn(WinRT.Interop.WindowNative.GetWindowHandle(Window), region, false) == 0) DeleteObject(region);
        }
        private void OnMessage(JsonElement message)
        {
            if (message.TryGetProperty("action", out var traceAction) && traceAction.GetString() is "overlay.choose" or "overlay.close")
                UpdateActivationTrace.Record("menu.host.message", Window, _owner, $"action={traceAction.GetString()};attached={_current != null}");
            if (message.TryGetProperty("action", out var action) && action.GetString() == "ready")
            {
                Ready = true;
                if (_current == null) Surface.Post(new { type = "state", overlay = (object?)null });
            }
            _current?.OnMessage(message);
        }
        private void OnActivated(object sender, WindowActivatedEventArgs args)
        {
            UpdateActivationTrace.Record("menu.activated", Window, _owner, args.WindowActivationState.ToString());
            if (_current is { Interactive: true, IsShown: true } && args.WindowActivationState == WindowActivationState.Deactivated) _current.Dismiss(false);
        }
        private void OnOwnerClosed(object sender, WindowEventArgs args) { _current?.Dispose(); Dispose(); }
        internal void KeepPrepared() { _keepPrepared = true; _expiry.Stop(); }
        internal void StartExpiry() { if (!_keepPrepared) _expiry.Start(); }
        private void OnExpiry(object? sender, object args)
        { if (!_keepPrepared && _current == null) Dispose(); }
        public void Dispose()
        {
            if (Disposed) return; Disposed = true;
            if (IdleHosts.TryGetValue(_owner, out var idle) && ReferenceEquals(idle, this)) IdleHosts.Remove(_owner);
            _expiry.Stop(); _expiry.Tick -= OnExpiry; _owner.Closed -= OnOwnerClosed; Window.Activated -= OnActivated;
            Surface.Dispose(); Window.Close();
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct ScreenPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref ScreenPoint point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out WindowRect rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint window, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(nint destination, nint first, nint second, int mode);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
