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
        return Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
    }

    private static void Sweep(string root)
    {
        foreach (string directory in Directory.GetDirectories(root))
        {
            try
            {
                var item = new DirectoryInfo(directory);
                if (!Guid.TryParseExact(item.Name, "N", out _) || item.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                    item.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-2)) continue;
                foreach (var file in item.EnumerateFiles())
                    if (!file.Attributes.HasFlag(FileAttributes.ReparsePoint)) file.Delete();
                item.Delete();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static void Release(string path)
    {
        try { File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
