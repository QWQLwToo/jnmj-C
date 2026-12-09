using System;
using Jinnangdai.Common.Diagnostics;
using System.IO;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell;

public partial class App : Application
{
    private readonly ICoreApp _core;
    private readonly Action? _initializeCore;
    private MainWindow? _mainWindow;

    public App(ICoreApp core, Action? initializeCore = null)
    {
        _core = core;
        _initializeCore = initializeCore;

        this.UnhandledException += (_, e) =>
        {
            // Fatal UI faults must not leave corrupted state running indefinitely.
            DiagnosticLog.Write("fatal-ui", e.Exception?.ToString() ?? e.Message, fatal: true);
            Environment.ExitCode = 1;
#if DEBUG
            if (Environment.GetCommandLineArgs().Contains("--settings-smoke"))
            {
                e.Handled = true;
                Helpers.SettingsSmoke.RecordFailure((e.Exception?.ToString() ?? e.Message) + "\nUnhandled event stack:\n" + Environment.StackTrace);
            }
#endif
        };

        this.InitializeComponent();
#if DEBUG
        if (Environment.GetCommandLineArgs().Contains("--settings-smoke"))
        {
            DebugSettings.IsXamlResourceReferenceTracingEnabled = true;
            DebugSettings.XamlResourceReferenceFailed += (_, e) => DiagnosticLog.Write("xaml-resource", e.Message);
            DebugSettings.BindingFailed += (_, e) => DiagnosticLog.Write("xaml-binding", e.Message);
        }
#endif
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        Jinnangdai.Common.Runtime.ClientShutdown.Handler = () =>
        {
            var completion = new System.Threading.Tasks.TaskCompletionSource(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            if (!dispatcher.TryEnqueue(async () =>
            {
                try { await Helpers.ClientRestart.ShutdownAsync(); completion.TrySetResult(); }
                catch (Exception ex) { DiagnosticLog.Write("shutdown", ex.ToString()); completion.TrySetException(ex); }
            })) completion.TrySetException(new InvalidOperationException("窗口调度器已关闭。"));
            return completion.Task;
        };
        DiagnosticLog.Write("startup-stage", "app-launched");
#if DEBUG || UPDATE_WINDOW_SMOKE
        if (Environment.GetCommandLineArgs().Contains("--update-window-smoke"))
        {
            _ = Helpers.UpdateWindowSmoke.RunAsync();
            return;
        }
#endif
#if DEBUG
        if (Environment.GetCommandLineArgs().Contains("--hero-settings-smoke"))
        {
            _ = Helpers.HeroSettingsSmoke.RunAsync();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--native-browser-smoke"))
        {
            _ = Helpers.NativeBrowserSmoke.RunAsync();
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--settings-smoke"))
        {
            _ = Helpers.SettingsSmoke.RunAsync();
            return;
        }
#endif
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.RecoveryOnly)
        {
            OpenRecovery();
            return;
        }
        _ = StartAsync();
    }

    private static void OpenRecovery()
    {
        var recovery = new RecoveryWindow(Jinnangdai.Core.Services.SettingsService.Instance.LastPersistenceError);
        recovery.Activate();
        Helpers.PrimaryInstanceCoordinator.Bind(recovery.DispatcherQueue, recovery.Activate);
    }

    private async Task StartAsync()
    {
        var startupClock = System.Diagnostics.Stopwatch.StartNew();
        var launch = Jinnangdai.Common.Runtime.ClientLaunchContext.Current;
        var splash = new StartupSplash();
        var lifetime = new CancellationTokenSource();
        bool handedOff = false;
        splash.Closed += (_, _) =>
        {
            if (handedOff) { lifetime.Dispose(); return; }
            lifetime.Cancel();
            lifetime.Dispose();
            if (launch.Diagnostic) Environment.ExitCode = 1;
            Exit();
        };
        if (launch.Diagnostic)
        {
            splash.AppWindow.Move(new(-20000, -20000));
            splash.AppWindow.IsShownInSwitchers = false;
            splash.AppWindow.Show(false);
        }
        else splash.Activate();
        Helpers.PrimaryInstanceCoordinator.Bind(splash.DispatcherQueue, () => splash.Activate());
        Windows.Graphics.RectInt32 bounds = default;
        var startup = new Helpers.StartupCoordinator();
        startup.Add("initialize-core", "正在初始化客户端", token => Task.Run(() => _initializeCore?.Invoke(), token));
        startup.Add("create-main-window", "正在准备主窗口和浏览器", async token =>
        {
            if (Jinnangdai.Core.Services.SettingsService.Instance.ReadHealth == Jinnangdai.Common.Storage.StorageHealth.Blocked) return;
            var main = _mainWindow = new MainWindow(_core);
            var appWindow = main.AppWindow;
            bounds = new(appWindow.Position.X, appWindow.Position.Y, appWindow.Size.Width, appWindow.Size.Height);
            appWindow.IsShownInSwitchers = false;
            appWindow.Move(new(-20000, -20000));
            appWindow.Show(false);
            await main.PrepareStartupMainAsync().WaitAsync(token);
        }, "initialize-core");
        startup.Add("prepare-menus", "正在准备菜单和登录界面", token => _mainWindow is { } main ? Helpers.HeroOverlayWindow.PrepareStartupAsync(main).WaitAsync(token) : Task.CompletedTask, "create-main-window");
        startup.Add("prepare-settings", "正在准备设置窗口", token => _mainWindow?.PrepareStartupSettingsAsync(token) ?? Task.CompletedTask, "create-main-window");
        startup.Add("prepare-terminal", "正在准备运行终端", token => _mainWindow?.PrepareStartupTerminalAsync(token) ?? Task.CompletedTask, "prepare-settings");
        startup.Add("prepare-update", "正在准备更新窗口", token => _mainWindow is { } main ? Helpers.ClientUpdateWindows.PrepareAsync(token) : Task.CompletedTask, "create-main-window");
        splash.SetModules(startup.Labels);
        try
        {
            // The visible startup UI itself is bundled HeroUI, not a native mock.
            await splash.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30), lifetime.Token);
            await startup.RunAsync(splash, lifetime.Token);
            if (_mainWindow is { } main)
            {
                main.CompleteStartupPreparation();
                main.StartupHandoffMilliseconds = startupClock.ElapsedMilliseconds;
                DiagnosticLog.Write("startup-handoff", $"elapsedMs={main.StartupHandoffMilliseconds}");
                main.AppWindow.Hide();
                main.AppWindow.MoveAndResize(bounds);
                main.AppWindow.IsShownInSwitchers = true;
                main.Activate();
                Helpers.PrimaryInstanceCoordinator.Bind(main.DispatcherQueue, () => (MainWindow.LiveWindows.LastOrDefault() ?? main).Activate());
                if (launch.Diagnostic) _ = Helpers.ReleaseStartupFixture.ExerciseAsync(main);
            }
            else OpenRecovery();
            handedOff = true;
            splash.Close();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            DiagnosticLog.Write("launch", ex.ToString(), fatal: true);
            if (_mainWindow is { } main)
            {
                try { await main.CloseForRestartAsync(); }
                catch (Exception cleanupError) { DiagnosticLog.Write("startup-cleanup", cleanupError.GetType().Name); }
            }
            if (lifetime.IsCancellationRequested) return;
            _mainWindow = null;
            if (launch.Diagnostic) splash.Close();
            else splash.ShowFailure(ex is TimeoutException);
        }
    }
}
