using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Launcher.Security;
using Jinnangdai.Launcher.Runtime;

namespace Jinnangdai.Launcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var environment = new WindowsEnvironment(args.Contains("--diagnostic-startup"));
        environment.LogStart(args);
        return LauncherPolicy.Run(environment, args);
    }

    private sealed class WindowsEnvironment(bool diagnostic) : ILauncherEnvironment
    {
        private readonly string _directory = RuntimeCachePreparer.InstallationDirectory;
        private string? _dotNetRoot;
        private readonly bool _diagnostic = diagnostic;
        private readonly string _session = Guid.NewGuid().ToString("N");
        public bool ClientExists => File.Exists(Path.Combine(_directory, LauncherPolicy.ClientExecutable));
        public bool HasDotNet8X64() => (_dotNetRoot = RuntimeDiscovery.FindDotNet8X64(_directory)) != null;
        public bool HasWebView2() => RuntimeDiscovery.HasWebView2(_directory);
        public DependencyAction ShowDependency(DependencyPrompt prompt)
        {
            WriteLauncherLog("dependency-missing", prompt.Component);
            return _diagnostic ? DependencyAction.Close : NativeDialog.Show(prompt);
        }
        public void ShowError(string message)
        {
            WriteLauncherLog("launcher-error", message);
            if (_diagnostic && Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } root)
            {
                try
                {
                    Directory.CreateDirectory(root);
                    File.AppendAllText(Path.Combine(root, "launcher-error.txt"), $"{DateTimeOffset.UtcNow:O} {message.Replace('\r', ' ').Replace('\n', ' ')}{Environment.NewLine}");
                }
                catch { }
            }
            else
            {
                NativeDialog.ShowError(message + "\n\n启动日志：" + Path.Combine(LocalLogDirectory, "launcher.log"));
            }
        }
        public void OpenDownload(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        public void LogStart(IReadOnlyList<string> args)
        {
            try
            {
                string clientVersion = FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion ?? "unknown";
                WriteLauncherLog("launcher-start", $"client={clientVersion}; {HardwareProfile.Describe()}; gpuFallback={args.Contains("--gpu-fallback")}");
            }
            catch { }
        }

        public void StartClient(IReadOnlyList<string> args)
        {
            bool lowResourceDevice = HardwareProfile.IsLowResourceDevice;
            bool requiresCache = RuntimeCachePreparer.RequiresRuntimeCache(_directory);
            bool disableIntrinsics = false;
            string trialMarker = Path.Combine(_directory, "trial-flavor.txt");
            if (File.Exists(trialMarker))
            {
                string flavor = File.ReadAllText(trialMarker).Trim();
                if (flavor is not ("A" or "B")) throw new InvalidDataException("试用版标记无效。");
                Environment.SetEnvironmentVariable("JND_DATA_ROOT", Runtime.TrialDataPolicy.ResolveRoot(flavor, Environment.GetEnvironmentVariable("JND_DATA_ROOT"), _diagnostic));
            }
            var forwarded = args.Where(a => !a.StartsWith("--wait-for-exit=", StringComparison.Ordinal)).ToArray();
            foreach (var argument in args.Where(a => a.StartsWith("--wait-for-exit=", StringComparison.Ordinal)))
            {
                var identity = argument[16..].Split(',');
                if (identity.Length != 2 || !int.TryParse(identity[0], out int pid) || !long.TryParse(identity[1], out long ticks))
                    throw new ArgumentException("重启进程标识无效。");
                try
                {
                    using var previous = Process.GetProcessById(pid);
                    if (previous.StartTime.ToUniversalTime().Ticks == ticks && !previous.WaitForExit(30000))
                        throw new IOException("原客户端尚未完成关闭，请稍后重试。");
                }
                catch (ArgumentException) { }
            }
            if (requiresCache)
            {
                var migration = new ProcessStartInfo(Path.Combine(_directory, LauncherPolicy.ClientExecutable)) { UseShellExecute = false, CreateNoWindow = true };
                migration.ArgumentList.Add("--migrate-install-assets");
                migration.Environment["DOTNET_ROOT_X64"] = _dotNetRoot;
                int result = CheckInstallation(migration);
                if (LauncherRetryPolicy.IsIllegalInstruction(result))
                {
                    disableIntrinsics = true;
                    WriteLauncherLog("migration-retry", $"exitCode=0x{result:X8}; disableDotNetIntrinsics=true");
                    migration.Environment["DOTNET_EnableHWIntrinsic"] = "0";
                    result = CheckInstallation(migration);
                }
                if (result != 0)
                {
                    WriteLauncherLog("migration-failed", $"exitCode=0x{result:X8}");
                    throw new IOException("安装目录检查失败。存在无法确认归属的工程文件或旧资源，请使用干净目录重新安装；诊断已写入用户目录。");
                }
            }
            string runtimeDirectory = requiresCache
                ? RuntimeCachePreparer.Prepare(_directory) : _directory;
            string attemptPath = Path.Combine(LocalLogDirectory, $"startup-attempt-{_session}.json");
            bool forceGpuOff = args.Contains("--gpu-fallback");
            if (lowResourceDevice)
                WriteLauncherLog("low-resource-policy", "automaticSoftwareRendering=true; reason=physical-memory-or-logical-processor-threshold");
            if (!_diagnostic && !forceGpuOff && !lowResourceDevice)
            {
                string executable = Path.Combine(runtimeDirectory, LauncherPolicy.ClientExecutable);
                int probe = BrowserStartupProbe.Run(executable, gpu: true, message => WriteLauncherLog("webview-probe", message), _dotNetRoot, disableIntrinsics);
                if (LauncherRetryPolicy.IsIllegalInstruction(probe) && !disableIntrinsics)
                {
                    disableIntrinsics = true;
                    probe = BrowserStartupProbe.Run(executable, gpu: true, message => WriteLauncherLog("webview-probe-cpu-retry", message), _dotNetRoot, disableIntrinsics);
                }
                if (probe != 0)
                {
                    forceGpuOff = true;
                    BrowserStartupProbe.Run(executable, gpu: false, message => WriteLauncherLog("webview-probe-software", message), _dotNetRoot, disableIntrinsics);
                }
            }
            var attempt = new StartupAttemptRecord(_session, DateTimeOffset.UtcNow.UtcTicks, false, forceGpuOff);
            bool recorded = StartupAttemptState.TryWrite(attemptPath, attempt);
            WriteLauncherLog("startup-attempt", $"recorded={recorded}; gpuFallback={forceGpuOff}");
            try
            {
                RunClient(runtimeDirectory, forwarded, attemptPath, forceGpuOff, disableIntrinsics, lowResourceDevice);
            }
            catch (ClientExitException error)
            {
                var after = recorded ? StartupAttemptState.Read(attemptPath) : null;
                var now = DateTimeOffset.UtcNow;
                bool retry = !_diagnostic && after?.SessionId == attempt.SessionId && LauncherRetryPolicy.ShouldRetry(after, error.ExitCode, now);
                bool withinWindow = LauncherRetryPolicy.IsWithinStartupWindow(attempt.StartedUtcTicks, now);
                WriteLauncherLog("client-exited", $"exitCode=0x{error.ExitCode:X8}; interactive={after?.Interactive.ToString() ?? "unknown"}; withinStartupWindow={withinWindow}; gpuFallback={forceGpuOff}; retry={retry}");
                if (!retry) throw;
                StartupAttemptState.TryWrite(attemptPath, attempt with
                {
                    StartedUtcTicks = now.UtcTicks,
                    GpuFallbackAttempted = true,
                    SafeStartupAttempted = true
                });
                disableIntrinsics |= LauncherRetryPolicy.IsIllegalInstruction(error.ExitCode);
                WriteLauncherLog("compatibility-retry", $"gpuFallback=true; disableDotNetIntrinsics={disableIntrinsics}");
                try
                {
                    RunClient(runtimeDirectory, [.. forwarded, "--safe-startup-retry"], attemptPath,
                        forceGpuOff: true, disableIntrinsics, lowResourceDevice: true);
                }
                catch (ClientExitException fallbackError)
                {
                    WriteLauncherLog("gpu-fallback-failed", $"exitCode=0x{fallbackError.ExitCode:X8}; retry=false");
                    throw;
                }
            }
            finally { StartupAttemptState.Delete(attemptPath); }
        }

        private static int CheckInstallation(ProcessStartInfo migration)
        {
            using var check = Process.Start(migration) ?? throw new IOException("无法检查安装目录。");
            if (!check.WaitForExit(15000)) throw new IOException("安装目录检查超时。");
            return check.ExitCode;
        }

        private void RunClient(string runtimeDirectory, IReadOnlyList<string> args, string attemptPath, bool forceGpuOff,
            bool disableIntrinsics = false, bool lowResourceDevice = false)
        {
            var start = new ProcessStartInfo(Path.Combine(runtimeDirectory, LauncherPolicy.ClientExecutable)) { WorkingDirectory = runtimeDirectory, UseShellExecute = false };
            start.Environment[RuntimeCachePreparer.InstallDirectoryVariable] = _directory;
            start.Environment["DOTNET_ROOT_X64"] = _dotNetRoot;
            start.Environment["JND_STARTUP_ATTEMPT_PATH"] = attemptPath;
            start.Environment["JND_LAUNCHER_SESSION"] = _session;
            start.Environment["JND_LOW_RESOURCE_DEVICE"] = lowResourceDevice ? "1" : "0";
            if (disableIntrinsics) start.Environment["DOTNET_EnableHWIntrinsic"] = "0";
            if (_diagnostic && Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } isolated)
                start.Environment["JND_DATA_ROOT"] = Path.GetFullPath(isolated);
            foreach (string arg in args) start.ArgumentList.Add(arg);
            if (forceGpuOff && !args.Contains("--gpu-fallback")) start.ArgumentList.Add("--gpu-fallback");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动客户端。");
            WriteLauncherLog("client-started", $"pid={process.Id}; gpuFallback={forceGpuOff}; dotNetIntrinsicsDisabled={disableIntrinsics}");
            if (_diagnostic && Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } root)
            {
                try
                {
                    File.WriteAllText(Path.Combine(root, "launcher-child.json"), JsonSerializer.Serialize(
                        new LauncherChildRecord(process.Id, process.StartTime.ToUniversalTime().Ticks), LauncherJsonContext.Default.LauncherChildRecord));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    WriteLauncherLog("client-identity-unavailable", error.GetType().Name);
                }
            }
            process.WaitForExit();
            if (process.ExitCode != 0) throw new ClientExitException(process.ExitCode);
        }

        private static string LocalLogDirectory => Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } root
            ? Path.Combine(Path.GetFullPath(root), "local", "logs")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "logs");

        private void WriteLauncherLog(string category, string message)
        {
            try
            {
                string root = LocalLogDirectory;
                Directory.CreateDirectory(root);
                string path = Path.Combine(root, "launcher.log");
                if (File.Exists(path) && new FileInfo(path).Length > 1024 * 1024) File.Move(path, path + ".1", overwrite: true);
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                using var writer = new StreamWriter(stream);
                writer.WriteLine($"{DateTimeOffset.UtcNow:O} [{category}] [session={_session}] {message.Replace('\r', ' ').Replace('\n', ' ')}");
            }
            catch { }
        }
    }
}
