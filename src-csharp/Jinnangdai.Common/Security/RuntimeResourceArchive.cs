using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

#if JND_NATIVE_LAUNCHER
namespace Jinnangdai.Launcher.Security;
#else
namespace Jinnangdai.Common.Security;
#endif

// PRI/XBF are native compiled resources. Their authenticated archive is shipped
// in a real assembly; only the per-user runtime cache contains expanded files.
public static class RuntimeResourceArchive
{
    public const string ResourceName = "Jinnangdai.Resources.Runtime";
    public static bool IsNativeResource(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".pri" or ".xbf" or ".winmd" or ".mui") return true;
        string[] parts = path.Replace('\\', '/').Split('/');
        return parts.Length > 1 && extension == ".dll" &&
            parts[0] is not ("bin" or "obj" or "src") &&
            System.Text.RegularExpressions.Regex.IsMatch(parts[0], "^[a-z]{2,3}(-[a-zA-Z0-9]{2,8})*$");
    }

    private static void ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':') ||
            path.Replace('\\', '/').Split('/').Any(p => p is ".." or "." or ""))
            throw new InvalidDataException("资源包路径无效。");
    }

    public static void Pack(string directory, string output, bool removeSource = false)
    {
        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => IsNativeResource(Path.GetRelativePath(directory, path))).Order().ToArray();
        if (files.Length == 0) throw new InvalidDataException("没有可封装的原生资源。");
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, true))
        {
            writer.Write(1);
            writer.Write(files.Length);
            foreach (string file in files)
            {
                string path = Path.GetRelativePath(directory, file).Replace('\\', '/');
                ValidatePath(path);
                byte[] content = File.ReadAllBytes(file);
                writer.Write(path);
                writer.Write(content.Length);
                writer.Write(SHA256.HashData(content));
                writer.Write(content);
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        byte[] plaintext = buffer.ToArray();
        try { File.WriteAllBytes(output, EncryptionHelper.Encrypt(plaintext)); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
        if (removeSource)
        {
            foreach (string file in files) File.Delete(file);
            foreach (string folder in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
    }

    // PE metadata works in the native AOT launcher without loading CLR assemblies.
    public static byte[] ReadFromAssembly(string path) => ReadEmbeddedResource(path, ResourceName);

    public static byte[] ReadEmbeddedResource(string path, string name)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            if (!metadata.IsAssembly || metadata.GetString(metadata.GetAssemblyDefinition().Name) != "Jinnangdai.Resources")
                throw new InvalidDataException("资源 DLL 程序集无效。");
            foreach (var handle in metadata.ManifestResources)
            {
                var resource = metadata.GetManifestResource(handle);
                if (metadata.GetString(resource.Name) != name || !resource.Implementation.IsNil) continue;
                var directory = pe.PEHeaders.CorHeader!.ResourcesDirectory;
                int index = pe.PEHeaders.GetContainingSectionIndex(directory.RelativeVirtualAddress);
                if (index < 0) break;
                var section = pe.PEHeaders.SectionHeaders[index];
                long offset = (long)directory.RelativeVirtualAddress - section.VirtualAddress;
                long capacity = Math.Min(directory.Size, section.SizeOfRawData - offset);
                if (resource.Offset < 0 || resource.Offset > capacity - sizeof(int)) break;
                stream.Position = checked(section.PointerToRawData + offset + resource.Offset);
                using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
                int length = reader.ReadInt32();
                if (length < 1 || length > 80 * 1024 * 1024 ||
                    length > capacity - resource.Offset - sizeof(int) || length > stream.Length - stream.Position) break;
                byte[] data = new byte[length];
                stream.ReadExactly(data);
                return data;
            }
        }
        catch (Exception ex) { throw new InvalidDataException("资源 DLL 无法读取，请修复安装。", ex); }
        throw new InvalidDataException("资源 DLL 内容缺失，请修复安装。");
    }

    public static void Extract(byte[] encrypted, string directory)
    {
        byte[] plaintext;
        try { plaintext = EncryptionHelper.Decrypt(encrypted); }
        catch (Exception ex) { throw new InvalidDataException("原生资源校验失败，请修复安装。", ex); }
        try
        {
            using var stream = new MemoryStream(plaintext);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (reader.ReadInt32() != 1) throw new InvalidDataException("不支持的资源包。");
            int count = reader.ReadInt32();
            if (count is < 1 or > 4096) throw new InvalidDataException("资源包数量无效。");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                string relative = reader.ReadString();
                ValidatePath(relative);
                if (!IsNativeResource(relative) || !paths.Add(relative)) throw new InvalidDataException("资源包包含无效文件。");
                int length = reader.ReadInt32();
                byte[] expected = reader.ReadBytes(32);
                if (length is < 1 or > 64 * 1024 * 1024 || length > stream.Length - stream.Position) throw new InvalidDataException("资源包长度无效。");
                byte[] content = reader.ReadBytes(length);
                if (!SHA256.HashData(content).AsSpan().SequenceEqual(expected)) throw new InvalidDataException("资源文件校验失败。");
                string target = Path.Combine(directory, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, content);
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("资源包存在多余数据。");
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }
}
