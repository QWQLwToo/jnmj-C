using Jinnangdai.Common.Runtime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

internal static class StartupProbeWindow
{
    internal static async Task<int> RunAsync(string profile, bool gpu)
    {
        var view = new WebView2();
        var window = new Window { Content = view };
        var completed = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            window.AppWindow.IsShownInSwitchers = false;
            window.AppWindow.MoveAndResize(new(-20000, -20000, 160, 120));
            window.AppWindow.Show(false);
            var environment = await CoreWebView2Environment.CreateWithOptionsAsync(ClientLaunchContext.Current.RuntimeFolder, profile,
                new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = BrowserStartupProbe.BrowserArguments + (gpu ? "" : " --disable-gpu") });
            await view.EnsureCoreWebView2Async(environment);
            var core = view.CoreWebView2;
            core.ProcessFailed += (_, args) =>
            {
                int code = BrowserStartupProbe.FailureCode(args.ProcessFailedKind.ToString());
                if (code != 0) completed.TrySetResult(code);
            };
            core.NavigationCompleted += (_, args) => { if (!args.IsSuccess) completed.TrySetResult(BrowserStartupProbe.NavigationFailed); };
            core.WebMessageReceived += async (_, args) =>
            {
                if (args.TryGetWebMessageAsString() != "painted") return;
                await Task.Delay(350);
                completed.TrySetResult(0);
            };
            core.NavigateToString(BrowserStartupProbe.Page);
            return await completed.Task.WaitAsync(TimeSpan.FromSeconds(6));
        }
        catch (TimeoutException) { return BrowserStartupProbe.TimedOut; }
        catch (Exception) { return BrowserStartupProbe.InitializationFailed; }
        finally { view.Close(); window.Close(); }
    }
}
