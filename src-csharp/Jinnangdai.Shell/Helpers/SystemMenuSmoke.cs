#if DEBUG || UPDATE_WINDOW_SMOKE
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Jinnangdai.Shell.Helpers;

// OS input against the actual foreground HWND, with XAML and DOM focus checked separately.
internal static class SystemMenuSmoke
{
    private sealed class UnusedBackend : IClientUpdateBackend
    {
        public Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token) => throw new InvalidOperationException();
        public Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token) => throw new InvalidOperationException();
        public Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token) => throw new InvalidOperationException();
    }

    internal static async Task RunAsync(string output)
    {
        var data = new List<object>();
        var main = new MainWindow(smokeOnly: true);
        main.SetSmokeTabs(2);
        try
        {
            await CheckAsync(main, "main", data, output);
            using (var settings = new ClosingWindow<SettingsWindow>(new SettingsWindow(), window => window.CloseFromOwner()))
                await CheckAsync(settings.Value, "settings", data, output);
            using (var update = new ClosingWindow<ClientUpdateWindow>(new(new(new UnusedBackend())), window => window.CloseForExit()))
            {
                update.Value.ShowProgress();
                await CheckAsync(update.Value, "update", data, output);
            }
        }
        finally { main.Close(); }
    }

    // Reuse the existing HWND and session while a controlled download is active.
    // Does not create a second update owner, stop work, or install anything.
    internal static Task VerifyExistingAsync(Window window, string surface, string output)
        => CheckAsync(window, surface, new List<object>(), output);

    // Diagnostic setup only: subsequent reopen assertions still use production
    // Show/Activate and actual main/settings entries, with no forced focus.
    internal static Task PrepareForegroundAsync(Window window)
    {
        nint hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        return Task.Run(() => FocusTarget(hwnd));
    }

    private static async Task CheckAsync(Window window, string surface, List<object> data, string output)
        {
            var root = (Grid)window.Content;
            var web = root.Children.OfType<HeroWebSurface>().Single();
            if (surface == "main")
            {
                var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(window.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
                window.AppWindow.MoveAndResize(new(area.X + 40, area.Y + 40, Math.Min(1500, area.Width - 80), Math.Min(900, area.Height - 80)));
            }
            window.Activate();
            nint hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            await Task.Run(() => FocusTarget(hwnd));
            await web.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
            await Task.Delay(500);
            var native = new Button { Content = "Native focus probe", HorizontalAlignment = HorizontalAlignment.Center };
            Canvas.SetZIndex(native, 100);
            root.Children.Add(native);
            await Task.Delay(200);
            const string domFocus = "document.hasFocus() && document.activeElement===document.querySelector('.caption-close')";
            foreach (string path in new[] { "native", "webview" })
            {
                for (int i = 1; i <= 3; i++)
                {
                    await Task.Run(() => FocusTarget(hwnd));
                    if (path == "native")
                    {
                        var focusWait = Stopwatch.StartNew();
                        while (focusWait.ElapsedMilliseconds < 2000)
                        {
                            native.Focus(FocusState.Keyboard);
                            if (ReferenceEquals(FocusManager.GetFocusedElement(root.XamlRoot), native) &&
                                await web.Core!.ExecuteScriptAsync("document.hasFocus()") == "false") break;
                            await Task.Delay(25);
                        }
                        if (!ReferenceEquals(FocusManager.GetFocusedElement(root.XamlRoot), native))
                            throw new InvalidOperationException("Native focus setup failed: " + surface);
                    }
                    else
                    {
                        if (!web.Children.OfType<WebView2>().Single().Focus(FocusState.Keyboard))
                            throw new InvalidOperationException("Cannot focus WebView: " + surface);
                        await web.Core!.ExecuteScriptAsync("document.querySelector('.caption-close').focus()");
                        await Task.Delay(100);
                        if (await web.Core.ExecuteScriptAsync(domFocus) != "true")
                            throw new InvalidOperationException("WebView focus setup failed: " + surface);
                    }
                    await web.Core!.ExecuteScriptAsync("window.__menuKeys=[];if(!window.__menuKeyProbe){window.__menuKeyProbe=e=>window.__menuKeys.push({type:e.type,key:e.key,repeat:e.repeat});window.addEventListener('keydown',window.__menuKeyProbe,true);window.addEventListener('keyup',window.__menuKeyProbe,true);}");
                    var observation = await Task.Run(() => Observe(hwnd));
                    bool focusRestored = path == "native"
                        ? ReferenceEquals(FocusManager.GetFocusedElement(root.XamlRoot), native)
                        : await web.Core!.ExecuteScriptAsync(domFocus) == "true";
                    string domKeys = await web.Core.ExecuteScriptAsync("window.__menuKeys");
                    data.Add(new { surface, path, repeat = i, dpi = GetDpiForWindow(hwnd), observation, focusRestored, windowVisible = window.AppWindow.IsVisible, domKeys });
                    File.WriteAllText(Path.Combine(output, "system-menu-paths.json"), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
                    if (!observation.Closed || !focusRestored || observation.ForegroundAfter != hwnd.ToInt64() ||
                        path == "webview" && observation.BeforeFocus != observation.AfterFocus)
                        throw new InvalidOperationException($"System menu or focus failed: {surface}/{path}/{i}");
                }
            }
            root.Children.Remove(native);
        }
    private sealed class ClosingWindow<T>(T value, Action<T> close) : IDisposable where T : Window
    {
        internal T Value { get; } = value;
        public void Dispose() => close(Value);
    }

    private sealed record Observation(long Hwnd, uint OpenKeys, uint OpenFlags, long MenuOwner, uint EscapeDown, uint EscapeUp,
        uint AfterFlags, long BeforeFocus, long AfterFocus, long ForegroundAfter, uint ForegroundPid, string ForegroundProcess, long ActiveAfter, bool Closed, int CleanupEscapes);

    private static Observation Observe(nint hwnd)
    {
        if (GetForegroundWindow() != hwnd) throw new InvalidOperationException("Unrelated foreground HWND; no input sent.");
        uint thread = GetWindowThreadProcessId(hwnd, out _);
        GuiInfo before = State(thread);
        if ((before.Flags & 4) != 0 || before.Focus == 0) throw new InvalidOperationException("Focus probe started with menu active or without focus.");
        uint open = Send(Key(0x12), Key(0x20), Key(0x20, true), Key(0x12, true));
        Stopwatch openWait = Stopwatch.StartNew();
        GuiInfo shown;
        do { Thread.Sleep(20); shown = State(thread); }
        while (openWait.ElapsedMilliseconds < 1000 && ((shown.Flags & 4) == 0 || shown.MenuOwner != hwnd));
        if ((shown.Flags & 4) == 0 || shown.MenuOwner != hwnd)
            throw new InvalidOperationException("Target system menu was not active; no Escape sent.");
        uint down = Send(Key(0x1b));
        Thread.Sleep(50);
        uint up = Send(Key(0x1b, true));
        Stopwatch wait = Stopwatch.StartNew();
        GuiInfo after;
        // Observe the whole interval so that a transient exit followed by a
        // second popup cannot count as a closed menu.
        do { Thread.Sleep(20); after = State(thread); } while (wait.ElapsedMilliseconds < 2000);
        bool closed = open == 4 && (shown.Flags & 4) != 0 && shown.MenuOwner == hwnd && down == 1 && up == 1 &&
            (after.Flags & 4) == 0;
        int cleanup = 0;
        if (!closed && (after.Flags & 4) != 0 && GetForegroundWindow() == hwnd)
        {
            cleanup = 1; Send(Key(0x1b)); Thread.Sleep(50); Send(Key(0x1b, true)); Thread.Sleep(200);
            if ((State(thread).Flags & 4) != 0 && GetForegroundWindow() == hwnd) PostMessage(hwnd, 0x001F, 0, 0);
        }
        nint foregroundAfter = GetForegroundWindow();
        GetWindowThreadProcessId(foregroundAfter, out uint foregroundPid);
        string foregroundProcess;
        try { using var process = Process.GetProcessById((int)foregroundPid); foregroundProcess = process.ProcessName; }
        catch (ArgumentException) { foregroundProcess = "already-exited"; }
        return new(hwnd.ToInt64(), open, shown.Flags, shown.MenuOwner.ToInt64(), down, up, after.Flags,
            before.Focus.ToInt64(), after.Focus.ToInt64(), foregroundAfter.ToInt64(), foregroundPid, foregroundProcess, after.Active.ToInt64(), closed, cleanup);
    }

    private static GuiInfo State(uint thread)
    {
        var info = new GuiInfo { Size = (uint)Marshal.SizeOf<GuiInfo>() };
        if (!GetGUIThreadInfo(thread, ref info)) throw new InvalidOperationException("GUI state unavailable.");
        return info;
    }
    private static void FocusTarget(nint hwnd)
    {
        uint ignored, current = GetCurrentThreadId();
        uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), out ignored);
        uint target = GetWindowThreadProcessId(hwnd, out ignored);
        bool attachedForeground = foreground != current && foreground != 0 && AttachThreadInput(current, foreground, true);
        bool attachedTarget = target != current && target != foreground && AttachThreadInput(current, target, true);
        try { BringWindowToTop(hwnd); SetForegroundWindow(hwnd); }
        finally
        {
            if (attachedTarget) AttachThreadInput(current, target, false);
            if (attachedForeground) AttachThreadInput(current, foreground, false);
        }
        if (GetForegroundWindow() != hwnd) throw new InvalidOperationException("Cannot acquire isolated foreground HWND.");
    }

    private static Input Key(ushort key, bool released = false) => new() { Type = 1,
        Data = new() { Keyboard = new() { VirtualKey = key, Flags = released ? 2u : 0u } } };
    private static uint Send(params Input[] keys) => SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>());
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputData
    { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort VirtualKey, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct GuiInfo
    { public uint Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] input, int size);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(nint hwnd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint message, nint w, nint l);
}
#endif
