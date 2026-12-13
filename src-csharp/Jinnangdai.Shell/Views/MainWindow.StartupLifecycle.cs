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
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnActivated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated) activated.TrySetResult();
        }

        Activated += OnActivated;
        try
        {
            RevealInSwitcher(bounds);
            Activate();
            await activated.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
            await Task.Yield();
            if (_closed || !AppWindow.IsVisible || !AppWindow.IsShownInSwitchers ||
                _heroTabs is not { IsLoaded: true, IsHitTestVisible: true })
                throw new InvalidOperationException("Startup main window was not visible in the switcher with an interactive surface.");
            DiagnosticLog.Write("startup-surface-interactive", "module=create-main-window");
        }
        finally { Activated -= OnActivated; }
    }
}
