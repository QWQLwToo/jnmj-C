using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;

namespace Jinnangdai.Shell.Views;

internal sealed class StartupSplash : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);
    private readonly TextBlock _stage = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { Maximum = 1 };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly Button _retry = new() { Content = "以兼容模式重试" };
    private readonly Image _logo = new() { Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left };

    internal StartupSplash()
    {
        Title = "锦囊妙计";
        var panel = new StackPanel { Padding = new Thickness(28), Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(_logo);
        panel.Children.Add(new TextBlock { Text = Title, FontSize = 25, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(_stage);
        panel.Children.Add(_progress);
        _actions.Children.Add(_retry);
        var exit = new Button { Content = "退出" };
        exit.Click += (_, _) => Close();
        _actions.Children.Add(exit);
        panel.Children.Add(_actions);
        Content = panel;
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = Math.Max(1, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0);
        int width = (int)(420 * scale), height = (int)(285 * scale);
        AppWindow.MoveAndResize(new(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        AppThemeService.Register(this);
        _ = LoadLogoAsync();
        _retry.Click += async (_, _) =>
        {
            _retry.IsEnabled = false;
            try { await ClientRestart.RestartAsync(false); }
            catch (Exception error)
            {
                DiagnosticLog.Write("startup-retry", error.GetType().Name);
                _stage.Text = "无法重新启动，请退出后再打开客户端。";
                _retry.IsEnabled = true;
            }
        };
    }

    internal void ShowStage(string label, int completed, int total)
    {
        _stage.Text = label;
        _progress.Maximum = total;
        _progress.Value = completed;
    }

    internal void ShowFailure(bool timedOut)
    {
        _stage.Text += timedOut ? "超时，请重试。" : "失败，请重试。";
        _actions.Visibility = Visibility.Visible;
        _retry.Focus(FocusState.Programmatic);
    }

    private async Task LoadLogoAsync()
    {
        try
        {
            using var logo = Jinnangdai.Assets.StaticAssets.OpenLoadingLogo();
            using var memory = new MemoryStream();
            await logo.CopyToAsync(memory);
            memory.Position = 0;
            using var source = memory.AsRandomAccessStream();
            var image = new BitmapImage();
            await image.SetSourceAsync(source);
            _logo.Source = image;
        }
        catch (Exception error) { DiagnosticLog.Write("startup-logo", error.GetType().Name); }
    }
}
