#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jinnangdai.Installer;

// Offscreen visual inspection only. Never invokes installation, launch or removal.
internal static class InstallerUiSmoke
{
    internal static void Run(App app, string output)
    {
        Directory.CreateDirectory(output);
        var report = new List<string>();
        try
        {
            foreach (bool dark in new[] { false, true })
            {
                app.ApplyPalette(dark);
                var window = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
                window.Show();
                try
                {
                    foreach (string state in new[] { "ready", "upgrade", "progress", "error" })
                    {
                        ((FrameworkElement)window.FindName("BrdUpdateNotice")).Visibility = state == "ready" ? Visibility.Collapsed : Visibility.Visible;
                        ((FrameworkElement)window.FindName("ProgressArea")).Visibility = state is "progress" or "error" ? Visibility.Visible : Visibility.Collapsed;
                        ((ProgressBar)window.FindName("PrgBar")).Value = 65;
                        ((TextBlock)window.FindName("TxtStatus")).Text = state == "error" ? "安装未完成：请选择可写入的目录后重试。" : "正在准备客户端文件… 65%";
                        ((Button)window.FindName("BtnInstall")).IsEnabled = state != "progress";
                        window.UpdateLayout();
                        var root = (FrameworkElement)window.Content;
                        foreach (string name in new[] { "TxtPath", "BtnInstall", "ProgressArea", "BrdUpdateNotice" })
                        {
                            var element = (FrameworkElement)window.FindName(name);
                            if (!element.IsVisible) continue;
                            var bounds = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
                            if (bounds.Top < -1 || bounds.Bottom > root.ActualHeight + 1) throw new InvalidOperationException("Installer content overflow: " + state + "/" + name);
                        }
                        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(window);
                        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        string label = (dark ? "Dark" : "Light") + "-" + state;
                        using var file = File.Create(Path.Combine(output, "installer-" + label + ".png")); encoder.Save(file);
                        report.Add("INSTALLER_UI_OK " + label);
                    }
                }
                finally { window.Close(); }
            }
        }
        catch (Exception ex) { report.Add("INSTALLER_UI_FAILED " + ex); Environment.ExitCode = 1; }
        finally { File.WriteAllLines(Path.Combine(output, "installer-result.txt"), report); app.Shutdown(Environment.ExitCode); }
    }
}
#endif
