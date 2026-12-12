#if DEBUG
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Jinnangdai.Shell.Helpers;

// Exercise the actual HWND and OS input. CapturePreview cannot show a WinUI
// window's opaque canvas or prove that a real caption gesture moves the HWND.
internal static class HeroNativeSmoke
{
    internal static void CheckRegion(HeroOverlayWindow overlay, JsonElement panel)
    {
        nint region = CreateRectRgn(0, 0, 0, 0);
        try
        {
            if (GetWindowRgn(overlay.Handle, region) <= 1) throw new Exception("Popup HWND has no shaped visible region");
            double scale = GetDpiForWindow(overlay.Handle) / 96.0;
            var origin = new Point(); ClientToScreen(overlay.Handle, ref origin); GetWindowRect(overlay.Handle, out var window);
            int x = (int)((panel.GetProperty("left").GetDouble() + panel.GetProperty("width").GetDouble() / 2) * scale) + origin.X - window.Left;
            int y = (int)((panel.GetProperty("top").GetDouble() + panel.GetProperty("height").GetDouble() / 2) * scale) + origin.Y - window.Top;
            if (!PtInRegion(region, x, y) || PtInRegion(region, 1, 1)) throw new Exception("Popup region includes outer canvas or excludes its content");
        }
        finally { DeleteObject(region); }
    }
    private const string CaptionPoint = "(()=>{const r=document.querySelector('.dock-drag').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()";
    internal static async Task<Action> MovePointerAsync(Window window, HeroWebSurface surface, string pointScript)
    {
        nint handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        window.Activate(); SetForegroundWindow(handle);
        await Task.Delay(150);
        using var position = JsonDocument.Parse(await surface.Core!.ExecuteScriptAsync(pointScript));
        double scale = GetDpiForWindow(handle) / 96.0;
        var point = new Point { X = (int)(position.RootElement.GetProperty("x").GetDouble() * scale), Y = (int)(position.RootElement.GetProperty("y").GetDouble() * scale) };
        ClientToScreen(handle, ref point); GetCursorPos(out var previous);
        // Queue a genuine OS mouse move as well as positioning the cursor. A
        // cursor warp alone can leave WebView's hover cache at its old target.
        MoveMouse(point.X - 8, point.Y + 8);
        await Task.Delay(50);
        MoveMouse(point.X, point.Y); await Task.Delay(150);
        GetCursorPos(out var actual);
        Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("smoke-pointer", $"requested={point.X},{point.Y};actual={actual.X},{actual.Y};hit={SendMessage(handle,0x84,0,(nint)((point.Y & 0xffff)<<16|(point.X&0xffff)))};dpiScale={scale};surface={surface.ActualWidth},{surface.ActualHeight};dom=" + await surface.Core.ExecuteScriptAsync("({width:innerWidth,height:innerHeight,dpr:devicePixelRatio,more:document.querySelector('[aria-label=\"更多功能\"]')?.getBoundingClientRect().toJSON(),hover:[...document.querySelectorAll(':hover')].map(n=>n.getAttribute('aria-label')||n.tagName)})"));
        if (GetAncestor(WindowFromPoint(point), 2) != handle) throw new Exception("Isolated hover target is covered by another window");
        return () => SetCursorPos(previous.X, previous.Y);
    }
    private static void MoveMouse(int x, int y)
    {
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
        int width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        var input = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput {
            X = (int)Math.Round((x - left) * 65535.0 / (width - 1)),
            Y = (int)Math.Round((y - top) * 65535.0 / (height - 1)), Flags = 0xC001 } } };
        if (SendInput(1, [input], Marshal.SizeOf<Input>()) != 1) throw new Exception("OS rejected diagnostic mouse movement");
    }
    internal static async Task DragAsync(Window window, HeroWebSurface surface, string pointScript = CaptionPoint, int width = 1000, bool resizeTop = false)
    {
        var work = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(window.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
        window.AppWindow.MoveAndResize(new(work.X + 80, work.Y + 80, Math.Min(width, work.Width - 240), Math.Min(700, work.Height - 240)));
        window.Activate();
        nint handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        SetWindowPos(handle, 0, 0, 0, 0, 0, 0x0003);
        SetForegroundWindow(handle);
        await Task.Delay(200);
        await surface.Core!.ExecuteScriptAsync("window.__dragProbe=[];document.addEventListener('mousedown',e=>window.__dragProbe.push({tag:e.target.tagName,cls:e.target.className,x:e.clientX,y:e.clientY}),{capture:true,once:true})");
        using var position = JsonDocument.Parse(await surface.Core!.ExecuteScriptAsync(pointScript));
        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(window)) / 96.0;
        var point = new Point { X = (int)(position.RootElement.GetProperty("x").GetDouble() * scale), Y = (int)(position.RootElement.GetProperty("y").GetDouble() * scale) };
        ClientToScreen(WinRT.Interop.WindowNative.GetWindowHandle(window), ref point);
        var before = window.AppWindow.Position;
        var beforeSize = window.AppWindow.Size;
        // An unrelated always-on-top or fullscreen window can cover the
        // diagnostic HWND. Raise only this test window for the drag, and still
        // verify ownership immediately before sending any button input.
        SetWindowPos(handle, -1, 0, 0, 0, 0, 0x0003);
        try { await Task.Run(() =>
        {
            GetCursorPos(out var previous);
            bool pressed = false;
            try
            {
                SetCursorPos(point.X, point.Y); Thread.Sleep(100);
                nint target = GetAncestor(WindowFromPoint(point), 2);
                if (target != handle) throw new Exception($"Isolated drag target is covered by another window; no mouse input sent (point={point.X},{point.Y}; expected={handle}; hit={target})");
                Mouse(0x0002); pressed = true; Thread.Sleep(150);
                for (int step = 1; step <= 6; step++) { SetCursorPos(point.X + step * 12, point.Y + step * 7); Thread.Sleep(35); }
            }
            finally { if (pressed) Mouse(0x0004); Thread.Sleep(100); SetCursorPos(previous.X, previous.Y); }
        }); }
        finally { SetWindowPos(handle, -2, 0, 0, 0, 0, 0x0013); }
        await Task.Delay(150);
        var after = window.AppWindow.Position;
        if (resizeTop)
        {
            var afterSize = window.AppWindow.Size;
            if (after.X != before.X || after.Y - before.Y < 20 || afterSize.Width != beforeSize.Width ||
                Math.Abs(after.Y + afterSize.Height - before.Y - beforeSize.Height) > 1)
                throw new Exception("Native top resize border did not retain normal Windows resizing");
            return;
        }
        if (after.X - before.X < 40 || after.Y - before.Y < 20)
        {
            string probe = await surface.Core!.ExecuteScriptAsync("({events:window.__dragProbe,dpr:devicePixelRatio,width:innerWidth,height:innerHeight,focus:document.hasFocus(),dock:document.querySelector('.dock-drag').getBoundingClientRect().toJSON()})");
            await CaptureAsync(window, Path.Combine(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot, "drag-failure.png"));
            var local = new Windows.Foundation.Point(position.RootElement.GetProperty("x").GetDouble(), position.RootElement.GetProperty("y").GetDouble());
            string hits = string.Join(",", Microsoft.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(local, (UIElement)window.Content).Select(e => e.GetType().Name + (e is FrameworkElement f ? ":" + f.Name : "")));
            throw new Exception($"Real caption drag did not move window: {before.X},{before.Y} -> {after.X},{after.Y}; scale={scale}, cursor={point.X},{point.Y}, enabled={IsWindowEnabled(handle)}, foreground={GetForegroundWindow()==handle}, hits={hits}; {probe}");
        }
    }
    internal static async Task DoubleClickAsync(Window window, HeroWebSurface surface)
    {
        nint handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        using var position = JsonDocument.Parse(await surface.Core!.ExecuteScriptAsync(CaptionPoint));
        double scale = GetDpiForWindow(handle) / 96.0;
        var point = new Point { X = (int)(position.RootElement.GetProperty("x").GetDouble() * scale), Y = (int)(position.RootElement.GetProperty("y").GetDouble() * scale) };
        ClientToScreen(handle, ref point);
        bool wasMaximized = window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Maximized };
        await Task.Run(() =>
        {
            GetCursorPos(out var previous); bool pressed = false;
            try
            {
                SetCursorPos(point.X, point.Y); Thread.Sleep(100);
                if (GetAncestor(WindowFromPoint(point), 2) != handle) throw new Exception("Isolated double-click target is covered");
                for (int click = 0; click < 2; click++)
                { Mouse(0x0002); pressed = true; Thread.Sleep(40); Mouse(0x0004); pressed = false; Thread.Sleep(60); }
            }
            finally { if (pressed) Mouse(0x0004); SetCursorPos(previous.X, previous.Y); }
        });
        await Task.Delay(250);
        bool maximized = window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Maximized };
        if (maximized == wasMaximized) throw new Exception("Actual caption double-click did not toggle maximize/restore");
    }
    internal static async Task ClickAsync(Window window, HeroWebSurface surface, string pointScript)
    {
        nint handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        window.Activate();
        SetForegroundWindow(handle);
        string result = await surface.Core!.ExecuteScriptAsync(pointScript);
        using var position = JsonDocument.Parse(result);
        if (position.RootElement.ValueKind != JsonValueKind.Object ||
            !position.RootElement.TryGetProperty("x", out var x) || !x.TryGetDouble(out double logicalX) ||
            !position.RootElement.TryGetProperty("y", out var y) || !y.TryGetDouble(out double logicalY))
            throw new InvalidOperationException("Isolated native click target returned no finite point: " + result);
        double scale = GetDpiForWindow(handle) / 96.0;
        var point = new Point { X = (int)(logicalX * scale), Y = (int)(logicalY * scale) };
        ClientToScreen(handle, ref point);
        await Task.Run(() =>
        {
            GetCursorPos(out var previous); bool pressed = false;
            try
            {
                SetCursorPos(point.X, point.Y); Thread.Sleep(100);
                nint hit = GetAncestor(WindowFromPoint(point), 2);
                if (hit != handle)
                {
                    GetCursorPos(out var actual);
                    GetWindowRect(handle, out var bounds);
                    GetWindowThreadProcessId(hit, out uint process);
                    throw new Exception($"Isolated click target is covered: requested={point.X},{point.Y}; actual={actual.X},{actual.Y}; window={bounds.Left},{bounds.Top},{bounds.Right},{bounds.Bottom}; covering PID={process}; focus={GetForegroundWindow() == handle}");
                }
                Mouse(0x0002); pressed = true; Thread.Sleep(50); Mouse(0x0004); pressed = false;
            }
            finally { if (pressed) Mouse(0x0004); SetCursorPos(previous.X, previous.Y); }
        });
        await Task.Delay(150);
    }
    private static void Mouse(uint flags)
    {
        var input = new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = flags } } };
        if (SendInput(1, [input], Marshal.SizeOf<Input>()) != 1) throw new Exception("Unable to dispatch isolated UI mouse gesture");
    }
    internal static async Task CaptureAsync(Window owner, string path)
    {
        var bounds = Views.SettingsTerminalDock.VisibleBounds(owner);
        int width = bounds.Width, height = bounds.Height;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height), previous = SelectObject(memory, bitmap);
        byte[] pixels = new byte[checked(width * height * 4)];
        try
        {
            if (!BitBlt(memory, 0, 0, width, height, screen, bounds.X, bounds.Y, 0x40CC0020)) throw new Exception("Desktop capture failed");
            SelectObject(memory, previous); previous = 0;
            var info = new BitmapInfo { Header = new BitmapHeader { Size = (uint)Marshal.SizeOf<BitmapHeader>(), Width = width, Height = -height, Planes = 1, BitCount = 32 } };
            if (GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref info, 0) == 0) throw new Exception("Desktop bitmap read failed");
        }
        finally { if (previous != 0) SelectObject(memory, previous); DeleteObject(bitmap); DeleteDC(memory); ReleaseDC(0, screen); }
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, 96, 96, pixels);
        await encoder.FlushAsync(); stream.Seek(0);
        using var file = File.Create(path); await stream.AsStreamForRead().CopyToAsync(file);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputData { [FieldOffset(0)] public MouseInput Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint MouseData, Flags, Time; public nuint ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapHeader { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int XPelsPerMeter, YPelsPerMeter; public uint Used, Important; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo { public BitmapHeader Header; public uint Colors; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint window);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint window, nint region);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region, int x, int y);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint value);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint first, uint lines, byte[] data, ref BitmapInfo info, uint usage);
}
#endif
