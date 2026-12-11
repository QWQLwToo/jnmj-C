using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

if (args.Length != 3 || !int.TryParse(args[0], out int pid) || !int.TryParse(args[2], out int timeout)) return 2;
string output = Path.GetFullPath(args[1]); Directory.CreateDirectory(output);
using var log = new StreamWriter(Path.Combine(output, "debug-events.jsonl")) { AutoFlush = true };
void Record(object entry) => log.WriteLine(JsonSerializer.Serialize(entry));
if (!Native.DebugActiveProcess(pid))
{ Record(new { stage = "attach-failed", pid, error = new Win32Exception().Message }); return 3; }
Native.DebugSetProcessKillOnExit(false);
using var process = Process.GetProcessById(pid);
var clock = Stopwatch.StartNew(); bool exited = false;
bool initialBreakpoint = true;
try
{
    Record(new { stage = "attached", pid, createdUtc = process.StartTime.ToUniversalTime() });
    File.WriteAllText(Path.Combine(output, "attached.txt"), pid.ToString());
    while (clock.Elapsed.TotalSeconds < timeout)
    {
        if (!Native.WaitForDebugEvent(out var ev, 1000)) continue;
        uint continuation = 0x00010002; // DBG_CONTINUE
        if (ev.Code == 1)
        {
            Record(new { stage = "exception", pid, ev.Thread, exception = $"0x{ev.ExceptionCode:X8}", firstChance = ev.FirstChance, address = ev.Address.ToString("X") });
            // Isolated startup diagnostics only. WinRT's originate-error event
            // carries the bounded message before CoreMessaging reports a stowed
            // exception; a terminal exception code alone loses that cause.
            if (File.Exists(Path.Combine(output, "data", ".diagnostic-sandbox")) &&
                ev.ExceptionCode == 0x40080201 && ev.ParameterCount >= 3 && ev.Parameter1 is > 0 and <= 1024)
            {
                byte[] buffer = new byte[checked((int)ev.Parameter1 * 2)];
                if (Native.ReadProcessMemory(process.Handle, (nint)ev.Parameter2, buffer, (nuint)buffer.Length, out nuint read))
                    Record(new { stage = "winrt-error", pid, ev.Thread, hresult = $"0x{ev.Parameter0 & 0xffffffff:X8}",
                        message = System.Text.Encoding.Unicode.GetString(buffer, 0, (int)read).TrimEnd('\0') });
            }
            if (ev.FirstChance == 0)
            {
                using var dump = File.Create(Path.Combine(output, $"native-{pid}-{ev.ExceptionCode:X8}.dmp"));
                bool saved = Native.MiniDumpWriteDump(process.Handle, (uint)pid, dump.SafeFileHandle.DangerousGetHandle(), 0x1026, 0, 0, 0);
                Record(new { stage = "dump", saved, error = saved ? null : new Win32Exception().Message });
            }
            // The initial debugger breakpoint is the only handled exception.
            if (ev.ExceptionCode == 0x80000003 && ev.FirstChance == 1 && initialBreakpoint) initialBreakpoint = false;
            else continuation = 0x80010001;
        }
        if (ev.Code is 3 or 6 && ev.FileHandle != 0) Native.CloseHandle(ev.FileHandle);
        if (ev.Code == 3)
        {
            if (ev.ProcessHandle != 0) Native.CloseHandle(ev.ProcessHandle);
            if (ev.ThreadHandle != 0) Native.CloseHandle(ev.ThreadHandle);
        }
        if (ev.Code == 2 && ev.FileHandle != 0) Native.CloseHandle(ev.FileHandle);
        if (ev.Code == 5)
        {
            exited = true;
            Record(new { stage = "exit", pid, exitCode = ev.ExitCode, hex = $"0x{ev.ExitCode:X8}", elapsedMs = clock.ElapsedMilliseconds });
        }
        Native.ContinueDebugEvent(ev.Process, ev.Thread, continuation);
        if (exited) break;
    }
    if (!exited) Record(new { stage = "timeout", pid });
}
finally { if (!exited) Native.DebugActiveProcessStop(pid); }
return exited ? 0 : 4;

internal static class Native
{
    [StructLayout(LayoutKind.Explicit, Size = 176)]
    internal struct Event
    {
        [FieldOffset(0)] internal uint Code;
        [FieldOffset(4)] internal uint Process;
        [FieldOffset(8)] internal uint Thread;
        [FieldOffset(16)] internal uint ExceptionCode;
        [FieldOffset(32)] internal nint Address;
        [FieldOffset(40)] internal uint ParameterCount;
        [FieldOffset(48)] internal ulong Parameter0;
        [FieldOffset(56)] internal ulong Parameter1;
        [FieldOffset(64)] internal ulong Parameter2;
        [FieldOffset(168)] internal uint FirstChance;
        [FieldOffset(16)] internal nint FileHandle;
        [FieldOffset(24)] internal nint ProcessHandle;
        [FieldOffset(32)] internal nint ThreadHandle;
        [FieldOffset(16)] internal uint ExitCode;
    }
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool DebugActiveProcess(int pid);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool DebugActiveProcessStop(int pid);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool DebugSetProcessKillOnExit(bool kill);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool WaitForDebugEvent(out Event ev, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool ContinueDebugEvent(uint pid, uint tid, uint status);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool ReadProcessMemory(nint process, nint address, byte[] buffer, nuint size, out nuint read);
    [DllImport("dbghelp.dll", SetLastError = true)] internal static extern bool MiniDumpWriteDump(nint process, uint pid, nint file, uint type, nint exception, nint streams, nint callback);
}
