using System.Diagnostics;

namespace Jinnangdai.Common.Diagnostics;

public sealed record PerformanceSample(long ElapsedMilliseconds, int TabCount, int ProcessCount,
    long WorkingSet, long PrivateBytes, double CpuMilliseconds, long StartupMilliseconds, int Recoveries, int ProcessFailures,
    int HandleCount = 0, int ThreadCount = 0, long SampleIntervalMilliseconds = 0, double CpuPercent = 0,
    IReadOnlyDictionary<string, double>? CpuMillisecondsByProcessKind = null,
    IReadOnlyDictionary<string, ProcessMemorySample>? MemoryByProcessKind = null);

public readonly record struct ProcessMemorySample(int ProcessCount, long WorkingSet, long PrivateBytes);

public interface IPerformanceSampler
{
    PerformanceSample Capture(IEnumerable<int> processIds, int tabCount, long startupMilliseconds = 0, int recoveries = 0, int processFailures = 0);
}

public sealed class PerformanceSampler : IPerformanceSampler
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly Dictionary<int, (DateTime StartedAt, TimeSpan Cpu)> _previousCpu = new();
    private long _previousSampleMilliseconds;
    public PerformanceSample Capture(IEnumerable<int> processIds, int tabCount, long startupMilliseconds = 0, int recoveries = 0, int processFailures = 0)
        => Capture(processIds.Distinct().ToDictionary(id => id, _ => "Process"), tabCount, startupMilliseconds, recoveries, processFailures);

    public PerformanceSample Capture(IReadOnlyDictionary<int, string> processes, int tabCount, long startupMilliseconds = 0, int recoveries = 0, int processFailures = 0)
    {
        long working = 0, privateBytes = 0; double cpu = 0; int count = 0, handles = 0, threads = 0;
        long elapsed = _watch.ElapsedMilliseconds;
        long interval = _previousSampleMilliseconds == 0 ? 0 : elapsed - _previousSampleMilliseconds;
        _previousSampleMilliseconds = elapsed;
        var cpuByKind = new Dictionary<string, double>();
        var memoryByKind = new Dictionary<string, ProcessMemorySample>();
        var alive = new HashSet<int>();
        foreach (var item in processes)
        {
            int id = item.Key;
            try
            {
                using var process = Process.GetProcessById(id);
                var startedAt = process.StartTime;
                var used = process.TotalProcessorTime;
                long processWorkingSet = process.WorkingSet64, processPrivateBytes = process.PrivateMemorySize64;
                int processHandles = process.HandleCount, processThreads = process.Threads.Count;
                if (_previousCpu.TryGetValue(id, out var previous) && previous.StartedAt == startedAt)
                {
                    double delta = Math.Max(0, (used - previous.Cpu).TotalMilliseconds);
                    cpu += delta;
                    cpuByKind.TryGetValue(item.Value, out double groupCpu);
                    cpuByKind[item.Value] = groupCpu + delta;
                }
                _previousCpu[id] = (startedAt, used); alive.Add(id);
                working += processWorkingSet; privateBytes += processPrivateBytes; count++;
                handles += processHandles; threads += processThreads;
                memoryByKind.TryGetValue(item.Value, out var group);
                memoryByKind[item.Value] = new(group.ProcessCount + 1, group.WorkingSet + processWorkingSet, group.PrivateBytes + processPrivateBytes);
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        foreach (int id in _previousCpu.Keys.Where(id => !alive.Contains(id)).ToArray()) _previousCpu.Remove(id);
        double percent = interval > 0 ? 100 * cpu / interval / Environment.ProcessorCount : 0;
        return new(elapsed, tabCount, count, working, privateBytes, cpu, startupMilliseconds, recoveries, processFailures,
            handles, threads, interval, percent, cpuByKind, memoryByKind);
    }
}
