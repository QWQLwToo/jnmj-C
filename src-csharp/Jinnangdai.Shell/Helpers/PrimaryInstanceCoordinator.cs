using System.Diagnostics;
using System.Runtime.InteropServices;
using Jinnangdai.Common.Runtime;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;

namespace Jinnangdai.Shell.Helpers;

internal static class PrimaryInstanceCoordinator
{
    private static AppInstance? _primary;
    private static readonly object Gate = new();
    private static Action? _activate;
    private static bool _pending;
    [DllImport("ole32.dll")]
    private static extern int CoWaitForMultipleHandles(uint flags, uint milliseconds, uint count, nint[] handles, out uint index);
    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);

    internal static bool Register()
    {
        _primary = AppInstance.FindOrRegisterForKey(ClientLaunchContext.Current.InstanceKey);
        if (_primary.IsCurrent)
        {
            _primary.Activated += (_, _) => { lock (Gate) { if (_activate == null) _pending = true; else _activate(); } };
            // Old clients do not register a key. Do not let them share this data
            // directory; a second data-root-aware primary is safe to coexist.
            if (!ClientLaunchContext.Current.Diagnostic && !ClientLaunchContext.Current.IsTrial && Environment.GetEnvironmentVariable("JND_DATA_ROOT") == null)
            {
                var registered = AppInstance.GetInstances().Select(p => (int)p.ProcessId).ToHashSet();
                using var self = Process.GetCurrentProcess();
                foreach (var process in Process.GetProcessesByName("Jinnangdai.Client"))
                using (process)
                    if (process.Id != self.Id && process.SessionId == self.SessionId && !registered.Contains(process.Id))
                        throw new IOException("检测到仍在运行的旧版客户端。请先关闭旧版所有窗口，再启动本版，以免复用账号目录。");
            }
            return true;
        }
        AllowSetForegroundWindow(_primary.ProcessId);
        var completed = new ManualResetEvent(false);
        Exception? error = null;
        var redirect = Task.Run(async () =>
        {
            try { await _primary.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs()); }
            catch (Exception ex) { error = ex; }
            finally { completed.Set(); }
        });
        int status = CoWaitForMultipleHandles(0, 30000, 1, [completed.SafeWaitHandle.DangerousGetHandle()], out _);
        // Never synchronously await the unfinished redirect after CoWait timed
        // out. Keep its signal alive until the producer has actually finished.
        _ = redirect.ContinueWith(_ => completed.Dispose(), TaskScheduler.Default);
        if (status < 0) Marshal.ThrowExceptionForHR(status);
        if (error != null) throw new IOException("无法激活已运行的客户端。", error);
        return false;
    }

    internal static void Bind(DispatcherQueue dispatcher, Action activate)
    {
        lock (Gate)
        {
            _activate = () => dispatcher.TryEnqueue(() => activate());
            if (_pending) { _pending = false; _activate(); }
        }
    }
}
