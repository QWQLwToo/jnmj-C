using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Jinnangdai.Installer.Services;
using Microsoft.Win32;

namespace Jinnangdai.Installer;

public partial class MainWindow : Window
{
    private string _installedPath = string.Empty;

    public MainWindow()
    {
        InitializeComponent();

        string defaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Jinnangdai");

        if (InstallEngine.IsInstalled(out string? existingPath) && !string.IsNullOrEmpty(existingPath))
        {
            _installedPath = existingPath;
            TxtPath.Text = existingPath;
            BtnInstall.Content = "覆盖更新";
            BrdUpdateNotice.Visibility = Visibility.Visible;
            TxtSubtitle.Text = "检测到已安装版本 · 正在准备就地覆盖升级";
        }
        else
        {
            TxtPath.Text = defaultPath;
        }
    }

    private void BtnBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择安装目录",
            InitialDirectory = TxtPath.Text
        };

        if (dialog.ShowDialog() == true)
        {
            TxtPath.Text = dialog.FolderName;
        }
    }

    private async void BtnInstall_Click(object sender, RoutedEventArgs e)
    {
        string targetDir = TxtPath.Text.Trim();
        if (string.IsNullOrEmpty(targetDir)) return;

        BtnInstall.IsEnabled = false;
        BtnCancel.IsEnabled = false;
        TxtPath.IsEnabled = false;
        ChkShortcut.IsEnabled = false;
        ProgressArea.Visibility = Visibility.Visible;

        bool createShortcuts = ChkShortcut.IsChecked ?? true;

        try
        {
            await Task.Run(() =>
            {
                InstallEngine.ExecuteInstall(targetDir, createShortcuts, isSilent: false, onProgress: (pct, msg) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        PrgBar.Value = pct;
                        TxtStatus.Text = msg;
                    });
                });
            });
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "安装未完成：" + ex.Message;
            BtnInstall.IsEnabled = BtnCancel.IsEnabled = TxtPath.IsEnabled = ChkShortcut.IsEnabled = true;
            MessageBox.Show(this, "安装未完成，用户账号数据未被清理。请修正目录或权限后重试。\n\n" + ex.Message, "锦囊妙计", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _installedPath = targetDir;
        BtnInstall.Visibility = Visibility.Collapsed;
        BtnCancel.Visibility = Visibility.Collapsed;
        BtnLaunch.Visibility = Visibility.Visible;
        TxtStatus.Text = "锦囊妙计已就绪！";
    }

    private void BtnLaunch_Click(object sender, RoutedEventArgs e)
    {
        string exe = Path.Combine(_installedPath, "Jinnangdai.exe");
        if (!File.Exists(exe)) exe = Path.Combine(_installedPath, "Jinnangdai.Client.exe");
        if (!File.Exists(exe)) exe = Path.Combine(_installedPath, "Jinnangdai.Shell.exe");

        try
        {
            InteractiveUserLauncher.Launch(exe);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "启动失败，请从桌面快捷方式重试。\n\n" + ex.Message, "锦囊妙计", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
