using System.Runtime.InteropServices;
using Jinnangdai.Common.Presentation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Jinnangdai.Shell.Views;

// An owned tool surface: always attached below Settings, with no taskbar or Alt-Tab entry.
internal sealed class SettingsTerminalDock : IDisposable
{
    private readonly Window _owner;
    private readonly Window _window;
    private readonly FrameworkElement _panel;
    private readonly Action<bool> _changed;
    private readonly nint _ownerHandle;
    private bool _disposed, _syncing, _preparing;
    private Task? _preparation;
    private readonly CancellationTokenSource _preparationLifetime = new();
    internal bool IsExpanded { get; private set; }
    internal bool IsVisible => !_disposed && _window.AppWindow.IsVisible;
    internal Window Window => _window;
    internal event Action? InteractiveActivated;
    internal DockRectangle? WorkAreaOverride { get; set; }

    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    internal bool HasCorrectOwner => GetWindowLongPtrW(WinRT.Interop.WindowNative.GetWindowHandle(_window), -8) == _ownerHandle;

    internal SettingsTerminalDock(Window owner, FrameworkElement panel, Action<bool> changed)
    {
        _owner = owner; _panel = panel; _changed = changed;
        _ownerHandle = WinRT.Interop.WindowNative.GetWindowHandle(owner);
        _window = new Window { Title = "运行终端", Content = panel };
        var presenter = OverlappedPresenter.CreateForToolWindow();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false; presenter.IsMaximizable = false; presenter.IsMinimizable = false;
        _window.AppWindow.SetPresenter(presenter);
        int corners = 1;
        DwmSetWindowAttribute(WinRT.Interop.WindowNative.GetWindowHandle(_window), 33, ref corners, sizeof(int));
        SetWindowLongPtrW(WinRT.Interop.WindowNative.GetWindowHandle(_window), -8, _ownerHandle);
        _window.AppWindow.IsShownInSwitchers = false;
        _window.AppWindow.Closing += OnClosing;
        _window.AppWindow.Changed += OnDockChanged;
        _window.Activated += OnWindowActivated;
        _owner.AppWindow.Changed += OnOwnerChanged;
        _owner.Activated += OnOwnerActivated;
    }

    internal void Toggle()
    {
        if (_disposed) return;
        IsExpanded = !IsExpanded;
        Synchronize(); _changed(false);
    }

    internal void SetExpanded(bool expanded)
    {
        if (_disposed) return;
        IsExpanded = expanded;
        Synchronize();
    }

    internal Task PrepareAsync(Task painted, CancellationToken cancellation = default)
    {
        if (cancellation.IsCancellationRequested) return Task.FromCanceled(cancellation);
        if (_disposed || painted.IsCompletedSuccessfully) return Task.CompletedTask;
        if (_preparation is { IsCompleted: false }) return _preparation.WaitAsync(cancellation);
        return _preparation = PrepareCoreAsync(painted, cancellation);
    }

    private async Task PrepareCoreAsync(Task painted, CancellationToken cancellation)
    {
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _preparationLifetime.Token);
        _preparing = true;
        try
        {
            _window.AppWindow.MoveAndResize(new(-20000, -20000, 64, 64));
            _panel.Visibility = Visibility.Visible;
            if (_panel is Helpers.HeroWebSurface hero) hero.SetHostVisible(true);
            _window.AppWindow.Show(false);
            await painted.WaitAsync(pending.Token);
        }
        finally { _preparing = false; Synchronize(); }
    }

    internal void Synchronize()
    {
        if (_disposed || _syncing || _preparing) return;
        _syncing = true;
        try
        {
            if (!IsExpanded || !_owner.AppWindow.IsVisible ||
                _owner.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
            { Hide(); return; }
            var ownerBounds = VisibleBounds(_owner);
            var work = WorkAreaOverride;
            if (work == null)
            {
                var display = DisplayArea.GetFromWindowId(_owner.AppWindow.Id, DisplayAreaFallback.Nearest);
                if (display != null) { var area = display.WorkArea; work = new(area.X, area.Y, area.Width, area.Height); }
            }
            double scale = Math.Max(1, GetDpiForWindow(_ownerHandle) / 96.0);
            var placement = work == null ? null : TerminalDockPlacement.Below(ownerBounds, work.Value, scale);
            if (placement is not { } bounds)
            {
                IsExpanded = false; Hide(); _changed(true); return;
            }
            var visible = VisibleBounds(_window);
            var position = _window.AppWindow.Position; var size = _window.AppWindow.Size;
            int left = visible.X - position.X, top = visible.Y - position.Y;
            int right = position.X + size.Width - visible.X - visible.Width, bottom = position.Y + size.Height - visible.Y - visible.Height;
            var rectangle = new RectInt32(bounds.X - left, bounds.Y - top, bounds.Width + left + right, bounds.Height + top + bottom);
            if (_window.AppWindow.Position != new PointInt32(rectangle.X, rectangle.Y) || _window.AppWindow.Size != new SizeInt32(rectangle.Width, rectangle.Height))
                _window.AppWindow.MoveAndResize(rectangle);
            _panel.Visibility = Visibility.Visible;
            if (_panel is Helpers.HeroWebSurface hero) hero.SetHostVisible(true);
            if (!_window.AppWindow.IsVisible) _window.AppWindow.Show(false);
        }
        finally { _syncing = false; }
    }

    private void Hide()
    {
        _panel.Visibility = Visibility.Collapsed;
        if (_panel is Helpers.HeroWebSurface hero) hero.SetHostVisible(false);
        if (_window.AppWindow.IsVisible) _window.AppWindow.Hide();
    }
    private void OnOwnerChanged(AppWindow sender, AppWindowChangedEventArgs args) => Synchronize();
    private void OnDockChanged(AppWindow sender, AppWindowChangedEventArgs args)
    { if (IsExpanded && (args.DidPositionChange || args.DidSizeChange)) Synchronize(); }
    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated) return;
        _owner.DispatcherQueue.TryEnqueue(() =>
        {
            if (_disposed || !IsExpanded || !IsVisible || _panel.Visibility != Visibility.Visible ||
                !_panel.IsLoaded || !_panel.IsHitTestVisible || _panel.ActualWidth <= 0 || _panel.ActualHeight <= 0) return;
            InteractiveActivated?.Invoke();
        });
    }
    private void OnOwnerActivated(object sender, WindowActivatedEventArgs args) => Synchronize();
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    { if (!_disposed) { args.Cancel = true; if (IsExpanded) Toggle(); } }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsExpanded = false;
        _preparationLifetime.Cancel(); _preparationLifetime.Dispose();
        _owner.AppWindow.Changed -= OnOwnerChanged; _owner.Activated -= OnOwnerActivated;
        _window.Activated -= OnWindowActivated;
        _window.AppWindow.Closing -= OnClosing;
        _window.AppWindow.Changed -= OnDockChanged;
        if (_panel is IDisposable disposable) disposable.Dispose(); _window.Close();
        InteractiveActivated = null;
    }
    internal static DockRectangle VisibleBounds(Window window)
    {
        if (DwmGetWindowAttribute(WinRT.Interop.WindowNative.GetWindowHandle(window), 9, out var bounds, Marshal.SizeOf<NativeRect>()) == 0 && bounds.Right > bounds.Left && bounds.Bottom > bounds.Top)
            return new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        var p = window.AppWindow.Position; var s = window.AppWindow.Size;
        return new(p.X, p.Y, s.Width, s.Height);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeRect value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
