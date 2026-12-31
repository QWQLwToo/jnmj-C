using System.Diagnostics;
using Jinnangdai.Common;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Win7;

internal static class StartupLog
{
    private static string CurrentPath => Path.Combine(Program.DataRoot, "startup.log");

    internal static void Write(string session, string category, string message)
    {
        try
        {
            Directory.CreateDirectory(Program.DataRoot);
            string path = CurrentPath;
            if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
            {
                File.Delete(path + ".1");
                File.Move(path, path + ".1");
            }
            using var process = Process.GetCurrentProcess();
            using var writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
            writer.WriteLine($"{DateTimeOffset.UtcNow:O} [{category}] [pid={process.Id}; session={session}] {message.Replace('\r', ' ').Replace('\n', ' ')}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    internal static string Export(string session)
    {
        Directory.CreateDirectory(Program.DataRoot);
        string path = Path.Combine(Program.DataRoot, $"diagnostics-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
        using var writer = new StreamWriter(path);
        writer.WriteLine($"Client={ClientVersionInfo.RawVersion}; Edition=Win7; Session={session}; OS={Environment.OSVersion.Version}; ExportedUtc={DateTimeOffset.UtcNow:O}");
        writer.WriteLine(HardwareProfile.Describe());
        foreach (string source in new[] { CurrentPath + ".1", CurrentPath })
        {
            try
            {
                using var reader = new StreamReader(new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                while (reader.ReadLine() is { } line) writer.WriteLine(line);
            }
            catch (FileNotFoundException) { }
        }
        return path;
    }
}
