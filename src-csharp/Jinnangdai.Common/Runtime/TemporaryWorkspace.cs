namespace Jinnangdai.Common.Runtime;

public static class TemporaryWorkspace
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Swept = new();

    public static string Create(string purpose)
    {
        if (purpose is not ("plugin-import" or "plugin-download" or "asset-fallback")) throw new ArgumentException(nameof(purpose));
        string root = Path.Combine(ClientLaunchContext.Current.DataRoot, ".tmp", purpose);
        Directory.CreateDirectory(root);
        if (Swept.TryAdd(root, 0)) Sweep(root);
        string workspace = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(workspace, ".owner"), Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return workspace;
    }

    private static void Sweep(string root)
    {
        foreach (string directory in Directory.GetDirectories(root))
        {
            try
            {
                var item = new DirectoryInfo(directory);
                if (!Guid.TryParseExact(item.Name, "N", out _) || item.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                    item.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-7)) continue;
                string ownerFile = Path.Combine(directory, ".owner");
                if (File.Exists(ownerFile) && (IsReparsePoint(ownerFile) || !int.TryParse(File.ReadAllText(ownerFile), out int owner) || IsProcessAlive(owner))) continue;
                if (!item.EnumerateFileSystemInfos().All(file => !file.Attributes.HasFlag(FileAttributes.ReparsePoint) && file is FileInfo)) continue;
                foreach (var file in item.EnumerateFiles()) file.Delete();
                item.Delete();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static void Release(string path)
    {
        try { File.Delete(path); File.Delete(Path.Combine(Path.GetDirectoryName(path)!, ".owner")); Directory.Delete(Path.GetDirectoryName(path)!); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool IsProcessAlive(int pid)
    {
        try { using var process = System.Diagnostics.Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }
}
