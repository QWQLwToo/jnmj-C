using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Jinnangdai.Common.Diagnostics;

public static class DiagnosticLog
{
    private static readonly RuntimeOutputBuffer Output = new();
    private static readonly DiagnosticFileSink FileSink = new();
    private static int _consoleCaptured;
    internal static DateTimeOffset SessionStartedUtc { get; } = DateTimeOffset.UtcNow;
    internal static long SessionStartedTimestamp { get; } = System.Diagnostics.Stopwatch.GetTimestamp();
    public static long DroppedFileEvents => FileSink.Dropped;
    public static long FailedFileEvents => FileSink.Failed;
    public static void CaptureConsole()
    {
        if (Interlocked.Exchange(ref _consoleCaptured, 1) != 0) return;
        Console.SetOut(new RuntimeConsoleWriter(Console.Out, "stdout", DiagnosticLevel.Info));
        Console.SetError(new RuntimeConsoleWriter(Console.Error, "stderr", DiagnosticLevel.Error));
    }
    internal static long OutputSequence => Output.LatestSequence;
    internal static long WarningCount => Output.WarningCount;
    internal static RuntimeOperationCounts OperationCounts => Output.OperationCounts;
    internal static RuntimeOutputBatch ReadOutput(long cursor, int limit = 200) => Output.ReadAfter(cursor, limit);
    public static IReadOnlyList<RuntimeEvent> ReadEvents(long cursor, int limit = 200) => Output.ReadEventsAfter(cursor, limit);
    public static Task ShutdownAsync() => FileSink.CompleteAsync();
    public static string DirectoryPath => Path.Combine(Runtime.ClientLaunchContext.Current.LocalRoot, "logs");
    private static string FatalMarker => Path.Combine(DirectoryPath, "last-failure.txt");
    public static string? PreviousFailure { get; private set; }
    public static Runtime.RunState? PreviousAbnormalRun { get; set; }
    private static readonly DateTimeOffset SessionStarted = SessionStartedUtc;
    public static void Initialize()
    {
        try { if (File.Exists(FatalMarker)) { PreviousFailure = File.ReadAllText(FatalMarker); File.Delete(FatalMarker); } } catch { }
        using var process = Process.GetCurrentProcess();
        Write("startup", $"client={ClientVersionInfo.RawVersion}; {HardwareProfile.Describe()}; launcherSession={Runtime.ClientLaunchContext.Current.LauncherSessionId ?? "unknown"}; gpuFallback={Runtime.ClientLaunchContext.Current.GpuFallback}; private={process.PrivateMemorySize64}; working={process.WorkingSet64}");
        try
        {
            string binary = Path.Combine(AppContext.BaseDirectory, "Jinnangdai.Client.dll");
            if (File.Exists(binary)) Write("build-fingerprint", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(binary))));
        }
        catch { }
    }
    internal static string Redact(string message)
    {
        // Bound regex work as well as retention. One producer cannot monopolize a writer.
        if (message.Length > 16000) message = message[..16000];
        string result = Regex.Replace(message, @"https?://[^\s\""'<>]+", "[url]", RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"(?i)""(password|passwd|[\w-]*token|secret|cookie|authorization|account|userId|openId|unionId|credential)""\s*:\s*""(?:\\.|[^""\\])*""", "\"$1\":\"[redacted]\"");
        result = Regex.Replace(result, @"(?i)(authorization|cookie)\s*[=:][^\r\n]*", "$1=[redacted]");
        result = Regex.Replace(result, @"(?i)(password|passwd|[\w-]*token|secret|account|userId|openId|unionId|credential)\s*[=:]\s*[^\s,;]+", "$1=[redacted]");
        result = Regex.Replace(result, @"[\x00-\x08\x0B-\x1F\x7F]", "");
        return result.Length > 16000 ? result[..16000] : result;
    }
    public static void Write(string category, string message, bool fatal = false, DiagnosticLevel level = DiagnosticLevel.Info)
        => WriteCore(category, message, fatal, level);

    internal static void RecordScriptDiagnostic(OperationSource source, int slot, string level, string label, string text)
    {
        if (level is not ("warn" or "error")) return;
        string safeText = Redact(text[..Math.Min(text.Length, 320)]).Replace('\n', ' ');
        WriteCore("script-diagnostic", $"{label}{safeText}", false, level == "warn" ? DiagnosticLevel.Warning : DiagnosticLevel.Error,
            new(source, "script.diagnostic", OperationResult.Failure, slot, Count: false));
    }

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
        string safeAction = action is not null && Regex.IsMatch(action, @"^[\w.-]{1,100}$") ? action : "operation";
        string phase = result == OperationResult.Accepted ? "accepted" : "completed";
        WriteCore("operation", description, false, level, new(source, safeAction, result, displaySlot, id, count, 0, phase,
            result == OperationResult.Failure ? "operation.failed" : null));
    }

    public static void PublishOperation(string source, string action, string phase, string result,
        string? operationId, long generation, string? errorCode, int? displaySlot, string description)
    {
        OperationSource operationSource = source switch
        {
            "client" => OperationSource.Client,
            "daxiaochao" => OperationSource.Daxiaochao,
            "jinnangdai" => OperationSource.Jinnangdai,
            "channel-protocol" => OperationSource.ChannelProtocol,
            _ => throw new ArgumentException("Unknown runtime event source.", nameof(source))
        };
        OperationResult operationResult = result.ToLowerInvariant() switch
        {
            "accepted" => OperationResult.Accepted,
            "success" => OperationResult.Success,
            "failure" => OperationResult.Failure,
            "cancelled" => OperationResult.Cancelled,
            "started" => OperationResult.Accepted,
            _ => throw new ArgumentException("Unknown runtime event result.", nameof(result))
        };
        if (string.IsNullOrWhiteSpace(action) || !Regex.IsMatch(action, @"^[\w.-]{1,100}$")) throw new ArgumentException("Runtime event action must be a safe identifier.", nameof(action));
        if (string.IsNullOrWhiteSpace(phase) || !Regex.IsMatch(phase, @"^[A-Za-z][A-Za-z0-9.-]{0,31}$")) throw new ArgumentException("Runtime event phase must be a safe identifier.", nameof(phase));
        string? safeError = null;
        if (operationResult == OperationResult.Failure)
        {
            if (errorCode == null || !Regex.IsMatch(errorCode, @"^[\w.-]{1,64}$")) throw new ArgumentException("Failure events require a safe error code.", nameof(errorCode));
            safeError = errorCode;
        }
        string? safeId = operationId is { Length: > 0 and <= 100 } && Regex.IsMatch(operationId, @"^[\w.:-]+$")
            ? operationId : null;
        var level = operationResult switch
        {
            OperationResult.Success => DiagnosticLevel.Success,
            OperationResult.Failure => DiagnosticLevel.Warning,
            _ => DiagnosticLevel.Info
        };
        bool count = phase.Equals("started", StringComparison.OrdinalIgnoreCase) || operationResult == OperationResult.Accepted;
        WriteCore("operation", description, false, level,
            new(operationSource, action, operationResult, displaySlot, safeId, count, Math.Max(0, generation),
                phase.ToLowerInvariant(), safeError));
    }

    private static void WriteCore(string category, string message, bool fatal, DiagnosticLevel level, RuntimeOperation? operation = null)
    {
        if (fatal || category.Contains("failure", StringComparison.OrdinalIgnoreCase) || category.Contains("fatal", StringComparison.OrdinalIgnoreCase)) level = DiagnosticLevel.Error;
        var item = Output.Append(category, message, level, operation);
        string metadata = operation == null ? "" : $" [{operation.Source}/{operation.Action}/{operation.Result}; operation={operation.OperationId}" +
            (operation.DisplaySlot is { } slot ? $" · {slot}]" : "]");
        string entry = $"{item.Time:O} [{item.Category}] [pid={Environment.ProcessId}; session={Runtime.ClientLaunchContext.Current.SessionId}] [{item.Level}]{metadata} {item.Message}{Environment.NewLine}";
        FileSink.TryWrite(entry, fatal);
    }
    public static string Export()
    {
        {
            string folder = Path.Combine(Runtime.ClientLaunchContext.Current.LocalRoot, "diagnostics");
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, $"diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            using var output = new StreamWriter(target, false, Encoding.UTF8);
            output.WriteLine($"Client={ClientVersionInfo.RawVersion}; Session={Runtime.ClientLaunchContext.Current.SessionId}; PID={Environment.ProcessId}; ExportedUtc={DateTimeOffset.UtcNow:O}");
            string? launcherSession = Runtime.ClientLaunchContext.Current.LauncherSessionId;
            output.WriteLine(Redact($"{HardwareProfile.Describe()}; GpuFallback={Runtime.ClientLaunchContext.Current.GpuFallback}; LauncherSession={launcherSession ?? "unknown"}; DroppedLogEvents={DroppedFileEvents}; FailedLogEvents={FailedFileEvents}"));
            if (PreviousFailure is { Length: > 0 } previousFailure) output.WriteLine("PreviousFailure=" + Redact(previousFailure));
            if (Runtime.ClientLaunchContext.Current.StartupAttemptPath is { } attemptPath && Runtime.StartupAttemptState.Read(attemptPath) is { } attempt)
                output.WriteLine($"StartupAttemptSession={attempt.SessionId}; StartedUtc={new DateTimeOffset(attempt.StartedUtcTicks, TimeSpan.Zero):O}; Interactive={attempt.Interactive}; GpuFallbackAttempted={attempt.GpuFallbackAttempted}; SafeStartupAttempted={attempt.SafeStartupAttempted}");
            var previous = PreviousAbnormalRun;
            if (previous != null)
            {
                output.WriteLine($"PreviousAbnormalSession={previous.SessionId}; PID={previous.Pid}; CreationTicks={previous.CreationTicks}; LauncherSession={previous.LauncherSessionId ?? "unknown"}");
                var signatures = NativeCrashSignature.ReadReports(previous, SessionStarted).ToArray();
                foreach (string signature in signatures) output.WriteLine("NativeCrashSignature=" + signature);
                if (signatures.Length == 0) output.WriteLine("NativeCrashSignature=unavailable (no matching accessible WER report)");
            }
            if (Directory.Exists(DirectoryPath))
                foreach (string file in Directory.GetFiles(DirectoryPath, "client.log*").OrderByDescending(Path.GetFileName))
                    foreach (string line in ReadSharedLog(file))
                        if (BelongsToSession(line, Runtime.ClientLaunchContext.Current.SessionId) || previous != null && BelongsToSession(line, previous.SessionId)) output.WriteLine(Redact(line));
            string launcherLog = Path.Combine(DirectoryPath, "launcher.log");
            var launcherLogs = ReadSharedLog(launcherLog + ".1").Concat(ReadSharedLog(launcherLog)).ToArray();
            foreach (string line in launcherLogs.Where(line => BelongsToSession(line, launcherSession) ||
                BelongsToSession(line, previous?.LauncherSessionId)).TakeLast(300)) output.WriteLine(Redact(line));
            foreach (string line in launcherLogs.Where(line => line.Contains("[launcher-error]", StringComparison.Ordinal) &&
                !BelongsToSession(line, launcherSession) && !BelongsToSession(line, previous?.LauncherSessionId)).TakeLast(12))
                output.WriteLine("[other launcher session] " + Redact(line));
            string launcherError = Path.Combine(Runtime.ClientLaunchContext.Current.DataRoot, "launcher-error.txt");
            if (File.Exists(launcherError))
                foreach (string line in ReadSharedLog(launcherError).TakeLast(100)) output.WriteLine("[launcher-error] " + Redact(line));
            return target;
        }
    }
    private static string[] ReadSharedLog(string path)
    {
        try
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var lines = new List<string>();
            while (reader.ReadLine() is { } line) lines.Add(line);
            return lines.ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static bool BelongsToSession(string line, string? session)
        => !string.IsNullOrEmpty(session) && line.Contains("session=" + session + "]", StringComparison.Ordinal);
}
