using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Jinnangdai.Common.Diagnostics;

public static class DiagnosticLog
{
    private static readonly object Gate = new();
    private static readonly RuntimeOutputBuffer Output = new();
    private static int _consoleCaptured;
    public static void CaptureConsole()
    {
        if (Interlocked.Exchange(ref _consoleCaptured, 1) != 0) return;
        Console.SetOut(new RuntimeConsoleWriter(Console.Out, "stdout", DiagnosticLevel.Info));
        Console.SetError(new RuntimeConsoleWriter(Console.Error, "stderr", DiagnosticLevel.Error));
    }
    internal static long OutputSequence => Output.LatestSequence;
    internal static RuntimeOperationCounts OperationCounts => Output.OperationCounts;
    internal static RuntimeOutputBatch ReadOutput(long cursor, int limit = 200) => Output.ReadAfter(cursor, limit);
    public static string DirectoryPath => Path.Combine(Runtime.ClientLaunchContext.Current.LocalRoot, "logs");
    private static string FatalMarker => Path.Combine(DirectoryPath, "last-failure.txt");
    public static string? PreviousFailure { get; private set; }
    public static Runtime.RunState? PreviousAbnormalRun { get; set; }
    private static readonly DateTimeOffset SessionStarted = DateTimeOffset.UtcNow;
    public static void Initialize()
    {
        try { if (File.Exists(FatalMarker)) { PreviousFailure = File.ReadAllText(FatalMarker); File.Delete(FatalMarker); } } catch { }
        using var process = Process.GetCurrentProcess();
        Write("startup", $"client={ClientVersionInfo.RawVersion}; os={RuntimeInformation.OSDescription}; arch={RuntimeInformation.ProcessArchitecture}; private={process.PrivateMemorySize64}; working={process.WorkingSet64}");
        try
        {
            string binary = Path.Combine(AppContext.BaseDirectory, "Jinnangdai.Client.dll");
            if (File.Exists(binary)) Write("build-fingerprint", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(binary))));
        }
        catch { }
    }
    internal static string Redact(string message)
    {
        string result = Regex.Replace(message, @"https?://[^\s\""'<>]+", "[url]", RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"(?i)""(password|passwd|[\w-]*token|secret|cookie|authorization|account|userId|openId|unionId|credential)""\s*:\s*""(?:\\.|[^""\\])*""", "\"$1\":\"[redacted]\"");
        result = Regex.Replace(result, @"(?i)(authorization|cookie)\s*[=:][^\r\n]*", "$1=[redacted]");
        result = Regex.Replace(result, @"(?i)(password|passwd|[\w-]*token|secret|account|userId|openId|unionId|credential)\s*[=:]\s*[^\s,;]+", "$1=[redacted]");
        result = Regex.Replace(result, @"[\x00-\x08\x0B-\x1F\x7F]", "");
        return result.Length > 16000 ? result[..16000] : result;
    }
    public static void Write(string category, string message, bool fatal = false, DiagnosticLevel level = DiagnosticLevel.Info)
        => WriteCore(category, message, fatal, level);

    internal static void RecordOperation(OperationSource source, string action, OperationResult result,
        string description, int? displaySlot = null, string? operationId = null, bool count = true)
    {
        var level = result switch
        {
            OperationResult.Success => DiagnosticLevel.Success,
            OperationResult.Failure => DiagnosticLevel.Warning,
            _ => DiagnosticLevel.Info
        };
        string id = operationId is { Length: > 0 and <= 96 } && operationId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or ':' or '_')
            ? operationId : Guid.NewGuid().ToString("N");
        WriteCore("operation", description, false, level, new(source, Redact(action), result, displaySlot, id, count));
    }

    private static void WriteCore(string category, string message, bool fatal, DiagnosticLevel level, RuntimeOperation? operation = null)
    {
        lock (Gate)
        {
            if (fatal || category.Contains("failure", StringComparison.OrdinalIgnoreCase) || category.Contains("fatal", StringComparison.OrdinalIgnoreCase)) level = DiagnosticLevel.Error;
            var item = Output.Append(category, message, level, operation);
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                string path = Path.Combine(DirectoryPath, "client.log");
                string metadata = operation == null ? "" : $" [{operation.Source}/{operation.Action}/{operation.Result}; operation={operation.OperationId}" +
                    (operation.DisplaySlot is { } slot ? $" · {slot}]" : "]");
                string entry = $"{item.Time:O} [{item.Category}] [pid={Environment.ProcessId}; session={Runtime.ClientLaunchContext.Current.SessionId}] [{item.Level}]{metadata} {item.Message}{Environment.NewLine}";
                if (new FileInfo(path) is { Exists: true, Length: > 2 * 1024 * 1024 - 20000 })
                {
                    File.Delete(path + ".4");
                    for (int i = 3; i >= 1; i--) if (File.Exists(path + "." + i)) File.Move(path + "." + i, path + "." + (i + 1), true);
                    File.Move(path, path + ".1", true);
                }
                File.AppendAllText(path, entry, Encoding.UTF8);
                if (fatal) File.WriteAllText(FatalMarker, entry, Encoding.UTF8);
            }
            catch { /* Diagnostics must work on a best-effort basis. */ }
        }
    }
    public static string Export()
    {
        lock (Gate)
        {
            string folder = Path.Combine(Runtime.ClientLaunchContext.Current.LocalRoot, "diagnostics");
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, $"diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            using var output = new StreamWriter(target, false, Encoding.UTF8);
            output.WriteLine($"Client={ClientVersionInfo.RawVersion}; Session={Runtime.ClientLaunchContext.Current.SessionId}; PID={Environment.ProcessId}; ExportedUtc={DateTimeOffset.UtcNow:O}");
            var previous = PreviousAbnormalRun;
            if (previous != null)
            {
                output.WriteLine($"PreviousAbnormalSession={previous.SessionId}; PID={previous.Pid}; CreationTicks={previous.CreationTicks}");
                var signatures = NativeCrashSignature.ReadReports(previous, SessionStarted).ToArray();
                foreach (string signature in signatures) output.WriteLine("NativeCrashSignature=" + signature);
                if (signatures.Length == 0) output.WriteLine("NativeCrashSignature=unavailable (no matching accessible WER report)");
            }
            if (Directory.Exists(DirectoryPath))
                foreach (string file in Directory.GetFiles(DirectoryPath, "client.log*").OrderByDescending(Path.GetFileName))
                    foreach (string line in File.ReadLines(file))
                        if (BelongsToSession(line, Runtime.ClientLaunchContext.Current.SessionId) || previous != null && BelongsToSession(line, previous.SessionId)) output.WriteLine(Redact(line));
            return target;
        }
    }
    internal static bool BelongsToSession(string line, string session)
        => !string.IsNullOrEmpty(session) && line.Contains("session=" + session + "]", StringComparison.Ordinal);
}
