using System.Globalization;
using System.Text.Json;
using Jinnangdai.Common.Runtime;

namespace Jinnangdai.Common.Diagnostics;

internal sealed record NativeCrashSignature(DateTimeOffset Time, string Module, string ModuleVersion, string Code, string Offset)
{
    // Only associate a WER report when both process identity and its lifetime
    // match. A nearby report from another account/client is not this session.
    internal static NativeCrashSignature? Parse(IEnumerable<string> lines, RunState run, DateTimeOffset before)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines)
        {
            int equals = line.IndexOf('=');
            if (equals > 0) fields[line[..equals]] = line[(equals + 1)..];
        }
        string Field(string key) => fields.GetValueOrDefault(key, "");
        if (Field("NsAppName") != "Jinnangdai.Client.exe" ||
            !long.TryParse(Field("EventTime"), out long ticks)) return null;
        string identity = Field("AppSessionGuid").Split('-')[0];
        if (!int.TryParse(identity, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int pid) || pid != run.Pid) return null;
        DateTimeOffset time;
        try { time = DateTimeOffset.FromFileTime(ticks); }
        catch (ArgumentOutOfRangeException) { return null; }
        if (time.UtcTicks < run.CreationTicks || time > before) return null;
        return new(time, Field("Sig[3].Value"), Field("Sig[4].Value"), Field("Sig[6].Value"), Field("Sig[7].Value"));
    }

    internal static IEnumerable<string> ReadReports(RunState run, DateTimeOffset before)
    {
        var results = new List<string>();
        string wer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER");
        foreach (string folder in new[] { "ReportArchive", "ReportQueue" })
        {
            try
            {
                string root = Path.Combine(wer, folder);
                if (!Directory.Exists(root)) continue;
                foreach (string directory in Directory.EnumerateDirectories(root, "AppCrash_Jinnangdai.Clien*")
                    .OrderByDescending(Directory.GetLastWriteTimeUtc).Take(32))
                {
                    try
                    {
                        string path = Path.Combine(directory, "Report.wer");
                        if (!File.Exists(path) || new FileInfo(path).Length > 512 * 1024) continue;
                        var signature = Parse(File.ReadLines(path), run, before);
                        if (signature != null) results.Add(JsonSerializer.Serialize(signature));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return results.Distinct();
    }
}
