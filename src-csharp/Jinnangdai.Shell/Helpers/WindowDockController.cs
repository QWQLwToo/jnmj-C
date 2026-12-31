using System.Runtime.InteropServices;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Jinnangdai.Shell.Helpers;

// Native window operations stay in the host; the local HeroUI surface supplies the controls.
internal sealed class WindowDockController : IDisposable
{
    private readonly Window _window;
    private readonly Action _close, _changed;
    private readonly nint _handle;
    private readonly SubclassProcedure _subclass;
    private bool _maximized;
    private bool _systemMenuOpen;
    private nint _systemMenuFocus;
    private WeakReference<Control>? _systemMenuControl;
    private DispatcherTimer? _focusRestoreTimer;
    private int _focusRestoreAttempts;
    private InputNonClientPointerSource? _captionSource;
    private (double X, double Y, double Width, double Height)[] _captionLayout = [];
    private double _captionScale;
    internal bool Enabled { get; private set; }
    internal bool Maximized => _window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
    internal bool Active { get; private set; } = true;
    internal event Action<bool>? ActiveChanged;

    internal WindowDockController(Window window, Action close, Action changed)
    {
        _window = window; _close = close; _changed = changed;
        _handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        _subclass = WindowProcedure;
        if (!SetWindowSubclass(_handle, _subclass, 1, 0))
            throw new InvalidOperationException("Unable to attach the window command bridge.");
        window.AppWindow.Changed += OnChanged;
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
    private void SetActive(bool active)
    {
        if (Active == active) return;
        Active = active;
        ActiveChanged?.Invoke(active);
        _changed();
    }

    private bool IsInCaptionGroup(nint destination)
    {
        // GA_ROOTOWNER follows GetParent, which skips the owner of an owned
        // WS_OVERLAPPED window. WinUI tool windows are not necessarily WS_POPUP.
        // Follow GW_OWNER explicitly, bounded against stale/cyclic handles.
        destination = GetAncestor(destination, 2);
        for (int depth = 0; destination != 0 && depth < 32; depth++)
        {
            if (destination == _handle) return true;
            nint owner = GetWindow(destination, 4);
            if (owner == destination) break;
            destination = owner;
        }
        return false;
    }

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
            _ => null
        };
        string? operationId = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("operationId", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
        using var record = operation == null ? null : new UiOperationRecord(action, operation, operationId);
        try
        {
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
            // Alt+Space and caption context menus go through the HWND's native
            // system menu, including its modal loop and focus restoration.
            default: return false;
        }
        record?.Complete(OperationResult.Success);
        return true;
        }
        catch { record?.Complete(OperationResult.Failure); throw; }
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
    private nint WindowProcedure(nint hwnd, uint message, nint wParam, nint lParam, nuint id, nint data)
    {
        // WM_ACTIVATE names the destination even while the foreground HWND is
        // still changing. An owned tool/menu belongs to the same caption group.
        // WM_ACTIVATEAPP also reaches this window when an active owned tool
        // loses the application focus, so the caption cannot remain stale.
        if (message == 0x0006)
        {
            UpdateActivationTrace.Record("dock.wm-activate", _window, detail: $"state={(uint)wParam & 0xffff}; destination={lParam}; destinationOwner={GetWindow(lParam, 4)}; captionGroup={IsInCaptionGroup(lParam)}");
            SetActive(((uint)wParam & 0xffff) != 0 || IsInCaptionGroup(lParam));
        }
        else if (message == 0x001C && wParam == 0)
        {
            UpdateActivationTrace.Record("dock.wm-activateapp", _window, detail: $"active=false; destinationThread={lParam}");
            SetActive(false);
        }
        const uint WmSysCommand = 0x0112;
        const uint ScKeyMenu = 0xF100;
        if (Enabled && message == WmSysCommand && ((uint)wParam & 0xfff0) == ScKeyMenu &&
            (uint)lParam == 0x20 && !_systemMenuOpen)
        {
            nint previousFocus = GetFocus();
            // Native XAML controls share an island HWND. Restoring only the HWND
            // cannot restore the particular button/input within that island.
            // WebView retains its own DOM target; do not replace it with a XAML
            // control focus operation after returning from the menu.
            var previousControl = (_window.Content as FrameworkElement)?.XamlRoot is { } xamlRoot
                ? FocusManager.GetFocusedElement(xamlRoot) as Control : null;
            uint command = 0;
            _systemMenuOpen = true;
            try
            {
                if (!GetWindowRect(hwnd, out var bounds)) return 0;
                command = TrackPopupMenu(GetSystemMenu(hwnd, false), 0x0102,
                    bounds.Left + GetSystemMetrics(32), bounds.Top + GetSystemMetrics(33), 0, hwnd, 0);
                if (command != 0) PostMessage(hwnd, WmSysCommand, (nint)command, 0);
            }
            finally
            {
                _systemMenuOpen = false;
                // Restore after the current SC_KEYMENU dispatch fully unwinds;
                // setting focus inside TrackPopupMenu's teardown is overwritten.
                if (command == 0 && previousFocus != 0 && IsWindow(previousFocus) && GetForegroundWindow() == hwnd)
                {
                    _systemMenuFocus = previousFocus;
                    _systemMenuControl = previousControl == null ? null : new(previousControl);
                    _focusRestoreTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                    _focusRestoreTimer.Tick -= OnFocusRestore;
                    _focusRestoreTimer.Tick += OnFocusRestore;
                    _focusRestoreAttempts = 0;
                    _focusRestoreTimer.Start();
                }
            }
            return 0;
        }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }
    private void OnFocusRestore(object? sender, object args)
    {
        // Never steal focus back after the user has activated another window.
        if (_systemMenuFocus == 0 || !IsWindow(_systemMenuFocus) || GetForegroundWindow() != _handle)
        { StopFocusRestore(); return; }
        SetFocus(_systemMenuFocus);
        bool restored = GetFocus() == _systemMenuFocus;
        if (_systemMenuControl?.TryGetTarget(out var control) == true)
        {
            if (!control.IsLoaded || control.XamlRoot != (_window.Content as FrameworkElement)?.XamlRoot)
            { StopFocusRestore(); return; }
            control.Focus(FocusState.Keyboard);
            restored = ReferenceEquals(FocusManager.GetFocusedElement(control.XamlRoot), control);
        }
        if (restored) { StopFocusRestore(); return; }
        if (++_focusRestoreAttempts >= 10)
            StopFocusRestore();
    }
    private void StopFocusRestore()
    { _focusRestoreTimer?.Stop(); _systemMenuFocus = 0; _systemMenuControl = null; }
    public void Dispose()
    {
        StopFocusRestore();
        RemoveWindowSubclass(_handle, _subclass, 1);
        if (_focusRestoreTimer != null)
        { _focusRestoreTimer.Stop(); _focusRestoreTimer.Tick -= OnFocusRestore; _focusRestoreTimer = null; }
        _captionSource?.ClearRegionRects(NonClientRegionKind.Caption); _captionSource = null; _captionLayout = [];
        _window.AppWindow.Changed -= OnChanged;
        ActiveChanged = null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct ScreenPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowBounds { public int Left, Top, Right, Bottom; }
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint SubclassProcedure(nint hwnd, uint message, nint wParam, nint lParam, nuint id, nint data);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out ScreenPoint point);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out WindowBounds bounds);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll")] private static extern nint SetFocus(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint GetSystemMenu(nint hwnd, bool revert);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
    [DllImport("comctl32.dll", SetLastError = true)] private static extern bool SetWindowSubclass(nint hwnd, SubclassProcedure procedure, nuint id, nint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProcedure procedure, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nint wParam, nint lParam);
}
