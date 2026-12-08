using System.Security.Cryptography;
using System.Text.Json;

namespace Jinnangdai.Common.Installation;

public sealed record UninstallResult(string[] Removed, string[] Preserved);

public static class OwnedFileUninstaller
{
    public static UninstallResult RemoveOwnedFiles(string directory)
    {
        string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
        if (root.Equals(Path.GetPathRoot(root)?.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.Windows) }
                .Any(path => root.Equals(path, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("卸载目录不能是系统或用户根目录。");
        EnsureNoLinks(root, root);
        string manifestPath = Path.Combine(root, ReleasePackage.ManifestName);
        if (!File.Exists(manifestPath)) return new([], Directory.GetFiles(root));
        if (new FileInfo(manifestPath).Length > 2 * 1024 * 1024) throw new InvalidDataException("卸载清单过大。");
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (manifest.RootElement.GetProperty("Schema").GetInt32() != 1) throw new InvalidDataException("卸载清单无效。");
        var entries = manifest.RootElement.GetProperty("Files").EnumerateArray().ToArray();
        if (entries.Length is < 6 or > 5000) throw new InvalidDataException("卸载清单不完整。");
        var candidates = new Dictionary<string, (long Bytes, string Hash)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            string relative = entry.GetProperty("Path").GetString() ?? "";
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':') ||
                relative.Replace('\\', '/').Split('/').Any(part => part is "" or "." or "..") || !ReleasePackage.IsRuntimeFile(relative))
                throw new InvalidDataException("卸载清单路径无效。");
            string target = Path.GetFullPath(Path.Combine(root, relative));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !candidates.TryAdd(target, (entry.GetProperty("Bytes").GetInt64(), entry.GetProperty("Sha256").GetString() ?? "")))
                throw new InvalidDataException("卸载清单包含重复或越界路径。");
            EnsureNoLinks(root, target);
        }
        if (!candidates.ContainsKey(Path.Combine(root, "Jinnangdai.Client.exe")) || !candidates.ContainsKey(Path.Combine(root, "Jinnangdai.Resources.dll")))
            throw new InvalidDataException("卸载清单缺少产品标识。");
        var removed = new List<string>(); var preserved = new List<string>();
        foreach (var item in candidates)
        {
            if (!File.Exists(item.Key)) continue;
            try
            {
                EnsureNoLinks(root, item.Key);
                using (var content = File.OpenRead(item.Key))
                    if (content.Length != item.Value.Bytes || !Convert.ToHexString(SHA256.HashData(content)).Equals(item.Value.Hash, StringComparison.OrdinalIgnoreCase))
                    { preserved.Add(item.Key); continue; }
                File.Delete(item.Key); removed.Add(item.Key);
                string? parent = Path.GetDirectoryName(item.Key);
                while (parent != null && !parent.Equals(root, StringComparison.OrdinalIgnoreCase) && !Directory.EnumerateFileSystemEntries(parent).Any())
                { Directory.Delete(parent); parent = Path.GetDirectoryName(parent); }
            }
            catch (IOException) { preserved.Add(item.Key); }
            catch (UnauthorizedAccessException) { preserved.Add(item.Key); }
        }
        // Keep the manifest for retry when a running/unreadable file remains.
        if (preserved.Count == 0) { File.Delete(manifestPath); removed.Add(manifestPath); }
        if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
        return new(removed.ToArray(), preserved.ToArray());
    }

    private static void EnsureNoLinks(string root, string path)
    {
        string? current = path;
        while (current != null)
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("卸载路径不能经过链接。");
            // Also validate ancestors, including the parent of the install root.
            current = Path.GetDirectoryName(current);
        }
    }
}
