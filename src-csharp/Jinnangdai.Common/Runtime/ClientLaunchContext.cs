using System.Security.Cryptography;
using System.Text;

namespace Jinnangdai.Common.Runtime;

public sealed class ClientLaunchContext
{
    public static ClientLaunchContext Current { get; private set; } = new();
    public string DataRoot { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "jinnangdai-micro");
    public string LocalRoot { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro");
    public string VaultPath { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jinnangdai_vault", "vault_credentials.db");
    public string SessionId { get; } = Guid.NewGuid().ToString("N");
    public bool Diagnostic { get; init; }
    public string? TrialFlavor { get; init; }
    public bool IsTrial => TrialFlavor is "A" or "B";
    public bool DesignShell => TrialFlavor != "A";
    public string TrialLabel => IsTrial ? $"v{ClientVersionInfo.RawVersion} · {TrialFlavor} 版试用" : "";
    public string? RuntimeFolder { get; init; }
    public bool? DiagnosticGpu { get; init; }
    public bool GpuFallback { get; init; }
    public bool LowResourceDevice { get; init; }
    public string? StartupAttemptPath { get; init; }
    public string? LauncherSessionId { get; init; }
    public string Injection { get; init; } = "both";
    public bool Compatibility { get; internal set; }
    public bool RecoveryOnly { get; internal set; }
    public bool SuppressExternalScripts => Compatibility || Diagnostic && Injection is "none" or "builtin";
    public bool BuiltInScriptsEnabled => !Diagnostic || Injection != "none";
    public string InstanceKey => "Jinnangdai." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        Environment.UserDomainName + "\\" + Environment.UserName + "|" + Path.GetFullPath(DataRoot).TrimEnd('\\').ToUpperInvariant())));

    public static void Configure(string[] args)
    {
        bool diagnostic = args.Contains("--diagnostic-startup");
        string? root = Environment.GetEnvironmentVariable("JND_DATA_ROOT");
        string? startupAttemptPath = Environment.GetEnvironmentVariable("JND_STARTUP_ATTEMPT_PATH");
        string? flavor = ReadTrialFlavor(Security.RuntimeCachePreparer.InstallationDirectory);
        if (flavor != null) root = TrialDataPolicy.ResolveRoot(flavor, root, diagnostic);
        if (diagnostic && string.IsNullOrWhiteSpace(root)) throw new ArgumentException("隔离启动必须指定 JND_DATA_ROOT。");
        if (!string.IsNullOrWhiteSpace(root))
        {
            root = Path.GetFullPath(root);
            string defaultRoot = new ClientLaunchContext().DataRoot;
            if (diagnostic && (root.Equals(defaultRoot, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(root, ".diagnostic-sandbox"))))
                throw new InvalidDataException("隔离启动目录缺少测试标记，已阻止访问用户数据。");
        }
        Current = new()
        {
            DataRoot = root ?? new ClientLaunchContext().DataRoot,
            LocalRoot = root == null ? new ClientLaunchContext().LocalRoot : Path.Combine(root, "local"),
            VaultPath = root == null ? new ClientLaunchContext().VaultPath : Path.Combine(root, "vault", "vault_credentials.db"),
            Diagnostic = diagnostic,
            GpuFallback = args.Contains("--gpu-fallback"),
            LowResourceDevice = Environment.GetEnvironmentVariable("JND_LOW_RESOURCE_DEVICE") == "1",
            StartupAttemptPath = !string.IsNullOrWhiteSpace(startupAttemptPath) ? Path.GetFullPath(startupAttemptPath) : null,
            LauncherSessionId = Guid.TryParseExact(Environment.GetEnvironmentVariable("JND_LAUNCHER_SESSION"), "N", out var launcherSession)
                ? launcherSession.ToString("N") : null,
            TrialFlavor = flavor,
            RuntimeFolder = Environment.GetEnvironmentVariable("JND_WEBVIEW_RUNTIME") is { Length: > 0 } runtime ? runtime :
                WebViewRuntimeSelection.ResolvePackagedFolder(Security.RuntimeCachePreparer.InstallationDirectory),
            DiagnosticGpu = diagnostic ? Environment.GetEnvironmentVariable("JND_GPU") != "0" : null,
            Injection = diagnostic ? Environment.GetEnvironmentVariable("JND_INJECTION") ?? "none" : "both"
        };
    }

    public static string? ReadTrialFlavor(string installationDirectory)
    {
        string path = Path.Combine(installationDirectory, "trial-flavor.txt");
        if (!File.Exists(path)) return null;
        string value = File.ReadAllText(path).Trim();
        return value is "A" or "B" ? value : throw new InvalidDataException("试用版标记无效，请重新解压试用包。");
    }

    public void ApplyRunPolicy(bool compatibility, bool recoveryOnly)
    { Compatibility = compatibility; RecoveryOnly = recoveryOnly; }
}
