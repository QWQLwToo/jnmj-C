using System.Diagnostics;
using System.Security.Principal;
using System.Windows.Forms;
using Jinnangdai.Common;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Jinnangdai.Win7;

internal static class Program
{
    internal const string Title = "锦囊妙计 · Windows 7 专版";
    internal static readonly string DataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jinnangdai-Win7");
    internal static readonly string RuntimeDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebView2-109");
    private static string GpuPreference => Path.Combine(DataRoot, "disable-gpu");
    internal static bool HardwareAccelerationEnabled => !File.Exists(GpuPreference);

    [STAThread]
    private static int Main(string[] args)
    {
        string session = Guid.NewGuid().ToString("N");
        try
        {
            var os = Environment.OSVersion.Version;
            if (!Environment.Is64BitOperatingSystem || os < new Version(6, 1, 7601))
                throw new PlatformNotSupportedException("此版本需要 Windows 7 SP1 x64，32 位 Windows 不受支持。");
            if (args.Length >= 2 && args[0] == BrowserStartupProbe.Argument)
                return RunBrowserProbe(args[1], !args.Contains("--gpu-fallback"));
            if (args.Length >= 2 && args[0] == "--client" && Guid.TryParseExact(args[1], "N", out _))
                return RunClient(args[1], !args.Contains("--gpu-fallback"));

            using var identity = WindowsIdentity.GetCurrent();
            using var instance = new Mutex(true, @"Local\Jinnangdai.Win7." + identity.User?.Value, out bool primary);
            if (!primary) return 0;
            StartupLog.Write(session, "launcher-start", $"version={ClientVersionInfo.RawVersion}; {HardwareProfile.Describe()}");
            string runtimeExe = Path.Combine(RuntimeDirectory, "msedgewebview2.exe");
            if (!File.Exists(runtimeExe) || FileVersionInfo.GetVersionInfo(runtimeExe).FileMajorPart != 109)
                throw new FileNotFoundException("缺少 WebView2 109 固定运行时，请重新安装 Windows 7 专版。");
            bool gpu = HardwareAccelerationEnabled && !args.Contains("--gpu-fallback");
            int probe = BrowserStartupProbe.Run(Application.ExecutablePath, gpu, message => StartupLog.Write(session, "webview-probe", message));
            if (gpu && probe != 0)
            {
                gpu = false;
                BrowserStartupProbe.Run(Application.ExecutablePath, false, message => StartupLog.Write(session, "webview-probe-software", message));
            }
            int result = WaitForClient(session, gpu);
            if (result != 0 && gpu && !File.Exists(StartupReadyPath(session)))
            {
                StartupLog.Write(session, "compatibility-retry", "gpu=False");
                result = WaitForClient(session, gpu: false);
            }
            if (result != 0) ShowFailure($"客户端异常退出（0x{result:X8}）。", session);
            return result;
        }
        catch (Exception error)
        {
            StartupLog.Write(session, "startup-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
            ShowFailure(error is PlatformNotSupportedException or FileNotFoundException ? error.Message : "客户端无法启动。请检查 .NET Framework 4.8 与安装目录。", session);
            return 1;
        }
        finally
        {
            try { File.Delete(StartupReadyPath(session)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string StartupReadyPath(string session) => Path.Combine(DataRoot, $"startup-{session}.ready");

    internal static void MarkReady(string session)
    {
        try { File.WriteAllText(StartupReadyPath(session), string.Empty); }
        catch (IOException error) { StartupLog.Write(session, "startup-ready-marker-failure", $"code=0x{error.HResult:X8}"); }
        catch (UnauthorizedAccessException error) { StartupLog.Write(session, "startup-ready-marker-failure", $"code=0x{error.HResult:X8}"); }
    }

    internal static void SaveHardwareAcceleration(bool enabled)
    {
        Directory.CreateDirectory(DataRoot);
        if (enabled) File.Delete(GpuPreference);
        else File.WriteAllText(GpuPreference, string.Empty);
    }

    private static int WaitForClient(string session, bool gpu)
    {
        var start = new ProcessStartInfo(Application.ExecutablePath, $"--client {session}" + (gpu ? "" : " --gpu-fallback")) { UseShellExecute = false };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动客户端进程。");
        StartupLog.Write(session, "client-start", $"pid={process.Id}; gpu={gpu}");
        var startup = Stopwatch.StartNew();
        string readyPath = StartupReadyPath(session);
        while (!process.WaitForExit(250) && !File.Exists(readyPath))
        {
            if (startup.Elapsed < TimeSpan.FromSeconds(90)) continue;
            StartupLog.Write(session, "startup-timeout", $"pid={process.Id}; gpu={gpu}; elapsedMs={startup.ElapsedMilliseconds}");
            BrowserStartupProbe.StopProcessTree(process);
            return BrowserStartupProbe.TimedOut;
        }
        process.WaitForExit();
        StartupLog.Write(session, "client-exit", $"pid={process.Id}; code=0x{process.ExitCode:X8}; gpu={gpu}; interactive={File.Exists(readyPath)}");
        return process.ExitCode;
    }

    private static int RunClient(string session, bool gpu)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => StartupLog.Write(session, "fatal", args.ExceptionObject is Exception error
            ? $"type={error.GetType().Name}; code=0x{error.HResult:X8}" : "unknown");
        try
        {
            using var window = new GameWindow(session, gpu);
            Application.Run(window);
            return window.ExitCode;
        }
        catch (Exception error)
        {
            StartupLog.Write(session, "client-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
            return 1;
        }
    }

    private static int RunBrowserProbe(string profile, bool gpu)
    {
        using var window = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Left = -20000, Top = -20000, Width = 160, Height = 120 };
        var browser = new WebView2 { Dock = DockStyle.Fill };
        window.Controls.Add(browser);
        int result = BrowserStartupProbe.TimedOut;
        void Finish(int code)
        {
            if (window.IsDisposed) return;
            result = code;
            window.BeginInvoke((Action)window.Close);
        }
        bool finished = false;
        void Complete(int code)
        {
            if (finished) return;
            finished = true;
            Finish(code);
        }
        window.Shown += async (_, _) =>
        {
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(RuntimeDirectory, profile,
                    new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = BrowserStartupProbe.BrowserArguments + (gpu ? "" : " --disable-gpu") });
                await browser.EnsureCoreWebView2Async(environment);
                var core = browser.CoreWebView2;
                core.ProcessFailed += (_, args) =>
                {
                    int code = BrowserStartupProbe.FailureCode(args.ProcessFailedKind.ToString());
                    if (code != 0) Complete(code);
                };
                core.NavigationCompleted += (_, args) => { if (!args.IsSuccess) Complete(BrowserStartupProbe.NavigationFailed); };
                core.WebMessageReceived += async (_, args) =>
                {
                    if (args.TryGetWebMessageAsString() != "painted") return;
                    await Task.Delay(350);
                    Complete(0);
                };
                core.NavigateToString(BrowserStartupProbe.Page);
            }
            catch (Exception) { Complete(BrowserStartupProbe.InitializationFailed); }
        };
        Application.Run(window);
        return result;
    }

    private static void ShowFailure(string message, string session)
    {
        if (MessageBox.Show(message + "\n\n是否导出诊断？", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Error) != DialogResult.Yes) return;
        try { MessageBox.Show(StartupLog.Export(session), Title); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { MessageBox.Show("无法写入本地诊断报告。", Title); }
    }
}
