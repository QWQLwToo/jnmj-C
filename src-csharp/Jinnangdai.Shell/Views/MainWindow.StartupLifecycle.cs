using Jinnangdai.Common.Diagnostics;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    internal async Task ActivateAndWaitForStartupInteractiveAsync(CancellationToken cancellation)
    {
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnActivated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated) activated.TrySetResult();
        }

        Activated += OnActivated;
        try
        {
            Activate();
            await activated.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
            await Task.Yield();
            if (_closed || _heroTabs is not { IsLoaded: true, IsHitTestVisible: true })
                throw new InvalidOperationException("Startup main surface did not become interactive.");
            DiagnosticLog.Write("startup-surface-interactive", "module=create-main-window");
        }
        finally { Activated -= OnActivated; }
    }
}
