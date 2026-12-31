using System.Security.Cryptography;
using System.Text.Json;

#if JND_NATIVE_LAUNCHER
namespace Jinnangdai.Launcher.Runtime;
#else
namespace Jinnangdai.Common.Runtime;
#endif

// Shared by the native installer, native launcher and the actual WebView host.
// SDK/loader DLLs alone never constitute a bundled browser runtime.
public static class WebViewRuntimeSelection
{
    public static string? ResolvePackagedFolder(string installationDirectory)
    {
        string manifestPath = Path.Combine(installationDirectory, "release-manifest.json");
        if (!File.Exists(manifestPath)) return null;
        if (new FileInfo(manifestPath).Length > 2 * 1024 * 1024) throw new InvalidDataException("发布清单过大。");
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (!document.RootElement.TryGetProperty("WebView2RuntimeFolder", out var property) || property.ValueKind == JsonValueKind.Null)
            return null;
        string relative = property.GetString() ?? throw new InvalidDataException("内置 WebView2 路径无效。");
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installationDirectory));
        string folder = SafeChild(root, relative);
        string prefix = relative.Replace('\\', '/').TrimEnd('/') + "/";
        var required = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "msedgewebview2.exe", "icudtl.dat", "resources.pak" };
        int count = 0;
        foreach (var entry in document.RootElement.GetProperty("Files").EnumerateArray())
        {
            string name = entry.GetProperty("Path").GetString() ?? "";
            if (!name.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string path = SafeChild(root, name);
            using var stream = File.OpenRead(path);
            if (stream.Length != entry.GetProperty("Bytes").GetInt64() ||
                !Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.GetProperty("Sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("内置 WebView2 文件损坏：" + name);
            required.Remove(Path.GetRelativePath(folder, path).Replace('\\', '/'));
            count++;
        }
        if (required.Count != 0 || count < 4 || !IsX64Executable(Path.Combine(folder, "msedgewebview2.exe")))
            throw new InvalidDataException("内置 WebView2 不完整或架构不匹配。");
        return folder;
    }

    public static string SafeChild(string directory, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':') ||
            relative.Replace('\\', '/').Split('/').Any(p => p is ".." or "." or ""))
            throw new InvalidDataException("安装维护路径无效。");
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string result = Path.GetFullPath(Path.Combine(root, relative));
        if (!result.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("安装维护路径越界。");
        string? current = result;
        while (current != null && !current.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("安装维护路径不能包含链接。");
            current = Path.GetDirectoryName(current);
        }
        if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("安装目录不能是链接。");
        return result;
    }

    public static bool IsX64Executable(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 64 || reader.ReadUInt16() != 0x5A4D) return false;
        stream.Position = 0x3C;
        int offset = reader.ReadInt32();
        if (offset < 64 || offset > stream.Length - 6) return false;
        stream.Position = offset;
        return reader.ReadUInt32() == 0x00004550 && reader.ReadUInt16() == 0x8664;
    }
}
