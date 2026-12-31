using System;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Common.Security;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell;

public static class Program
{
    internal static ClientRunState? RunState { get; private set; }
    internal static SessionCacheManager? SessionCache { get; set; }
    internal static UserCacheMaintenance? CacheMaintenance { get; set; }
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    private const uint MB_OKCANCEL = 0x00000001;
    private const uint MB_ICONINFORMATION = 0x00000040;
    private const int IDOK = 1;

    private static bool CheckWebView2Runtime()
    {
        try
        {
            string version = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
            return !string.IsNullOrEmpty(version);
        }
        catch
        {
            return false;
        }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => DiagnosticLog.Write("fatal", e.ExceptionObject.ToString() ?? "unknown", fatal: true);
        try
        {
            ClientLaunchContext.Configure(args);
            if (args.Length >= 2 && args[0] == BrowserStartupProbe.Argument)
            {
                RunBrowserProbe(args[1], !ClientLaunchContext.Current.GpuFallback);
                return;
            }
            DiagnosticLog.CaptureConsole();
            Run(args);
            if (Environment.ExitCode == 0) RunState?.Complete();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("startup-native", ex.ToString(), fatal: true);
            if (!ClientLaunchContext.Current.Diagnostic && ClientLaunchContext.Current.LauncherSessionId == null)
                MessageBox(IntPtr.Zero, "客户端无法启动，请修复安装并检查 .NET 8、WebView2 和 Windows 运行组件。\n" + ex.GetBaseException().Message,
                    "锦囊妙计 - 运行环境错误", 0x10);
            Environment.ExitCode = 1;
        }
        finally
        {
            CacheMaintenance?.Dispose(); CacheMaintenance = null;
            SessionCache?.Dispose(); SessionCache = null;
            Console.Out.Flush(); Console.Error.Flush();
            DiagnosticLog.ShutdownAsync().GetAwaiter().GetResult();
        }
    }

    private static void RunBrowserProbe(string profile, bool gpu)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(null!, browserProbe: () => Helpers.StartupProbeWindow.RunAsync(profile, gpu));
        });
    }

    private static void Run(string[] args)
    {
#if DEBUG || UPDATE_WINDOW_SMOKE
        if (args.Contains("--settings-smoke") || args.Contains("--native-browser-smoke") || args.Contains("--hero-settings-smoke") || args.Contains("--update-window-smoke"))
        {
            AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
            {
                if (e.Exception is InvalidCastException or FileNotFoundException) DiagnosticLog.Write("ui-first-chance", e.Exception + "\n" + Environment.StackTrace);
            };
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(parameters =>
            {
                var dispatcher = DispatcherQueue.GetForCurrentThread();
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(dispatcher));
                _ = new App(null!);
            });
            return;
        }
#endif
        if (args.Contains("--migrate-install-assets"))
        {
            try
            {
                int oldUiIndex = Array.IndexOf(args, "--legacy-ui-manifest");
                if (oldUiIndex >= 0 && oldUiIndex + 1 < args.Length)
                    Jinnangdai.Common.Installation.InstallerMaintenance.RetireLegacyUiAssets(AppContext.BaseDirectory, args[oldUiIndex + 1],
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "retired-assets"));
                Jinnangdai.Common.Installation.ReleasePackage.PreflightTarget(AppContext.BaseDirectory);
                Jinnangdai.Common.Installation.ReleasePackage.RetireLegacyAssets(AppContext.BaseDirectory);
            }
            catch (Exception ex) { DiagnosticLog.Write("retire-assets", ex.ToString()); Environment.ExitCode = 1; }
            return;
        }
#if !DEBUG
        // Native resource lookup is relative to the client executable. The public
        // launcher prepares a per-user runtime directory before starting WinUI.
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Jinnangdai.Client.pri")))
        {
            if (RuntimeCachePreparer.InstallationDirectory != AppContext.BaseDirectory)
                throw new InvalidDataException("用户运行缓存不完整，请重新从安装目录启动；若仍失败，请修复安装。");
            _ = RuntimeCachePreparer.RequiresRuntimeCache(AppContext.BaseDirectory);
            var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Jinnangdai.exe")) { UseShellExecute = false };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            System.Diagnostics.Process.Start(start);
            return;
        }
