#if JND_NATIVE_LAUNCHER
namespace Jinnangdai.Launcher.Runtime;
#else
namespace Jinnangdai.Common.Runtime;
#endif

public static class TrialDataPolicy
{
    public static string ResolveRoot(string flavor, string? requestedRoot, bool diagnostic)
    {
        if (flavor is not ("A" or "B")) throw new InvalidDataException("试用版标记无效。");
        string leaf = "jinnangdai-v104-trial-" + flavor;
        string root = string.IsNullOrWhiteSpace(requestedRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), leaf)
            : Path.GetFullPath(requestedRoot);
        string[] protectedRoots =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "jinnangdai-micro"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jinnangdai_vault")
        ];
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        foreach (string protectedRoot in protectedRoots)
        {
            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(protectedRoot));
            if (root.Equals(path, StringComparison.OrdinalIgnoreCase) || root.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("试用版不能使用正式版的数据目录。");
        }
        if (diagnostic)
        {
            if (!File.Exists(Path.Combine(root, ".diagnostic-sandbox"))) throw new InvalidDataException("隔离启动目录缺少测试标记。");
            return root;
        }
        return Path.GetFileName(root).Equals(leaf, StringComparison.OrdinalIgnoreCase) ? root : Path.Combine(root, leaf);
    }
}
