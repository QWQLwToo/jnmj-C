using System.Diagnostics;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;

namespace Jinnangdai.Shell.Helpers;

internal sealed class StartupCoordinator
{
    private const int MaximumConcurrentModules = 2;
    private static int _nextGeneration;
    private readonly List<StartupModuleDescriptor> _modules = [];
    private readonly Dictionary<string, StartupModuleSnapshot> _snapshots = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private bool _frozen;
    private int _running;
    internal int Generation { get; } = Interlocked.Increment(ref _nextGeneration);
    internal event Action<StartupModuleSnapshot>? ModuleChanged;
    internal IReadOnlyList<StartupModuleSnapshot> Snapshot
    { get { lock (_gate) return _modules.Select(module => _snapshots[module.ModuleId]).ToArray(); } }

    internal void Register(StartupModuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        lock (_gate)
        {
            if (_frozen) throw new InvalidOperationException("Startup registration is frozen after the first run.");
            ArgumentNullException.ThrowIfNull(descriptor.Dependencies);
            if (string.IsNullOrWhiteSpace(descriptor.ModuleId) || descriptor.ModuleId.Length > 96 ||
                !descriptor.ModuleId.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_') ||
                string.IsNullOrWhiteSpace(descriptor.Label) || descriptor.Label.Length > 160 || descriptor.Label.Any(char.IsControl) || descriptor.Start == null)
            throw new ArgumentException("Startup module requires an ID, label, and start handler.", nameof(descriptor));
            if (_modules.Any(module => module.ModuleId == descriptor.ModuleId))
            throw new ArgumentException("Startup module IDs must be unique.", nameof(descriptor));
            if (descriptor.Dependencies.Any(string.IsNullOrWhiteSpace) || descriptor.Dependencies.Distinct(StringComparer.Ordinal).Count() != descriptor.Dependencies.Count)
            throw new ArgumentException("Startup module dependencies must be non-empty and unique.", nameof(descriptor));
            if (descriptor.ReadyWhen is not (StartupReadiness.ResourcesWarm or StartupReadiness.SurfaceReady or StartupReadiness.Interactive))
            throw new ArgumentOutOfRangeException(nameof(descriptor), "A startup module must have a readiness phase.");
            if (descriptor.Timeout is { } timeout && timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(descriptor), "Startup module timeout must be positive.");
            if (descriptor.Retries is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(descriptor), "Startup retries must be between 0 and 3.");

            _modules.Add(descriptor with { Dependencies = descriptor.Dependencies.ToArray() });
            Set(descriptor.ModuleId, descriptor.Label, StartupReadiness.Registered, 0, null, 0);
        }
    }

    internal async Task RunAsync(CancellationToken cancellation, Action<IReadOnlyList<StartupModuleSnapshot>>? publish = null)
    {
        lock (_gate)
        {
            if (_frozen || _running != 0) throw new InvalidOperationException("A startup generation runs only once.");
            _frozen = true;
            _running = 1;
        }
        try
        {
        IReadOnlyList<StartupModuleDescriptor> ordered;
        try { ordered = TopologicalOrder(); }
        catch (StartupModuleException error)
        {
            foreach (var module in _modules) Set(module.ModuleId, module.Label, StartupReadiness.Failed, 0, error.Code, 0);
            publish?.Invoke(Snapshot);
            throw;
        }
        var pending = ordered.ToList();
        var completed = new HashSet<string>(StringComparer.Ordinal);
        var running = new Dictionary<string, (StartupModuleDescriptor Module, Task Task)>(StringComparer.Ordinal);
        using var schedulerCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        while (pending.Count > 0 || running.Count > 0)
        {
            if (cancellation.IsCancellationRequested)
            {
                schedulerCancellation.Cancel();
                await ObserveAllAsync(running.Values.Select(item => item.Task));
                cancellation.ThrowIfCancellationRequested();
            }
            while (!cancellation.IsCancellationRequested && running.Count < MaximumConcurrentModules)
            {
                var next = pending.FirstOrDefault(module => module.Dependencies.All(completed.Contains));
                if (next == null) break;
                pending.Remove(next);
                // Starts on the caller's dispatcher. WinUI/WebView creation stays
                // on the UI thread; modules choose Task.Run for background work.
                running.Add(next.ModuleId, (next, RunModuleAsync(next, schedulerCancellation.Token, publish)));
            }
            if (running.Count == 0 && pending.Count > 0)
                throw new StartupModuleException("startup.dependency.cycle", string.Join(',', pending.Select(module => module.ModuleId)));

            if (running.Count == 0) continue;
            var finished = await Task.WhenAny(running.Values.Select(item => item.Task));
            var completedEntry = running.Values.First(item => item.Task == finished);
            running.Remove(completedEntry.Module.ModuleId);
            try
            {
                await finished;
                completed.Add(completedEntry.Module.ModuleId);
            }
            catch
            {
                schedulerCancellation.Cancel();
                await ObserveAllAsync(running.Values.Select(item => item.Task));
                throw;
            }
        }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            foreach (var module in _modules.Where(module => Snapshot.First(item => item.ModuleId == module.ModuleId).Phase == StartupReadiness.Registered))
                Set(module.ModuleId, module.Label, StartupReadiness.Cancelled, 0, "startup.cancelled", 0);
            publish?.Invoke(Snapshot);
            throw;
        }
        catch (Exception)
        {
            foreach (var module in _modules.Where(module => Snapshot.First(item => item.ModuleId == module.ModuleId).Phase == StartupReadiness.Registered))
                Set(module.ModuleId, module.Label, StartupReadiness.Failed, 0, "startup.blocked", 0);
            publish?.Invoke(Snapshot);
            throw;
        }
        finally { Volatile.Write(ref _running, 0); }
    }

