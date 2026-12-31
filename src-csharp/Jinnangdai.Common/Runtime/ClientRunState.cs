using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Storage;

namespace Jinnangdai.Common.Runtime;

public sealed record RunState(int Pid, long CreationTicks, string SessionId, bool Completed, bool Compatibility, bool RecoveryOnly,
    bool GpuFallback = false, string? LauncherSessionId = null);

// Owned only by the registered primary, never by a launcher/check/redirect process.
public sealed class ClientRunState
{
    private readonly DurableJsonFile<RunState> _file;
    public RunState State { get; private set; }
    public RunState? PreviousAbnormalRun { get; }
    public ClientRunState(string path, string session, bool restoreNormal = false, Func<int, long, bool>? isAlive = null,
        bool gpuFallback = false, string? launcherSessionId = null, bool safeStartupRetry = false)
    {
        _file = new(path, json => JsonSerializer.Deserialize<RunState>(json) ?? throw new InvalidDataException("运行状态为空。"));
        var previous = _file.Read(() => new(0, 0, "", true, false, false));
        bool alive = !previous.Completed && (isAlive ?? IsAlive)(previous.Pid, previous.CreationTicks);
        bool abnormal = !previous.Completed && !alive;
        PreviousAbnormalRun = abnormal ? previous : null;
        bool blocked = _file.Health == StorageHealth.Blocked;
        using var process = Process.GetCurrentProcess();
        State = new(process.Id, process.StartTime.ToUniversalTime().Ticks, session, false,
            blocked || safeStartupRetry || !restoreNormal && (previous.Compatibility || abnormal && !gpuFallback),
            blocked || !safeStartupRetry && !restoreNormal &&
                (previous.RecoveryOnly || abnormal && (previous.GpuFallback || previous.Compatibility && !gpuFallback)),
            gpuFallback, launcherSessionId);
        if (!blocked) _file.Write(State);
    }
    public static bool IsAlive(int pid, long creationTicks)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited && process.StartTime.ToUniversalTime().Ticks == creationTicks; }
        catch (ArgumentException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }
    public void Complete()
    {
        State = State with { Completed = true };
        if (_file.Health != StorageHealth.Blocked) _file.Write(State);
    }
    public void AllowCompatibilityRetry()
    { State = State with { RecoveryOnly = false, Compatibility = true }; _file.Write(State); }

}
