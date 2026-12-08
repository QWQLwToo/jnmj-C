using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

#if JND_NATIVE_LAUNCHER
namespace Jinnangdai.Launcher.Security;
#else
namespace Jinnangdai.Common.Security;
#endif

public static class RuntimeCachePreparer
{
    // WinUI/MRT native resource loading can fail before a managed exception is
    // delivered when the executable's resource path is too long. Keep the
    // runtime path bounded independently of long installation/diagnostic roots.
    public const int MaximumRuntimeDirectoryLength = 120;
    public static string GetCacheDirectory(string cacheRoot, string manifestId)
    {
        if (manifestId.Length != 64 || manifestId.Any(c => !Uri.IsHexDigit(c))) throw new ArgumentException("运行缓存指纹无效。", nameof(manifestId));
        string root = Path.GetFullPath(cacheRoot);
        string leaf = manifestId[..24];
        string target = Path.Combine(root, leaf);
        if (target.Length > MaximumRuntimeDirectoryLength)
        {
            string owner = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.TrimEnd('\\', '/').ToUpperInvariant())))[..16];
            target = Path.Combine(Path.GetTempPath(), "jnd-runtime", owner, leaf);
        }
        if (target.Length > MaximumRuntimeDirectoryLength)
            throw new IOException("用户运行缓存路径过长，请使用较短的 Windows 临时目录后重试。");
        return target;
    }
    public const string InstallDirectoryVariable = "JND_INSTALL_DIRECTORY";
    public static string InstallationDirectory => Environment.GetEnvironmentVariable(InstallDirectoryVariable) is { Length: > 0 } path
        && File.Exists(Path.Combine(path, "release-manifest.json")) ? Path.GetFullPath(path) : AppContext.BaseDirectory;

    public static bool RequiresRuntimeCache(string directory)
    {
        if (File.Exists(Path.Combine(directory, "release-manifest.json"))) return true;
        // A development output can run with loose PRI resources. An unfinished
        // encrypted release has neither and must not bounce launcher <-> client.
        if (File.Exists(Path.Combine(directory, "Jinnangdai.Client.pri"))) return false;
        throw new InvalidDataException("发布目录不完整：缺少 release-manifest.json 和原生 PRI 资源。请重新构建或重新解压完整便携包，不要启动构建失败留下的目录。");
    }

    public static string Prepare(string installationDirectory, string? cacheRoot = null)
    {
        string manifestPath = Path.Combine(installationDirectory, "release-manifest.json");
        if (new FileInfo(manifestPath).Length > 2 * 1024 * 1024) throw new InvalidDataException("发布清单过大，请修复安装。");
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        string id = Convert.ToHexString(SHA256.HashData(manifestBytes));
        cacheRoot ??= Environment.GetEnvironmentVariable("JND_DATA_ROOT") is { Length: > 0 } dataRoot
            ? Path.Combine(Path.GetFullPath(dataRoot), "local", "runtime")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "runtime");
        string target = GetCacheDirectory(cacheRoot, id);
        using var gate = new Mutex(false, "Local\\Jinnangdai.Runtime." + id);
        bool acquired;
        try { acquired = gate.WaitOne(TimeSpan.FromSeconds(30)); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) throw new IOException("另一窗口正在准备运行资源，请稍后重试。");
        try
        {
            using var manifest = JsonDocument.Parse(manifestBytes);
            var files = manifest.RootElement.GetProperty("Files");
            if (manifest.RootElement.GetProperty("Schema").GetInt32() != 1 || files.GetArrayLength() is < 6 or > 5000)
                throw new InvalidDataException("发布清单无效，请修复安装。");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files.EnumerateArray())
            {
                string relative = file.GetProperty("Path").GetString() ?? "";
                if (!ValidRelativePath(relative) || !paths.Add(relative))
                    throw new InvalidDataException("发布清单路径无效，请修复安装。");
                string source = Path.Combine(installationDirectory, relative);
                using (var input = File.OpenRead(source))
                {
                    if (input.Length != file.GetProperty("Bytes").GetInt64() ||
                        !Convert.ToHexString(SHA256.HashData(input)).Equals(file.GetProperty("Sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("安装文件校验失败，请修复安装：" + relative);
                }
            }
            if (!paths.Contains("Jinnangdai.Resources.dll")) throw new InvalidDataException("缺少资源 DLL，请修复安装。");
            // Validate the installed files even when a previous cache is usable.
            if (CacheValid(target, id)) return target;
            string ready = Path.Combine(target, ".ready");
            if (File.Exists(ready) && File.ReadAllText(ready) != id)
                throw new InvalidDataException("运行缓存指纹冲突，已停止覆盖，请导出诊断。");
            Directory.CreateDirectory(target);
            foreach (var file in files.EnumerateArray())
            {
                string relative = file.GetProperty("Path").GetString()!;
                string destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(Path.Combine(installationDirectory, relative), destination, true);
            }
            RuntimeResourceArchive.Extract(RuntimeResourceArchive.ReadFromAssembly(Path.Combine(target, "Jinnangdai.Resources.dll")), target);
            // Store hashes of expanded native resources too, so damaged caches rebuild.
            using var index = new MemoryStream();
            using (var writer = new BinaryWriter(index, Encoding.UTF8, true))
            {
                foreach (string path in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories)
                    .Where(p => !p.EndsWith(".ready", StringComparison.Ordinal) && !p.EndsWith(".index", StringComparison.Ordinal)))
                {
                    writer.Write(Path.GetRelativePath(target, path));
                    using var stream = File.OpenRead(path);
                    writer.Write(stream.Length);
                    writer.Write(SHA256.HashData(stream));
                }
            }
            File.WriteAllBytes(Path.Combine(target, ".index"), index.ToArray());
            File.WriteAllText(Path.Combine(target, ".ready"), id);
            return target;
        }
        finally { gate.ReleaseMutex(); }
    }

    private static bool ValidRelativePath(string path) => !string.IsNullOrWhiteSpace(path) &&
        !Path.IsPathRooted(path) && !path.Contains(':') &&
        !path.Replace('\\', '/').Split('/').Any(p => p is "" or "." or "..");

    private static bool CacheValid(string target, string id)
    {
        try
        {
            if (File.ReadAllText(Path.Combine(target, ".ready")) != id) return false;
            using var stream = File.OpenRead(Path.Combine(target, ".index"));
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            int count = 0;
            while (stream.Position < stream.Length)
            {
                string relative = reader.ReadString();
                if (!ValidRelativePath(relative)) return false;
                long length = reader.ReadInt64();
                byte[] hash = reader.ReadBytes(32);
                using var file = File.OpenRead(Path.Combine(target, relative));
                if (file.Length != length || !SHA256.HashData(file).AsSpan().SequenceEqual(hash)) return false;
                count++;
            }
            return count >= 10;
        }
        catch { return false; }
    }
}