    private static async Task ObserveAllAsync(IEnumerable<Task> tasks)
    {
        try { await Task.WhenAll(tasks); }
        catch { /* Preserve the primary cancellation or module failure after observing every sibling. */ }
    }

    private async Task RunModuleAsync(StartupModuleDescriptor module, CancellationToken cancellation,
        Action<IReadOnlyList<StartupModuleSnapshot>>? publish)
    {
        var elapsed = Stopwatch.StartNew();
        for (int attempt = 0; ; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (attempt > 0) Set(module.ModuleId, module.Label, StartupReadiness.Retrying, 0, null, elapsed.ElapsedMilliseconds);
            try
            {
                var timeout = module.Timeout ?? TimeSpan.FromSeconds(30);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                deadline.CancelAfter(timeout);
                int acceptingReports = 1;
                var context = new StartupModuleContext(module.ModuleId, Generation, deadline.Token,
                    (phase, progress) =>
                    {
                        if (Volatile.Read(ref acceptingReports) == 0 || deadline.IsCancellationRequested) return;
                        if (phase is not (StartupReadiness.ResourcesWarm or StartupReadiness.SurfaceReady or StartupReadiness.Interactive))
                            throw new ArgumentException("Modules may only report readiness phases.");
                        lock (_gate)
                        {
                            if (Rank(phase) < Rank(_snapshots[module.ModuleId].Phase)) return;
                            Set(module.ModuleId, module.Label, phase, progress, null, elapsed.ElapsedMilliseconds);
                        }
                    });
                Task operation = module.Start(context);
                try { await operation.WaitAsync(deadline.Token); }
                catch (OperationCanceledException)
                {
                    deadline.Cancel();
                    bool unresponsive = false;
                    if (!operation.IsCompleted)
                    {
                        try { await operation.WaitAsync(TimeSpan.FromSeconds(2)); }
                        catch (TimeoutException)
                        {
                            _ = operation.ContinueWith(task => _ = task.Exception, CancellationToken.None,
                                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                            unresponsive = true;
                        }
                        catch (OperationCanceledException) { }
                        catch { }
                    }
                    if (cancellation.IsCancellationRequested)
                    {
                        Set(module.ModuleId, module.Label, StartupReadiness.Cancelled, 0, "startup.cancelled", elapsed.ElapsedMilliseconds);
                        publish?.Invoke(Snapshot);
                        throw new OperationCanceledException(cancellation);
                    }
                    if (unresponsive) throw new StartupModuleException("startup.timeout.unresponsive", module.ModuleId);
                    throw new TimeoutException("Startup module deadline elapsed: " + module.ModuleId);
                }
                finally { Interlocked.Exchange(ref acceptingReports, 0); }
                StartupModuleSnapshot current;
                lock (_gate) current = _snapshots[module.ModuleId];
                if (current.Phase is StartupReadiness.Failed or StartupReadiness.Cancelled)
                    throw new StartupModuleException(current.ErrorCode ?? "startup.module.failed", module.ModuleId);
                if (Rank(current.Phase) < Rank(module.ReadyWhen))
                    throw new StartupModuleException("startup.readiness.missing", module.ModuleId);
                Set(module.ModuleId, module.Label, current.Phase, 1, null, elapsed.ElapsedMilliseconds);
                DiagnosticLog.Write("startup-module-ready", $"module={module.ModuleId}; phase={_snapshots[module.ModuleId].Phase}; elapsedMs={elapsed.ElapsedMilliseconds}; attempt={attempt + 1}");
                publish?.Invoke(Snapshot);
                return;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                Set(module.ModuleId, module.Label, StartupReadiness.Cancelled, 0, "startup.cancelled", elapsed.ElapsedMilliseconds);
                publish?.Invoke(Snapshot);
                throw;
            }
            catch (Exception error)
            {
                if (cancellation.IsCancellationRequested)
                {
                    Set(module.ModuleId, module.Label, StartupReadiness.Cancelled, 0, "startup.cancelled", elapsed.ElapsedMilliseconds);
                    publish?.Invoke(Snapshot);
                    throw new OperationCanceledException(cancellation);
                }
                string errorCode = error is StartupModuleException moduleError ? moduleError.Code :
                    error is TimeoutException ? "startup.module.timeout" : "startup.module.failed";
                DiagnosticLog.Write("startup-module-failure", $"module={module.ModuleId}; code={errorCode}; type={error.GetType().Name}; attempt={attempt + 1}");
                if (attempt < module.Retries && errorCode != "startup.timeout.unresponsive")
                {
                    Set(module.ModuleId, module.Label, StartupReadiness.Retrying, 0, errorCode, elapsed.ElapsedMilliseconds);
                    publish?.Invoke(Snapshot);
                    try { await Task.Delay(TimeSpan.FromMilliseconds(200 * (attempt + 1)), cancellation); }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                    {
                        Set(module.ModuleId, module.Label, StartupReadiness.Cancelled, 0, "startup.cancelled", elapsed.ElapsedMilliseconds);
                        publish?.Invoke(Snapshot);
                        throw;
                    }
                    continue;
                }
                Set(module.ModuleId, module.Label, StartupReadiness.Failed, 0, errorCode, elapsed.ElapsedMilliseconds);
                publish?.Invoke(Snapshot);
                throw;
            }
        }
    }

    internal void MarkInteractive(string moduleId)
        => ReportModulePhase(moduleId, Generation, StartupReadiness.Interactive);

    internal bool ReportModulePhase(string moduleId, int generation, StartupReadiness phase, double progress = 1)
    {
        if (generation != Generation || phase is not (StartupReadiness.SurfaceReady or StartupReadiness.Interactive)) return false;
        var module = _modules.SingleOrDefault(item => item.ModuleId == moduleId)
            ?? throw new KeyNotFoundException("Unknown startup module: " + moduleId);
        StartupModuleSnapshot previous;
        lock (_gate) previous = _snapshots[moduleId];
        if (previous.Phase is StartupReadiness.Failed or StartupReadiness.Cancelled) return false;
        if (Rank(previous.Phase) < Rank(StartupReadiness.SurfaceReady))
        {
            if (phase == StartupReadiness.Interactive) throw new InvalidOperationException("A module cannot become interactive before its surface is ready.");
        }
        if (Rank(phase) < Rank(previous.Phase)) return false;
        Set(moduleId, module.Label, phase, Math.Clamp(progress, 0, 1), null, previous.ElapsedMilliseconds);
        return true;
    }

    private IReadOnlyList<StartupModuleDescriptor> TopologicalOrder()
    {
        var byId = _modules.ToDictionary(module => module.ModuleId, StringComparer.Ordinal);
        var pending = new HashSet<string>(byId.Keys, StringComparer.Ordinal);
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<StartupModuleDescriptor>(_modules.Count);
        while (pending.Count > 0)
        {
            var ready = _modules.Where(module => pending.Contains(module.ModuleId) && module.Dependencies.All(emitted.Contains)).ToArray();
            if (ready.Length == 0)
            {
                string code = pending.Any(id => byId[id].Dependencies.Any(dependency => !byId.ContainsKey(dependency)))
                    ? "startup.dependency.missing" : "startup.dependency.cycle";
                DiagnosticLog.Write("startup-registry-failure", $"code={code}; modules={string.Join(',', pending.Order())}");
                throw new StartupModuleException(code, string.Join(',', pending.Order()));
            }
            foreach (var module in ready)
            {
                pending.Remove(module.ModuleId);
                emitted.Add(module.ModuleId);
                result.Add(module);
            }
        }
        return result;
    }

    private void Set(string id, string label, StartupReadiness phase, double progress, string? errorCode, long elapsed)
    {
        var descriptor = _modules.FirstOrDefault(module => module.ModuleId == id);
        var snapshot = new StartupModuleSnapshot(id, Generation, label,
            descriptor?.ReadyWhen ?? StartupReadiness.SurfaceReady, phase, Math.Clamp(progress, 0, 1), errorCode, elapsed);
        lock (_gate) _snapshots[id] = snapshot;
        try { ModuleChanged?.Invoke(snapshot); }
        catch (Exception error) { DiagnosticLog.Write("startup-observer", error.GetType().Name); }
    }

    private static int Rank(StartupReadiness phase) => phase switch
    {
        StartupReadiness.Registered => 0,
        StartupReadiness.ResourcesWarm => 1,
        StartupReadiness.SurfaceReady => 2,
        StartupReadiness.Interactive => 3,
        _ => -1
    };
}

internal sealed class StartupModuleException(string code, string moduleId) : Exception($"{code}:{moduleId}")
{
    internal string Code { get; } = code;
}
