using System.Diagnostics;
using Microsoft.UI.Xaml;
#if DEBUG || UPDATE_WINDOW_SMOKE
using System.Runtime.InteropServices;
using System.Text.Json;
#endif

namespace Jinnangdai.Shell.Helpers;

// Calls disappear from ordinary Release builds. Only an explicit isolated
// update smoke run may write these bounded, non-content diagnostic snapshots.
internal static class UpdateActivationTrace
{
    [Conditional("DEBUG"), Conditional("UPDATE_WINDOW_SMOKE")]
    internal static void Record(string stage, Window? window = null, Window? source = null, string? detail = null)
    {
#if DEBUG || UPDATE_WINDOW_SMOKE
        try
        {
            if (!Environment.GetCommandLineArgs().Any(arg => arg is "--update-window-smoke" or "--hero-settings-smoke")) return;
            string root = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
            if (!File.Exists(Path.Combine(root, ".diagnostic-sandbox"))) return;
            nint Hwnd(Window? value) => value == null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(value);
            lock (Gate)
            {
                if (++_sequence > 3000) return;
                nint hwnd = Hwnd(window), origin = Hwnd(source), foreground = GetForegroundWindow();
                GetWindowThreadProcessId(foreground, out uint foregroundPid);
                string folder = Path.Combine(root, "report"); Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "activation-trace.jsonl"), JsonSerializer.Serialize(new
                {
                    sequence = _sequence, ticks = Stopwatch.GetTimestamp(), at = DateTimeOffset.Now,
                    processId = Environment.ProcessId, threadId = Environment.CurrentManagedThreadId, stage, detail,
                    hwnd = hwnd.ToInt64(), exists = IsWindow(hwnd), visible = IsWindowVisible(hwnd),
                    source = origin.ToInt64(), sourceExists = IsWindow(origin), sourceVisible = IsWindowVisible(origin),
                    foreground = foreground.ToInt64(), foregroundPid
                }) + "\n");
            }
        }
        catch { /* Observation must not change command delivery or shutdown. */ }
#endif
    }
#if DEBUG || UPDATE_WINDOW_SMOKE
    private static readonly object Gate = new();
    private static int _sequence;
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
#endif
}
