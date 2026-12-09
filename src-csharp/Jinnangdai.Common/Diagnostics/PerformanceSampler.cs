using System.Diagnostics;

namespace Jinnangdai.Common.Diagnostics;

public sealed record PerformanceSample(long ElapsedMilliseconds, int TabCount, int ProcessCount,
    long WorkingSet, long PrivateBytes, double CpuMilliseconds, long StartupMilliseconds, int Recoveries, int ProcessFailures,
    int HandleCount = 0, int ThreadCount = 0);

public interface IPerformanceSampler
{
    PerformanceSample Capture(IEnumerable<int> processIds, int tabCount, long startupMilliseconds = 0, int recoveries = 0, int processFailures = 0);
}

public sealed class PerformanceSampler : IPerformanceSampler
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly Dictionary<int, TimeSpan> _previousCpu = new();
    public PerformanceSample Capture(IEnumerable<int> processIds, int tabCount, long startupMilliseconds = 0, int recoveries = 0, int processFailures = 0)
    {
        long working = 0, privateBytes = 0; double cpu = 0; int count = 0, handles = 0, threads = 0;
        var alive = new HashSet<int>();
        foreach (int id in processIds.Distinct())
        {
            try
            {
                using var process = Process.GetProcessById(id);
                var used = process.TotalProcessorTime;
                if (_previousCpu.TryGetValue(id, out var previous)) cpu += Math.Max(0, (used - previous).TotalMilliseconds);
                _previousCpu[id] = used; alive.Add(id);
                working += process.WorkingSet64; privateBytes += process.PrivateMemorySize64; count++;
                handles += process.HandleCount; threads += process.Threads.Count;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        foreach (int id in _previousCpu.Keys.Where(id => !alive.Contains(id)).ToArray()) _previousCpu.Remove(id);
        return new(_watch.ElapsedMilliseconds, tabCount, count, working, privateBytes, cpu, startupMilliseconds, recoveries, processFailures, handles, threads);
    }
}
