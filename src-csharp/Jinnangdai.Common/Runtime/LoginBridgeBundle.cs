using System.Text;
using System.Text.Json;

namespace Jinnangdai.Common.Runtime;

// Channel files share the original closure and transport. Assembly introduces
// no extra runtime, process, eval or download dependency.
public static class LoginBridgeBundle
{
    public static string Assemble(string sourceDirectory)
    {
        string root = Path.GetFullPath(sourceDirectory) + Path.DirectorySeparatorChar;
        var files = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(root, "bundle.json")))
            ?? throw new InvalidDataException("登录桥模块清单为空。");
        if (files.Length is < 8 or > 32 || files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length)
            throw new InvalidDataException("登录桥模块清单无效。");
        var text = new StringBuilder();
        foreach (string file in files)
        {
            string path = Path.GetFullPath(Path.Combine(root, file));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path) != ".js")
                throw new InvalidDataException("登录桥模块路径无效。");
            text.Append(File.ReadAllText(path));
        }
        return text.ToString();
    }

    public static void Write(string sourceDirectory, string output)
    {
        string content = Assemble(sourceDirectory);
        if (!File.Exists(output) || File.ReadAllText(output) != content)
            File.WriteAllText(output, content, new UTF8Encoding(false));
    }
}
