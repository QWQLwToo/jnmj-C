using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Helpers;

// No Core, theme service, WebView, script, configuration or network dependency.
internal sealed class EarlyBootWindow : Window
{
    private readonly StackPanel _root = new() { Spacing = 16 };
    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool IsClosed { get; private set; }

    internal EarlyBootWindow()
    {
        Title = "锦囊妙计 · 启动";
        _root.Children.Add(UiBootPresentation.Create("splash"));
        Content = _root;
        _root.Loaded += (_, _) => _loaded.TrySetResult();
        Closed += (_, _) => { IsClosed = true; _loaded.TrySetCanceled(); };
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(true, false);
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min(area.Width, 560), height = Math.Min(area.Height, 440);
        AppWindow.MoveAndResize(new(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
    }

    internal async Task PresentAsync()
    {
        if (ClientLaunchContext.Current.Diagnostic)
        { AppWindow.IsShownInSwitchers = false; AppWindow.Move(new(-20000, -20000)); AppWindow.Show(false); }
        else Activate();
        await _loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
        // Let the XAML tree and compositor present the branded boot content
        // before Core decryption and construction begin.
        await Task.Delay(50);
        await Task.Yield();
        DiagnosticLog.Write("startup-stage", "native-boot-loaded; next=load-core; not-presentation-timestamp");
    }

    internal void ShowFailure()
    {
        _root.Children.Add(new TextBlock { Text = "本地启动资源无法装载。请修复安装后重试；原有账号和设置不会被清除。",
            Margin = new(28, 0, 28, 0), TextWrapping = TextWrapping.Wrap });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new(28, 0, 28, 20) };
        var retry = new Button { Content = "以兼容模式重试" };
        retry.Click += async (_, _) =>
        {
            retry.IsEnabled = false;
            try { await ClientRestart.RestartAsync(false); }
            catch (Exception error)
            {
                DiagnosticLog.Write("startup-retry", error.GetType().Name);
                retry.IsEnabled = true;
            }
        };
        actions.Children.Add(retry);
        var close = new Button { Content = "退出" }; close.Click += (_, _) => Close(); actions.Children.Add(close);
        _root.Children.Add(actions);
    }
}
