using System.Diagnostics;
using Jinnangdai.Launcher.Security;

namespace Jinnangdai.Launcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => LauncherPolicy.Run(new WindowsEnvironment(), args);

    private sealed class WindowsEnvironment : ILauncherEnvironment
    {
        private readonly string _directory = RuntimeCachePreparer.InstallationDirectory;
        private string? _dotNetRoot;
        private bool _diagnostic;
        public bool ClientExists => File.Exists(Path.Combine(_directory, LauncherPolicy.ClientExecutable));
        public bool HasDotNet8X64() => (_dotNetRoot = RuntimeDiscovery.FindDotNet8X64(_directory)) != null;
        public bool HasWebView2() => RuntimeDiscovery.HasWebView2(_directory);
        public DependencyAction ShowDependency(DependencyPrompt prompt) => NativeDialog.Show(prompt);
        public void ShowError(string message)
        {
            if (_diagnostic && Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } root)
                File.AppendAllText(Path.Combine(root, "launcher-error.txt"), message + Environment.NewLine);
            else NativeDialog.ShowError(message);
        }
        public void OpenDownload(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        public void StartClient(IReadOnlyList<string> args)
        {
            _diagnostic = args.Contains("--diagnostic-startup");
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
            if (File.Exists(Path.Combine(_directory, "release-manifest.json")))
            {
                var migration = new ProcessStartInfo(Path.Combine(_directory, LauncherPolicy.ClientExecutable)) { UseShellExecute = false, CreateNoWindow = true };
                migration.ArgumentList.Add("--migrate-install-assets");
                migration.Environment["DOTNET_ROOT_X64"] = _dotNetRoot;
                using var check = Process.Start(migration) ?? throw new IOException("无法检查安装目录。");
                if (!check.WaitForExit(15000) || check.ExitCode != 0)
                    throw new IOException("安装目录检查失败。存在无法确认归属的工程文件或旧资源，请使用干净目录重新安装；诊断已写入用户目录。");
            }
            string runtimeDirectory = File.Exists(Path.Combine(_directory, "release-manifest.json"))
                ? RuntimeCachePreparer.Prepare(_directory) : _directory;
            var start = new ProcessStartInfo(Path.Combine(runtimeDirectory, LauncherPolicy.ClientExecutable)) { WorkingDirectory = runtimeDirectory, UseShellExecute = false };
            start.Environment[RuntimeCachePreparer.InstallDirectoryVariable] = _directory;
            start.Environment["DOTNET_ROOT_X64"] = _dotNetRoot;
            foreach (string arg in forwarded) start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动客户端。");
            if (_diagnostic && Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } isolated)
                File.WriteAllText(Path.Combine(isolated, "launcher-child.json"), $"{{\"pid\":{process.Id},\"creationTicks\":{process.StartTime.ToUniversalTime().Ticks}}}");
            // Observe the full host lifetime, including native faults after Main.
            process.WaitForExit();
            if (process.ExitCode != 0) throw new ClientExitException(process.ExitCode);
        }
    }
}
