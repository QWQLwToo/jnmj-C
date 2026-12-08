using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Jinnangdai.Common.Installation;

// 安装和覆盖更新共用：在复制之前拒绝工程文件与用户数据，不删除已有文件。
internal static class InstallPayloadPolicy
{
    internal static readonly HashSet<string> ForbiddenDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".vscode", ".idea", "src", "src-csharp", "node_modules", "test",
        "obj", "bin", "tests", "TestResults", ".heroui-docs", ".jinnangdai_vault",
        "jinnangdai-micro", "UserData", "WebView2", "EBWebView"
    };
    internal static readonly HashSet<string> ForbiddenExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".pdb", ".ilk", ".exp", ".lib", ".map", ".log", ".cs", ".csx", ".xaml", ".csproj", ".vbproj", ".fsproj", ".sln", ".slnx", ".props", ".targets", ".js", ".ts", ".tsx", ".jsx", ".mjs", ".py", ".ps1", ".bat", ".cmd", ".yml", ".yaml", ".user", ".suo" };
    internal static readonly HashSet<string> ForbiddenNames = new(StringComparer.OrdinalIgnoreCase)
    { "AGENTS.md", "README.md", "CONTRIBUTING.md", ".editorconfig", "Directory.Build.props", "Directory.Build.targets", "global.json", "nuget.config", "package.json", "tsconfig.json", "credentials.json", "settings.json", "plugin-index.json" };

    internal static bool IsForbidden(string relativePath, bool isDirectory = false)
    {
        var parts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (Path.IsPathRooted(relativePath) || parts.Any(p => p is "." or ".." || ForbiddenDirectories.Contains(p))) return true;
        if (parts.FirstOrDefault()?.Equals("UI", StringComparison.OrdinalIgnoreCase) == true) return true;
        string name = parts.LastOrDefault() ?? "";
        return (!isDirectory && ForbiddenExtensions.Contains(Path.GetExtension(name)) &&
                !name.Equals("crash.log", StringComparison.OrdinalIgnoreCase)) || ForbiddenNames.Contains(name) ||
            name.StartsWith("vault_credentials.db", StringComparison.OrdinalIgnoreCase);
    }

    internal static void ValidateDirectory(string directory)
    {
        string root = Path.GetFullPath(directory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("安装文件目录不存在。");
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("安装文件目录不能是链接或重解析点。");
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                string relative = Path.GetRelativePath(root, path);
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0 || IsForbidden(relative, (attributes & FileAttributes.Directory) != 0))
                    throw new InvalidDataException("安装包包含工程文件、用户数据或不安全链接，已停止安装：" + relative);
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(path);
            }
        }
        if (!File.Exists(Path.Combine(root, "Jinnangdai.exe")) || !File.Exists(Path.Combine(root, "Jinnangdai.Client.exe")))
            throw new InvalidDataException("安装包根目录缺少锦囊妙计主程序。");
    }

    internal static void ValidateSeparateDirectories(string source, string target)
    {
        string a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        string b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        static bool Contains(string parent, string child)
        {
            string relative = Path.GetRelativePath(parent, child);
            return relative == "." || (!Path.IsPathRooted(relative) && relative != ".." &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        }
        if (Contains(a, b) || Contains(b, a) ||
            b.Equals(Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("安装目录不能是磁盘根目录，也不能与安装文件目录重叠。");
    }
}
