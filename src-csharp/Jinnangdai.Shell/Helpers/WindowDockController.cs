using System.Runtime.InteropServices;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Helpers;

// Native window operations stay in the host; the local HeroUI surface supplies the controls.
internal sealed class WindowDockController : IDisposable
{
    private readonly Window _window;
    private readonly Action _close, _changed;
    private bool _maximized;
    private InputNonClientPointerSource? _captionSource;
    private (double X, double Y, double Width, double Height)[] _captionLayout = [];
    private double _captionScale;
    internal bool Enabled { get; private set; }
    internal bool Maximized => _window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
    internal bool Active { get; private set; } = true;

    internal WindowDockController(Window window, Action close, Action changed)
    {
        _window = window; _close = close; _changed = changed;
        window.AppWindow.Changed += OnChanged;
        window.Activated += OnActivated;
    }
    internal void Enable(bool enabled)
    {
        if (_window.AppWindow.Presenter is not OverlappedPresenter presenter) return;
        presenter.SetBorderAndTitleBar(true, !enabled);
        Enabled = enabled;
        if (!enabled) _captionSource?.ClearRegionRects(NonClientRegionKind.Caption);
    }
    private void OnChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (Enabled && _captionSource != null && _captionScale != GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(_window)) / 96.0) ApplyCaptionRegions();
        bool maximized = Maximized;
        if (_maximized == maximized) return;
        _maximized = maximized; _changed();
    }
    private void OnActivated(object sender, WindowActivatedEventArgs args)
    { Active = args.WindowActivationState != WindowActivationState.Deactivated; _changed(); }

    internal bool Handle(string? action, JsonElement data = default)
    {
        if (!Enabled || action == null || !action.StartsWith("window.", StringComparison.Ordinal)) return false;
        var presenter = _window.AppWindow.Presenter as OverlappedPresenter;
        nint handle = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        string? operation = action switch
        {
            "window.minimize" => "最小化窗口",
            "window.maximize" => Maximized ? "还原窗口" : "最大化窗口",
            "window.close" => "关闭窗口",
            "window.drag" => "拖动窗口",
            "window.system-menu" => "打开系统菜单",
            _ => null
        };
        if (operation != null) DiagnosticLog.RecordOperation(OperationSource.Client, action, OperationResult.Accepted, operation);
        switch (action)
        {
            case "window.caption":
                if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("rects", out var rectangles) || rectangles.ValueKind != JsonValueKind.Array || rectangles.GetArrayLength() > 256) return true;
                double scale = GetDpiForWindow(handle) / 96.0;
                var layout = new List<(double X, double Y, double Width, double Height)>();
                foreach (var rectangle in rectangles.EnumerateArray())
                {
                    if (rectangle.ValueKind != JsonValueKind.Object ||
                        !Number(rectangle, "x", out double x) || !Number(rectangle, "y", out double y) ||
                        !Number(rectangle, "width", out double width) || !Number(rectangle, "height", out double height) ||
                        x < 0 || y < 0 || width <= 0 || height <= 0 || y + height > 65 ||
                        (x + width) * scale > _window.AppWindow.Size.Width + 1) return true;
                    layout.Add((x, y, width, height));
                }
                _captionLayout = layout.ToArray();
                _captionSource ??= InputNonClientPointerSource.GetForWindowId(_window.AppWindow.Id);
                ApplyCaptionRegions();
                break;
            case "window.minimize": presenter?.Minimize(); break;
            case "window.maximize":
                if (presenter?.State == OverlappedPresenterState.Maximized) presenter.Restore(); else presenter?.Maximize();
                _changed(); break;
            case "window.close": _close(); break;
            case "window.drag":
                if (GetCursorPos(out var point))
                {
                    ReleaseCapture();
                    PostMessage(handle, 0x00A1, 2, (nint)((point.Y & 0xffff) << 16 | (point.X & 0xffff)));
                }
                break;
            case "window.system-menu":
                if (GetCursorPos(out var cursor))
                {
                    uint command = TrackPopupMenu(GetSystemMenu(handle, false), 0x0102, cursor.X, cursor.Y, 0, handle, 0);
                    if (command != 0) PostMessage(handle, 0x0112, (nint)command, 0);
                }
                break;
            default: return false;
        }
        return true;
    }
    private static bool Number(JsonElement value, string key, out double result)
    { result = 0; return value.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out result) && double.IsFinite(result); }
    private void ApplyCaptionRegions()
    {
        _captionScale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(_window)) / 96.0;
        var regions = new List<Windows.Graphics.RectInt32>();
        foreach (var rectangle in _captionLayout)
        {
            int left = (int)Math.Ceiling(rectangle.X * _captionScale), top = (int)Math.Ceiling(rectangle.Y * _captionScale);
            int right = (int)Math.Floor((rectangle.X + rectangle.Width) * _captionScale), bottom = (int)Math.Floor((rectangle.Y + rectangle.Height) * _captionScale);
            if (right > left && bottom > top) regions.Add(new(left, top, right - left, bottom - top));
        }
        if (regions.Count == 0) _captionSource?.ClearRegionRects(NonClientRegionKind.Caption);
        else _captionSource?.SetRegionRects(NonClientRegionKind.Caption, regions.ToArray());
    }
    public void Dispose()
    { _captionSource?.ClearRegionRects(NonClientRegionKind.Caption); _captionSource = null; _captionLayout = []; _window.AppWindow.Changed -= OnChanged; _window.Activated -= OnActivated; }

    [StructLayout(LayoutKind.Sequential)] private struct ScreenPoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out ScreenPoint point);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint GetSystemMenu(nint hwnd, bool revert);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
}
