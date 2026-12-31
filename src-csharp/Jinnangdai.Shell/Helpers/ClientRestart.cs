using System.Diagnostics;
using Jinnangdai.Common.Security;
using Jinnangdai.Shell.Views;

namespace Jinnangdai.Shell.Helpers;

internal static class ClientRestart
{
    private static Task? _shutdown;
    internal static Task ShutdownAsync() => _shutdown ??= ShutdownCoreAsync();
    private static async Task ShutdownCoreAsync()
    {
        await ClientUpdateWindows.ShutdownAsync();
        foreach (var window in MainWindow.LiveWindows.ToArray()) await window.CloseForRestartAsync();
        Program.SessionCache?.Dispose(); Program.SessionCache = null;
        Program.RunState?.Complete();
        await Jinnangdai.Common.Diagnostics.DiagnosticLog.ShutdownAsync();
        Microsoft.UI.Xaml.Application.Current.Exit();
    }
    internal static async Task RestartAsync(bool normal)
    {
        if (!normal) Program.RunState?.AllowCompatibilityRetry();
        using var self = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(Path.Combine(RuntimeCachePreparer.InstallationDirectory, "Jinnangdai.exe")) { UseShellExecute = false };
        start.ArgumentList.Add($"--wait-for-exit={self.Id},{self.StartTime.ToUniversalTime().Ticks}");
        if (normal) start.ArgumentList.Add("--restore-normal-startup");
        Process.Start(start)?.Dispose();
        await ShutdownAsync();
    }
}
