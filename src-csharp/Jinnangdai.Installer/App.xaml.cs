using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Jinnangdai.Common.Presentation;
using Jinnangdai.Installer.Services;

namespace Jinnangdai.Installer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplyPalette();

        string[] args = e.Args;
#if DEBUG
        if (args.Length == 2 && args[0] == "--ui-smoke")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Dispatcher.BeginInvoke(new Action(() => InstallerUiSmoke.Run(this, args[1])));
            return;
        }
#endif
        if (args.Contains("/S", StringComparer.OrdinalIgnoreCase) || args.Contains("--silent", StringComparer.OrdinalIgnoreCase))
        {
            // 静默覆盖安装模式
            string defaultPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Jinnangdai");
            string targetDir = defaultPath;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("/D", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    targetDir = args[i + 1].Trim('"');
                    break;
                }
                if (args[i].StartsWith("/D=", StringComparison.OrdinalIgnoreCase))
                {
                    targetDir = args[i].Substring(3).Trim('"');
                    break;
                }
            }

            try
            {
                InstallEngine.ExecuteInstall(targetDir, createShortcuts: true, isSilent: true);
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                string logFile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai_install_error.log");
                System.IO.File.WriteAllText(logFile, ex.ToString());
                Console.Error.WriteLine($"[安装失败] {ex.Message}");
                Environment.Exit(1);
            }
        }
        else if (args.Contains("/U", StringComparer.OrdinalIgnoreCase) || args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
        {
            // 卸载模式
            try
            {
                InstallEngine.ExecuteUninstall();
                MessageBox.Show("锦囊妙计客户端已成功卸载！", "卸载完成", MessageBoxButton.OK, MessageBoxImage.Information);
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"卸载失败：{ex.Message}", "卸载错误", MessageBoxButton.OK, MessageBoxImage.Error);
                Environment.Exit(1);
            }
        }
    }

    internal void ApplyPalette(bool? forcedDark = null)
    {
        // Match the Windows app preference without pulling WinUI into the installer.
        bool dark = false;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            dark = key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch { }
        if (forcedDark.HasValue) dark = forcedDark.Value;
        var palette = HeroThemeTokens.For(dark);
        Resources["HeroControlHeight"] = HeroThemeTokens.ControlHeight;
        Resources["HeroControlRadius"] = new CornerRadius(HeroThemeTokens.ControlRadius);
        Resources["HeroCardRadius"] = new CornerRadius(HeroThemeTokens.CardRadius);
        foreach (var pair in new Dictionary<string, string>
        {
            ["HeroBackground"] = palette.Background, ["HeroSurface"] = palette.Surface,
            ["HeroElevated"] = palette.Elevated, ["HeroBorder"] = palette.Border,
            ["HeroTextPrimary"] = palette.Text, ["HeroTextSecondary"] = palette.Muted,
            ["HeroPrimary"] = palette.Accent, ["HeroOnPrimary"] = palette.OnAccent,
            ["HeroPrimarySoft"] = palette.AccentSoft, ["HeroSuccess"] = palette.Success,
            ["HeroDanger"] = palette.Danger
        }) Resources[pair.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Value));
    }
}
