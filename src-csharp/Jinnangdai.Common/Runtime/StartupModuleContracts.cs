namespace Jinnangdai.Common.Runtime;

public enum StartupReadiness
{
    Registered,
    ResourcesWarm,
    SurfaceReady,
    Interactive,
    Retrying,
    Failed,
    Cancelled
}

public sealed record StartupModuleSnapshot(
    string ModuleId,
    int Generation,
    string Label,
    StartupReadiness ReadyWhen,
    StartupReadiness Phase,
    double Progress,
    string? ErrorCode,
    long ElapsedMilliseconds);

public sealed record StartupModuleDescriptor(
    string ModuleId,
    string Label,
    IReadOnlyList<string> Dependencies,
    Func<StartupModuleContext, Task> Start,
    StartupReadiness ReadyWhen = StartupReadiness.SurfaceReady,
    TimeSpan? Timeout = null,
    int Retries = 0);

public sealed class StartupModuleContext
{
    private readonly Action<StartupReadiness, double> _report;
    internal StartupModuleContext(string moduleId, int generation, CancellationToken cancellationToken,
        Action<StartupReadiness, double> report)
    {
        ModuleId = moduleId;
        Generation = generation;
        CancellationToken = cancellationToken;
        _report = report;
    }

    public string ModuleId { get; }
    public int Generation { get; }
    public CancellationToken CancellationToken { get; }
    public void Report(StartupReadiness phase, double progress = 1) =>
        _report(phase, Math.Clamp(double.IsFinite(progress) ? progress : 0, 0, 1));
}
