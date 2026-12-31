using System.Text.Json;

namespace Jinnangdai.Common.Runtime;

public sealed record StartupAttemptRecord(string SessionId, long StartedUtcTicks, bool Interactive, bool GpuFallbackAttempted, bool SafeStartupAttempted = false);

public static class StartupAttemptState
{
    public static StartupAttemptRecord? Read(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize<StartupAttemptRecord>(File.ReadAllText(path));
            return record is { SessionId.Length: > 0, StartedUtcTicks: > 0 } && record.StartedUtcTicks <= DateTime.MaxValue.Ticks ? record : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void Write(string path, StartupAttemptRecord record)
    {
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        string temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(record));
            if (File.Exists(fullPath)) File.Replace(temporary, fullPath, null);
            else File.Move(temporary, fullPath);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static void MarkInteractive(string? path, string? sessionId)
    {
        if (path == null || string.IsNullOrEmpty(sessionId)) return;
        var record = Read(path);
        if (record == null || !record.SessionId.Equals(sessionId, StringComparison.Ordinal)) return;
        try { Write(path, record with { Interactive = true }); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
