using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Jinnangdai.Shell.Helpers;

// Native content is available before the local WebView and React bundle.
// This is only presentation, never a second startup coordinator/progress clock.
internal static class UiBootPresentation
{
    internal static FrameworkElement Create(string surface)
    {
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(28),
            VerticalAlignment = VerticalAlignment.Center, MaxWidth = 460 };
        if (surface == "tabs")
        {
            panel.Margin = new Thickness(18, 8, 18, 8);
            panel.Children.Add(new TextBlock { Text = "锦囊妙计 · 正在载入本机标题栏", FontSize = 14,
                Foreground = HeroTheme.Brush("HeroTextSecondary") });
            return panel;
        }
        if (surface == "splash")
        {
            var logo = new Image { Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Left };
            var source = new BitmapImage();
            try
            {
                using var stream = Jinnangdai.Assets.StaticAssets.OpenLoadingLogo();
                source.SetSource(stream.AsRandomAccessStream()); logo.Source = source;
                panel.Children.Add(logo);
            }
            catch { /* The brand text below is available even if the image cannot decode. */ }
        }
        panel.Children.Add(new TextBlock { Text = "锦囊妙计", FontSize = 26,
            Foreground = HeroTheme.Brush("HeroTextPrimary") });
        string label = surface switch { "splash" => "正在连接本地启动服务", "settings" => "正在载入设置界面",
            "terminal" => "正在载入运行终端", "overlay" => "正在载入快捷菜单", "update" => "正在载入更新界面", _ => "正在载入本机操作界面" };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 15, TextWrapping = TextWrapping.Wrap,
            Foreground = HeroTheme.Brush("HeroTextPrimary") });
        panel.Children.Add(new TextBlock { Text = "本机界面资源正在载入；远程登录不会阻塞此阶段。", FontSize = 12,
            TextWrapping = TextWrapping.Wrap, Foreground = HeroTheme.Brush("HeroTextSecondary") });
        return panel;
    }
}
