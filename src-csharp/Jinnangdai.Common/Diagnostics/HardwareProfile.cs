using System.Runtime.InteropServices;
using System.Text;

namespace Jinnangdai.Common.Diagnostics;

public static class HardwareProfile
{
    private readonly record struct MemorySnapshot(ulong TotalPhysicalBytes, ulong AvailablePhysicalBytes);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysicalBytes;
        public ulong AvailablePhysicalBytes;
        public ulong TotalPageFileBytes;
        public ulong AvailablePageFileBytes;
        public ulong TotalVirtualBytes;
        public ulong AvailableVirtualBytes;
        public ulong AvailableExtendedVirtualBytes;
    }

    private static readonly (uint Feature, string Name)[] ProcessorFeatures =
    [
        (10, "SSE2"),
        (13, "SSE3"),
        (36, "SSSE3"),
        (37, "SSE4.1"),
        (38, "SSE4.2"),
        (39, "AVX"),
        (40, "AVX2")
    ];

    public static string Describe()
    {
        string features = string.Join(",", ProcessorFeatures.Where(feature => IsProcessorFeaturePresent(feature.Feature)).Select(feature => feature.Name));
        string displayAdapters = ReadDisplayAdapters();
        var memory = ReadMemory();
        string physicalMemory = memory is { } snapshot
            ? $"{snapshot.TotalPhysicalBytes}; availablePhysicalBytes={snapshot.AvailablePhysicalBytes}"
            : "unavailable";
        return $"os={RuntimeInformation.OSDescription}; osVersion={Environment.OSVersion.Version}; processArch={RuntimeInformation.ProcessArchitecture}; osArch={RuntimeInformation.OSArchitecture}; framework={RuntimeInformation.FrameworkDescription}; processor={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unknown"}; logicalProcessors={Environment.ProcessorCount}; totalPhysicalBytes={physicalMemory}; lowResource={LowResourcePolicy.IsLowResource(memory?.TotalPhysicalBytes, Environment.ProcessorCount)}; cpuFeatures={features}; displayAdapters={displayAdapters}";
    }

    public static bool IsLowResourceDevice => LowResourcePolicy.IsLowResource(ReadMemory()?.TotalPhysicalBytes, Environment.ProcessorCount);

    private static MemorySnapshot? ReadMemory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status)
            ? new MemorySnapshot(status.TotalPhysicalBytes, status.AvailablePhysicalBytes)
            : null;
    }

    private static string ReadDisplayAdapters()
    {
        try
        {
            var output = new StringBuilder();
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (key == null) return "unavailable";
            foreach (string name in key.GetSubKeyNames().Where(name => name.Length == 4 && name.All(character => character is >= '0' and <= '9')).Take(32))
            {
                using var device = key.OpenSubKey(name);
                if (device?.GetValue("DriverDesc") is not string description || string.IsNullOrWhiteSpace(description)) continue;
                string normalized = new string(description.Where(character => !char.IsControl(character)).ToArray()).Trim();
                if (normalized.Length == 0 || output.ToString().IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (output.Length > 0) output.Append('|');
                output.Append(normalized, 0, Math.Min(normalized.Length, 120));
                if (device?.GetValue("DriverVersion") is string version && Version.TryParse(version, out var driverVersion))
                    output.Append(' ').Append(driverVersion);
                if (output.Length >= 480) return output.ToString();
            }
            return output.Length == 0 ? "unavailable" : output.ToString();
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return "unavailable";
        }
    }

    [DllImport("kernel32.dll")]
    private static extern bool IsProcessorFeaturePresent(uint processorFeature);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus buffer);
}
