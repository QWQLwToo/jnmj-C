using System;
using Jinnangdai.Common.Diagnostics;
using System.IO;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell;

public partial class App : Application
{
    private ICoreApp _core;
    private readonly Func<ICoreApp>? _loadCore;
    private readonly Action? _initializeCore;
    private readonly Func<Task<int>>? _browserProbe;
    private MainWindow? _mainWindow;
    private Helpers.StartupCoordinator? _startupCoordinator;
    internal int StartupGeneration => _startupCoordinator?.Generation ?? 0;
    internal bool ReportModulePhase(string moduleId, int generation, Jinnangdai.Common.Runtime.StartupReadiness phase)
        => _startupCoordinator?.ReportModulePhase(moduleId, generation, phase) == true;

    public App(Func<ICoreApp> loadCore, Action<ICoreApp> initializeCore) : this(null!)
    {
        _loadCore = loadCore;
        _initializeCore = () => initializeCore(_core);
    }

    public App(ICoreApp core, Action? initializeCore = null, Func<Task<int>>? browserProbe = null)
    {
        _core = core;
        _initializeCore = initializeCore;
        _browserProbe = browserProbe;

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
        if (_browserProbe != null)
        {
            _ = CompleteBrowserProbeAsync();
            return;
        }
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
        _ = BootstrapAsync();
    }

    private async Task CompleteBrowserProbeAsync()
    {
        try { Environment.ExitCode = await _browserProbe!(); }
        catch (Exception) { Environment.ExitCode = Jinnangdai.Common.Runtime.BrowserStartupProbe.InitializationFailed; }
        finally { Exit(); }
    }

