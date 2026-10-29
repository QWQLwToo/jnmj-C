using System;
using System.IO;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell;

public partial class App : Application
{
    private readonly ICoreApp _core;
    private MainWindow? _mainWindow;

    public App(ICoreApp core)
    {
        _core = core;

        // 全局未处理异常托底保险：阻止进程被系统强杀闪退，记录故障并保护运行
        this.UnhandledException += (s, e) =>
        {
            e.Handled = true;
            try
            {
                string crashLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [WinUI Recovered] {e.Message}\n{e.Exception}\nStackTrace:\n{e.Exception?.StackTrace}\n\n");
            }
            catch { }
        };

        this.InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        try
        {
            _mainWindow = new MainWindow(_core);
            _mainWindow.Activate();
        }
        catch (Exception ex)
        {
            try
            {
                string crashLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [OnLaunched Crash] {ex}\nStackTrace:\n{ex.StackTrace}\n\n");
            }
            catch { }
            throw;
        }
    }
}
