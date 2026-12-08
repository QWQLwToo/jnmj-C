using System.Security.Cryptography;
using System.Text.Json;
using Jinnangdai.Common.Runtime;

namespace Jinnangdai.Common.Installation;

public static class InstallerMaintenance
{
    public static bool IsLegacyUiFile(string relative) => relative == "UI/index.html" ||
        System.Text.RegularExpressions.Regex.IsMatch(relative, @"\AUI/assets/[A-Za-z0-9_-]+\.(js|css|woff2|png|svg)\z");

    public static Dictionary<string, string> VerifyLegacyUiAssets(string directory, string? manifestPath = null)
    {
        var owned = new Dictionary<string, string>(StringComparer.Ordinal);
        string ui = Path.Combine(directory, "UI");
        if (!Directory.Exists(ui)) return owned;
        manifestPath ??= Path.Combine(directory, "release-manifest.json");
        if (!File.Exists(manifestPath) || new FileInfo(manifestPath).Length > 2 * 1024 * 1024)
            throw new InvalidDataException("旧界面资源缺少有效归属清单，原文件已保留，请选择干净目录。");
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (document.RootElement.GetProperty("Schema").GetInt32() != 1) throw new InvalidDataException("旧界面资源清单无效。");
        foreach (var entry in document.RootElement.GetProperty("Files").EnumerateArray())
        {
            string relative = entry.GetProperty("Path").GetString() ?? "";
            if (!IsLegacyUiFile(relative)) continue;
            string hash = entry.GetProperty("Sha256").GetString() ?? "";
            if (hash.Length != 64 || !hash.All(Uri.IsHexDigit) || !owned.TryAdd(relative, hash))
                throw new InvalidDataException("旧界面资源清单包含无效或重复项目。");
        }
        var pending = new Stack<string>(); pending.Push(ui);
        while (pending.TryPop(out string? folder))
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("旧界面资源不能包含链接。");
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("旧界面资源不能包含链接。");
                if ((attributes & FileAttributes.Directory) != 0) { pending.Push(path); continue; }
                string relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
                if (!owned.TryGetValue(relative, out string? hash)) throw new InvalidDataException("旧界面文件归属不明，已保留：" + relative);
                using var input = File.OpenRead(path);
                if (!Convert.ToHexString(SHA256.HashData(input)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("旧界面文件已改变，已保留：" + relative);
            }
        }
        return owned;
    }

    public static int RetireLegacyUiAssets(string directory, string manifestPath, string backupRoot)
    {
        var files = VerifyLegacyUiAssets(directory, manifestPath);
        string backup = Path.Combine(backupRoot, Guid.NewGuid().ToString("N"));
        int count = 0;
        foreach (var (relative, _) in files)
        {
            string source = WebViewRuntimeSelection.SafeChild(directory, relative);
            if (!File.Exists(source)) continue;
            string destination = WebViewRuntimeSelection.SafeChild(backup, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Move(source, destination); count++;
        }
        string ui = Path.Combine(directory, "UI");
        if (Directory.Exists(ui))
        {
            foreach (string folder in Directory.EnumerateDirectories(ui, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            if (!Directory.EnumerateFileSystemEntries(ui).Any()) Directory.Delete(ui);
        }
        return count;
    }

    public static int RetireLegacyAssets(string directory, string manifestPath, string backupRoot,
        CancellationToken cancellationToken = default)
    {
        if (new FileInfo(manifestPath).Length > 2 * 1024 * 1024) throw new InvalidDataException("安装维护清单过大。");
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (document.RootElement.GetProperty("Schema").GetInt32() != 1) throw new InvalidDataException("安装维护清单版本无效。");
        // Validate the complete list before moving anything. Each move remains
        // independently repeatable after interruption; unknown files are retained.
        var moves = new List<(string Source, string Relative)>();
        foreach (var entry in document.RootElement.GetProperty("RetiredFiles").EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = WebViewRuntimeSelection.SafeChild(directory, entry.Name);
            string hash = entry.Value.GetString() ?? "";
            if (hash.Length != 64 || !hash.All(Uri.IsHexDigit)) throw new InvalidDataException("旧资源校验值无效。");
            if (!File.Exists(path)) continue;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("旧资源已改变，保留原文件，请选择干净目录：" + entry.Name);
            moves.Add((path, entry.Name));
        }
        if (moves.Count == 0) return 0;
        string backup = Path.Combine(backupRoot, Guid.NewGuid().ToString("N"));
        foreach (var move in moves)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string destination = WebViewRuntimeSelection.SafeChild(backup, move.Relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Move(move.Source, destination);
            string? parent = Path.GetDirectoryName(move.Source);
            while (parent != null && !Path.GetFullPath(parent).Equals(Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase) &&
                   !Directory.EnumerateFileSystemEntries(parent).Any())
            {
                Directory.Delete(parent);
                parent = Path.GetDirectoryName(parent);
            }
        }
        return moves.Count;
    }

    public static string DependencyExitStatus(int exitCode)
    {
        // Burn-based Microsoft bundles may wrap the Win32 result in an HRESULT.
        uint code = unchecked((uint)exitCode);
        if ((code & 0xffff0000u) == 0x80070000u) code &= 0xffffu;
        return code switch
        {
            0 => "ok", 3010 or 1641 => "restart", 1602 or 1223 => "cancel", 1618 => "busy", _ => "error"
        };
    }

    public static bool OwnsExecutable(string installationDirectory, string executable)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installationDirectory));
        string name = Path.GetFileName(executable);
        return Path.GetFullPath(executable).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            (name.Equals("Jinnangdai.exe", StringComparison.OrdinalIgnoreCase) || name.Equals("Jinnangdai.Client.exe", StringComparison.OrdinalIgnoreCase));
    }
}