#endif

        // 关键：WinUI 3 (CsWinRT) 自定义 Main 入口必须首先初始化 ComWrappers
        WinRT.ComWrappersSupport.InitializeComWrappers();

        if (!Helpers.PrimaryInstanceCoordinator.Register()) return;
        DiagnosticLog.Initialize();
        RunState = new ClientRunState(Path.Combine(ClientLaunchContext.Current.DataRoot, "run-state.json"),
            ClientLaunchContext.Current.SessionId, args.Contains("--restore-normal-startup"), gpuFallback: ClientLaunchContext.Current.GpuFallback,
            launcherSessionId: ClientLaunchContext.Current.LauncherSessionId, safeStartupRetry: args.Contains("--safe-startup-retry"));
        DiagnosticLog.PreviousAbnormalRun = RunState.PreviousAbnormalRun;
        ClientLaunchContext.Current.ApplyRunPolicy(RunState.State.Compatibility, RunState.State.RecoveryOnly);
        DiagnosticLog.Write("launch-policy", $"compatibility={RunState.State.Compatibility}; recoveryOnly={RunState.State.RecoveryOnly}; diagnostic={ClientLaunchContext.Current.Diagnostic}");

        // 检测必备的微软官方 WebView2 运行时环境
        if (!ClientLaunchContext.Current.RecoveryOnly && ClientLaunchContext.Current.RuntimeFolder == null && !CheckWebView2Runtime())
        {
            string msg = "【运行环境提示】\n\n" +
                         "运行《锦囊妙计》微端需要微软官方的「WebView2 运行时」支持。\n" +
                         "检测到当前电脑尚未安装该基础运行组件。这不是病毒，而是运行游戏微端所必需的官方系统底层。\n\n" +
                         "点击【确定】将为您自动打开微软官方安全下载页面，安装后即可畅玩游戏！\n" +
                         "点击【取消】退出程序。";

            int res = MessageBox(IntPtr.Zero, msg, "锦囊妙计 - 缺少必要运行组件", MB_OKCANCEL | MB_ICONINFORMATION);
            if (res == IDOK)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703")
                    {
                        UseShellExecute = true
                    });
                }
                catch { }
            }
            Environment.ExitCode = 1;
            return;
        }

        string appDir = AppDomain.CurrentDomain.BaseDirectory;

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            DiagnosticLog.Write("unobserved-task", e.Exception.ToString());
            e.SetObserved();
        };
        DiagnosticLog.Write("startup-stage", "start-xaml-before-core");
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            _ = new App(() => LoadCore(appDir), core => core.Initialize(appDir, args));
        });
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static ICoreApp LoadCore(string appDir)
    {
        byte[] coreBytes;
        DiagnosticLog.Write("startup-stage", "load-core");
        try
        {
#if DEBUG
            string developmentCore = Path.Combine(appDir, "Jinnangdai.Core.dll");
            coreBytes = File.Exists(Path.Combine(appDir, "Jinnangdai.Resources.dll"))
                ? ResourceAssemblyLoader.ReadCore(appDir) : File.ReadAllBytes(developmentCore);
#else
            coreBytes = ResourceAssemblyLoader.ReadCore(appDir);
#endif
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("resource-load", ex.ToString(), fatal: true);
            Environment.ExitCode = 1;
            throw new InvalidDataException("资源组件缺失、损坏或无法加载，请修复安装。", ex);
        }

        // 内存动态载入程序集，完全不写入磁盘
        Assembly coreAssembly;
        try
        {
            using var ms = new MemoryStream(coreBytes);
            coreAssembly = AssemblyLoadContext.Default.LoadFromStream(ms);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write("core-load", ex.ToString(), fatal: true);
            Environment.ExitCode = 1;
            throw new InvalidDataException("载入核心程序集失败，请修复安装。", ex);
        }
        finally { Array.Clear(coreBytes, 0, coreBytes.Length); }

        // 注册程序集解析器与 Default ALC，使得引用 Jinnangdai.Core 的代码能无缝解析内存中的 coreAssembly
        AssemblyLoadContext.Default.Resolving += (alc, an) =>
        {
            if (an.Name == "Jinnangdai.Core" || an.Name == coreAssembly.GetName().Name)
            {
                return coreAssembly;
            }
            return null;
        };

        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var an = new AssemblyName(e.Name).Name;
            if (an == "Jinnangdai.Core" || an == coreAssembly.GetName().Name)
            {
                return coreAssembly;
            }
            return null;
        };

        Type? coreType = coreAssembly.GetType("Jinnangdai.Core.CoreApp");
        if (coreType == null)
        {
            Environment.ExitCode = 1;
            throw new InvalidDataException("核心入口类型不存在，请修复安装。");
        }

        return (ICoreApp)Activator.CreateInstance(coreType)!;
    }
}
