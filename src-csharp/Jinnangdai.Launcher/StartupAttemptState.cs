using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jinnangdai.Launcher;

public sealed record StartupAttemptRecord(string SessionId, long StartedUtcTicks, bool Interactive, bool GpuFallbackAttempted, bool SafeStartupAttempted = false);

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(StartupAttemptRecord))]
[JsonSerializable(typeof(LauncherChildRecord))]
internal partial class LauncherJsonContext : JsonSerializerContext
{
}

internal sealed record LauncherChildRecord(int Pid, long CreationTicks);

internal static class StartupAttemptState
{
    public static StartupAttemptRecord? Read(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize(File.ReadAllText(path), LauncherJsonContext.Default.StartupAttemptRecord);
            return record is { SessionId.Length: > 0, StartedUtcTicks: > 0 } ? record : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public static bool TryWrite(string path, StartupAttemptRecord record)
    {
        string fullPath = Path.GetFullPath(path);
        string temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(record, LauncherJsonContext.Default.StartupAttemptRecord));
            File.Move(temporary, fullPath, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        finally { Delete(temporary); }
    }

    public static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public static class LauncherRetryPolicy
{
    private static readonly TimeSpan StartupWindow = TimeSpan.FromMinutes(5);

    public static bool IsWithinStartupWindow(long startedUtcTicks, DateTimeOffset now)
    {
        return startedUtcTicks > 0 && startedUtcTicks <= now.UtcTicks && now.UtcTicks - startedUtcTicks <= StartupWindow.Ticks;
    }

    public static bool ShouldRetry(StartupAttemptRecord? attempt, int exitCode, DateTimeOffset now)
        => attempt is { Interactive: false, SafeStartupAttempted: false } && exitCode != 0 &&
           IsWithinStartupWindow(attempt.StartedUtcTicks, now);

    public static bool IsIllegalInstruction(int exitCode) => exitCode == unchecked((int)0xC000001D);
}
