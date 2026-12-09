using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Updater;
using Jinnangdai.Shell.Views;

namespace Jinnangdai.Shell.Helpers;

// All main/settings windows share this process-wide owner. The existing primary
// instance coordinator prevents another client process for the same data root.
internal static class ClientUpdateWindows
{
    private static ClientUpdateSession? _session;
    private static ClientUpdateWindow? _window;
    private static bool _stopping;
    internal static ClientUpdateWindow? Current => _window;
    internal static bool HasActiveWork => _session?.Snapshot.Busy == true;
    internal static ClientUpdateSession Session => _session ??= new(new OverwriteUpdater(), SettingsService.Instance.Current.UpdateChannel);
#if DEBUG || UPDATE_WINDOW_SMOKE
    internal static void UseSmokeSession(ClientUpdateSession session)
    {
        if (_session != null || _window != null) throw new InvalidOperationException("Smoke session must precede all windows.");
        _session = session;
    }
#endif
    internal static void Show(Microsoft.UI.Xaml.Window? activationSource = null)
    {
        UpdateActivationTrace.Record("update.owner.show", _window, activationSource, $"stopping={_stopping}");
        if (_stopping) return;
        _window ??= new ClientUpdateWindow(Session);
        _window.ShowProgress(activationSource);
    }
    internal static Task PrepareAsync(CancellationToken cancellation)
    {
        if (_stopping) return Task.CompletedTask;
        _window ??= new ClientUpdateWindow(Session);
        return _window.PrepareAsync(cancellation);
    }
    internal static async Task ShutdownAsync()
    {
        _stopping = true;
        if (_session != null) await _session.StopAsync();
        _window?.CloseForExit(); _window = null;
    }
}
