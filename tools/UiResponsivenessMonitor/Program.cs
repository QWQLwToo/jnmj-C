using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

if (args.Length != 3 || !int.TryParse(args[0], out int pid) || !int.TryParse(args[2], out int seconds)) return 2;
string output = Path.GetFullPath(args[1]); Directory.CreateDirectory(output);
using var log = new StreamWriter(Path.Combine(output, "window-responsiveness.jsonl")) { AutoFlush = true };
void Record(object value) => log.WriteLine(JsonSerializer.Serialize(value));
using var process = Process.GetProcessById(pid);
var clock = Stopwatch.StartNew(); bool dumped = false;
TimeSpan previousCpu = TimeSpan.Zero;
while (clock.Elapsed.TotalSeconds < seconds)
{
    process.Refresh(); if (process.HasExited) break;
    nint window = process.MainWindowHandle;
    if (window != 0)
    {
        uint thread = Native.GetWindowThreadProcessId(window, out _);
        TimeSpan cpu = TimeSpan.Zero;
        try { using var ui = process.Threads.Cast<ProcessThread>().FirstOrDefault(t => t.Id == thread); cpu = ui?.TotalProcessorTime ?? TimeSpan.Zero; }
        catch (InvalidOperationException) { }
        var probe = Stopwatch.StartNew();
        bool responsive = Native.SendMessageTimeout(window, 0, 0, 0, 0x0003, 1000, out _) != 0;
        Record(new { time = DateTimeOffset.UtcNow, elapsedMs = clock.ElapsedMilliseconds, pid, thread,
            roundTripMs = probe.Elapsed.TotalMilliseconds, responsive, uiCpuDeltaMs = Math.Max(0, (cpu - previousCpu).TotalMilliseconds) });
        previousCpu = cpu;
        if (!responsive && !dumped)
        {
            // A single sampled dump only on a genuinely non-answering window.
            // Its pause is explicit evidence overhead, never a performance pass.
            dumped = true;
            using var dump = File.Create(Path.Combine(output, "window-unresponsive.dmp"));
            bool saved = Native.MiniDumpWriteDump(process.Handle, (uint)pid, dump.SafeFileHandle.DangerousGetHandle(), 0x1026, 0, 0, 0);
            Record(new { stage = "unresponsive-dump", saved, error = Marshal.GetLastWin32Error() });
        }
    }
    Thread.Sleep(100);
}
Record(new { stage = "finished", pid, dumped });
return 0;

internal static class Native
{
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", SetLastError = true)] internal static extern nint SendMessageTimeout(nint window, uint message, nint wparam, nint lparam, uint flags, uint timeout, out nint result);
    [DllImport("dbghelp.dll", SetLastError = true)] internal static extern bool MiniDumpWriteDump(nint process, uint pid, nint file, uint type, nint exception, nint streams, nint callback);
}
