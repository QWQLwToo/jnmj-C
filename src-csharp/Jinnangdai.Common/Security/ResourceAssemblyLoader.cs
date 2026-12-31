namespace Jinnangdai.Common.Security;

public static class ResourceAssemblyLoader
{
    public static byte[] ReadEncrypted(string appDirectory, string name)
    {
        string path = Path.Combine(appDirectory, "Jinnangdai.Resources.dll");
        if (!File.Exists(path)) throw new InvalidDataException("资源组件 Jinnangdai.Resources.dll 缺失，请修复安装。");
        return RuntimeResourceArchive.ReadEmbeddedResource(path, "Jinnangdai.Resources." + name);
    }
    public static byte[] ReadCore(string appDirectory) => EncryptionHelper.Decrypt(ReadEncrypted(appDirectory, "Core"), EncryptionHelper.DeriveKey());
}
