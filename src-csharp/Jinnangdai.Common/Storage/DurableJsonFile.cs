using System.Text.Json;

namespace Jinnangdai.Common.Storage;

public enum StorageHealth { Missing, Valid, Recovered, Blocked }

// One owner serializes access. A broken primary is never replaced by defaults,
// and a backup is used only after it has passed the same parser as the primary.
public sealed class DurableJsonFile<T>(string path, Func<string, T> parse) where T : class
{
    public string Path { get; } = System.IO.Path.GetFullPath(path);
    public StorageHealth Health { get; private set; } = StorageHealth.Missing;
    public string? Error { get; private set; }
    public string? PreservedPath { get; private set; }

    public T Read(Func<T> missing)
    {
        try
        {
            string json = File.ReadAllText(Path);
            T result = parse(json);
            Health = StorageHealth.Valid;
            Error = null;
            return result;
        }
        catch (FileNotFoundException) { return ReadMissingOrBackup(missing); }
        catch (DirectoryNotFoundException) { return ReadMissingOrBackup(missing); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Error = ex.Message;
            Health = StorageHealth.Blocked;
            try
            {
                string backup = File.ReadAllText(Path + ".bak");
                T result = parse(backup);
                PreservedPath = Path + ".corrupt-" + Guid.NewGuid().ToString("N");
                File.Copy(Path, PreservedPath, false);
                Replace(backup, keepBackup: false);
                Health = StorageHealth.Recovered;
                Error = null;
                return result;
            }
            catch (Exception recovery) when (recovery is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            { Error += "；备份恢复未完成：" + recovery.Message; }
            return missing();
        }
    }

    private T ReadMissingOrBackup(Func<T> missing)
    {
        try
        {
            if (!File.Exists(Path + ".bak")) { Health = StorageHealth.Missing; return missing(); }
            string backup = File.ReadAllText(Path + ".bak");
            T result = parse(backup);
            Replace(backup, keepBackup: false);
            Health = StorageHealth.Recovered;
            Error = null;
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { Health = StorageHealth.Blocked; Error = ex.Message; return missing(); }
    }

    public void Write(T value)
    {
        if (Health == StorageHealth.Blocked) throw new IOException("文件读取失败，已阻止覆盖：" + Error);
        try
        {
            string json = JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
            _ = parse(json);
            // Detect external damage instead of promoting it to the valid backup.
            if (File.Exists(Path)) _ = parse(File.ReadAllText(Path));
            Replace(json, keepBackup: true);
            Health = StorageHealth.Valid;
            Error = null;
        }
        catch (Exception ex) { Error = ex.Message; throw; }
    }

    private void Replace(string json, bool keepBackup)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        string temporary = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 1024, true)) { writer.Write(json); writer.Flush(); }
                stream.Flush(true);
            }
            if (File.Exists(Path)) File.Replace(temporary, Path, keepBackup ? Path + ".bak" : null);
            else
            {
                File.Move(temporary, Path);
                // The first successful save also has a recoverable validated copy.
                if (keepBackup && !File.Exists(Path + ".bak")) File.Copy(Path, Path + ".bak");
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