    private async Task BootstrapAsync()
    {
        var boot = new Helpers.EarlyBootWindow();
        bool handedOff = false;
        boot.Closed += (_, _) => { if (!handedOff) Exit(); };
        try
        {
            await boot.PresentAsync();
            if (_loadCore != null) _core = await Task.Run(_loadCore);
            if (boot.IsClosed) return;
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.RecoveryOnly) OpenRecovery();
            else
            {
                var painted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _ = StartAsync(painted);
                await painted.Task.WaitAsync(TimeSpan.FromSeconds(35));
            }
            handedOff = true;
            boot.Close();
        }
        catch (Exception error)
        {
            DiagnosticLog.Write("startup-bootstrap-failure", error.GetType().Name, fatal: true);
            Environment.ExitCode = 1;
            if (!boot.IsClosed) boot.ShowFailure();
        }
    }

    private static void OpenRecovery()
    {
        var recovery = new RecoveryWindow(Jinnangdai.Core.Services.SettingsService.Instance.LastPersistenceError);
        recovery.Activate();
        Helpers.PrimaryInstanceCoordinator.Bind(recovery.DispatcherQueue, recovery.Activate);
    }

    private async Task StartAsync(TaskCompletionSource? bootHandoff = null)
    {
        var startupClock = System.Diagnostics.Stopwatch.StartNew();
        var launch = Jinnangdai.Common.Runtime.ClientLaunchContext.Current;
        var splash = new StartupSplash();
        var lifetime = new CancellationTokenSource();
        var startupStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool handedOff = false;
        splash.Closed += async (_, _) =>
        {
            if (handedOff) { lifetime.Dispose(); return; }
            lifetime.Cancel();
            await startupStopped.Task;
            try { Program.SessionCache?.Dispose(); Program.SessionCache = null; }
            catch (Exception error) { DiagnosticLog.Write("startup-cache-cleanup", error.GetType().Name); }
            if (Environment.ExitCode == 0 && !launch.Diagnostic) Program.RunState?.Complete();
            await DiagnosticLog.ShutdownAsync();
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
        var startup = _startupCoordinator = new Helpers.StartupCoordinator();
        startup.Register(new("session-cache", "临时缓存与运行环境", [], context =>
        {
            Program.SessionCache ??= Jinnangdai.Common.Runtime.SessionCacheManager.Initialize(
                Jinnangdai.Common.Security.RuntimeCachePreparer.InstallationDirectory, launch.SessionId);
            if (!launch.Diagnostic && !launch.IsTrial)
                Program.CacheMaintenance ??= Jinnangdai.Common.Runtime.UserCacheMaintenance.Start(launch);
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm);
            return Task.CompletedTask;
        }, Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm));
        startup.Register(new("initialize-core", "初始化客户端", ["session-cache"], async context =>
        {
            await Task.Run(() => _initializeCore?.Invoke(), context.CancellationToken);
            _core.ConfigureSessionCache(Program.SessionCache);
            splash.ApplyInitializedTheme();
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm);
        }, Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm));
        void PublishComponentUpdates() => splash.DispatcherQueue.TryEnqueue(() =>
            splash.SetComponentUpdates(Jinnangdai.Core.CoreApp.Current?.BuiltInPluginUpdates.ComponentSnapshots ?? []));
        startup.Register(new("component-updates", "检查内置组件更新", ["initialize-core"], context =>
        {
            if (!launch.Diagnostic && Jinnangdai.Core.CoreApp.Current?.BuiltInPluginUpdates is { } updates)
            {
                updates.StateChanged += PublishComponentUpdates;
                PublishComponentUpdates();
                updates.StartStartupPreflight();
            }
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm);
            return Task.CompletedTask;
        }, Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm));
        startup.Register(new("create-main-window", "准备主窗口和浏览器", ["initialize-core"], async context =>
        {
            if (Jinnangdai.Core.Services.SettingsService.Instance.ReadHealth == Jinnangdai.Common.Storage.StorageHealth.Blocked)
                throw new Helpers.StartupModuleException("startup.storage.blocked", "create-main-window");
            var main = _mainWindow = new MainWindow(_core);
            main.Closed += (_, _) =>
            {
                if (handedOff && !launch.Diagnostic && MainWindow.LiveWindows.Count == 0)
                    _ = Helpers.ClientRestart.ShutdownAsync();
            };
            var appWindow = main.AppWindow;
            bounds = new(appWindow.Position.X, appWindow.Position.Y, appWindow.Size.Width, appWindow.Size.Height);
            appWindow.IsShownInSwitchers = false;
            appWindow.Move(new(-20000, -20000));
            appWindow.Show(false);
            await main.PrepareStartupMainAsync().WaitAsync(context.CancellationToken);
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.SurfaceReady);
        }));
        startup.Register(new("settings-surface", "设置窗口", ["create-main-window"], context =>
        {
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm);
            return Task.CompletedTask;
        }, Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm));
        startup.Register(new("terminal-surface", "运行终端", ["settings-surface"], context =>
        {
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm);
            return Task.CompletedTask;
        }, Jinnangdai.Common.Runtime.StartupReadiness.ResourcesWarm));
        startup.Register(new("main-handoff", "显示主窗口", ["terminal-surface", "component-updates"], async context =>
        {
            var main = _mainWindow ?? throw new Helpers.StartupModuleException("startup.window.closed", "main-handoff");
            main.CompleteStartupPreparation();
            await main.ActivateAndWaitForStartupInteractiveAsync(bounds, context.CancellationToken);
            context.CancellationToken.ThrowIfCancellationRequested();
            context.Report(Jinnangdai.Common.Runtime.StartupReadiness.Interactive);
        }, Jinnangdai.Common.Runtime.StartupReadiness.Interactive));
        // Component metadata checks and optional downloads run independently of the
        // local startup readiness modules and never gate the main-surface handoff.
        splash.SetStartupSnapshots(startup.Generation, startup.Snapshot);
        void PublishModule(Jinnangdai.Common.Runtime.StartupModuleSnapshot _) =>
            splash.DispatcherQueue.TryEnqueue(() => splash.SetStartupSnapshots(startup.Generation, startup.Snapshot));
        startup.ModuleChanged += PublishModule;
        try
        {
            // The visible startup UI itself is bundled HeroUI, not a native mock.
            await splash.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30), lifetime.Token);
            bootHandoff?.TrySetResult();
            await startup.RunAsync(lifetime.Token, snapshots => splash.SetStartupSnapshots(startup.Generation, snapshots));
            if (_mainWindow is { } main)
            {
                main.StartupHandoffMilliseconds = startupClock.ElapsedMilliseconds;
                DiagnosticLog.Write("startup-handoff", $"elapsedMs={main.StartupHandoffMilliseconds}");
                startup.MarkInteractive("create-main-window");
                Jinnangdai.Common.Runtime.StartupAttemptState.MarkInteractive(
                    Jinnangdai.Common.Runtime.ClientLaunchContext.Current.StartupAttemptPath,
                    Environment.GetEnvironmentVariable("JND_LAUNCHER_SESSION"));
                Helpers.PrimaryInstanceCoordinator.Bind(main.DispatcherQueue, () => (MainWindow.LiveWindows.LastOrDefault() ?? main).Activate());
            }
            else OpenRecovery();
            handedOff = true;
            splash.Close();
            if (_mainWindow is { } visibleMain)
            {
                visibleMain.BeginSessionRestore();
                if (launch.Diagnostic) _ = Helpers.ReleaseStartupFixture.ExerciseAsync(visibleMain);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            if (_mainWindow is { } cancelledMain) await cancelledMain.CloseForRestartAsync();
            _mainWindow = null;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("launch", ex.ToString(), fatal: true);
            if (_mainWindow is { } main)
            {
                try { await main.CloseForRestartAsync(); }
                catch (Exception cleanupError) { DiagnosticLog.Write("startup-cleanup", cleanupError.GetType().Name); }
            }
            if (lifetime.IsCancellationRequested) return;
            Environment.ExitCode = 1;
            _mainWindow = null;
            if (launch.Diagnostic) splash.Close();
            else splash.ShowFailure(ex is Helpers.StartupModuleException moduleError ? moduleError.Code : ex is TimeoutException ? "startup.module.timeout" : "startup.module.failed");
            bootHandoff?.TrySetResult();
        }
        finally
        {
            startup.ModuleChanged -= PublishModule;
            if (Jinnangdai.Core.CoreApp.Current?.BuiltInPluginUpdates is { } updates)
                updates.StateChanged -= PublishComponentUpdates;
            startupStopped.TrySetResult(); bootHandoff?.TrySetResult();
        }
    }
}
