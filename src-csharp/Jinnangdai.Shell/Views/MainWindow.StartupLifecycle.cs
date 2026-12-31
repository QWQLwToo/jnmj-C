using Jinnangdai.Common.Diagnostics;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    internal void RevealInSwitcher(Windows.Graphics.RectInt32 bounds)
    {
        if (_closed) throw new InvalidOperationException("The main window closed before startup handoff.");
        AppWindow.MoveAndResize(bounds);
        AppWindow.IsShownInSwitchers = true;
        AppWindow.Show(true);
    }

    internal async Task ActivateAndWaitForStartupInteractiveAsync(Windows.Graphics.RectInt32 bounds, CancellationToken cancellation)
    {
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
        {
            cancellation.ThrowIfCancellationRequested();
            AppWindow.Show(false);
            await Task.Yield();
            if (_closed || !AppWindow.IsVisible || _heroTabs is not { IsLoaded: true, IsHitTestVisible: true })
                throw new InvalidOperationException("Diagnostic main window did not render its interactive surface.");
            DiagnosticLog.Write("startup-surface-ready", "module=create-main-window; activation=background");
            return;
        }

        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnActivated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated) activated.TrySetResult();
        }

        Activated += OnActivated;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            RevealInSwitcher(bounds);
            Activate();
            try { await activated.Task.WaitAsync(TimeSpan.FromMilliseconds(350), cancellation); }
            catch (TimeoutException)
            {
                // Windows can keep another application's foreground ownership
                // even after showing a fully interactive window.
                DiagnosticLog.Write("startup-activation", "foreground-event-not-observed");
            }
            cancellation.ThrowIfCancellationRequested();
            await Task.Yield();
            DiagnosticLog.Write("startup-window", $"visible={AppWindow.IsVisible}; switcher={AppWindow.IsShownInSwitchers}; loaded={_heroTabs?.IsLoaded}; interactive={_heroTabs?.IsHitTestVisible}; activated={activated.Task.IsCompletedSuccessfully}");
            if (_closed || !AppWindow.IsVisible || !AppWindow.IsShownInSwitchers ||
                _heroTabs is not { IsLoaded: true, IsHitTestVisible: true })
                throw new InvalidOperationException("Startup main window was not visible in the switcher with an interactive surface.");
            DiagnosticLog.Write("startup-surface-interactive", "module=create-main-window");
        }
        finally { Activated -= OnActivated; }
    }
}
