using System.Diagnostics;

namespace Jinnangdai.Launcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => LauncherPolicy.Run(new WindowsEnvironment(), args);

    private sealed class WindowsEnvironment : ILauncherEnvironment
    {
        private readonly string _directory = AppContext.BaseDirectory;
        private string? _dotNetRoot;
        public bool ClientExists => File.Exists(Path.Combine(_directory, LauncherPolicy.ClientExecutable));
        public bool HasDotNet8X64() => (_dotNetRoot = RuntimeDiscovery.FindDotNet8X64(_directory)) != null;
        public bool HasWebView2() => RuntimeDiscovery.HasWebView2(_directory);
        public DependencyAction ShowDependency(DependencyPrompt prompt) => NativeDialog.Show(prompt);
        public void ShowError(string message) => NativeDialog.ShowError(message);
        public void OpenDownload(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        public void StartClient(IReadOnlyList<string> args)
        {
            var start = new ProcessStartInfo(Path.Combine(_directory, LauncherPolicy.ClientExecutable)) { WorkingDirectory = _directory, UseShellExecute = false };
            start.Environment["DOTNET_ROOT_X64"] = _dotNetRoot;
            foreach (string arg in args) start.ArgumentList.Add(arg);
            Process.Start(start);
        }
    }
}
