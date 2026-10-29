using System;
using System.Linq;
using System.Windows;
using Jinnangdai.Installer.Services;

namespace Jinnangdai.Installer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string[] args = e.Args;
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
}
