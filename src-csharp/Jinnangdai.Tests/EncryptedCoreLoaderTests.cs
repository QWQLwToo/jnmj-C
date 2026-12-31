using System;
using System.IO;
using System.Reflection;
using Jinnangdai.Common;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

public class EncryptedCoreLoaderTests
{
    [Fact]
    public void TestEncryptedBinaryCoreLoadAndBootstrap()
    {
        string binPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Jinnangdai.Core.bin");
        string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Jinnangdai.Core.dll");

        // 每次测试时从最新的 Core.dll 动态加密生成测试 .bin，确保与最新加解密引擎算法对齐
        if (File.Exists(dllPath))
        {
            byte[] plainBytes = File.ReadAllBytes(dllPath);
            byte[] key = EncryptionHelper.DeriveKey();
            byte[] encrypted = EncryptionHelper.Encrypt(plainBytes, key);
            File.WriteAllBytes(binPath, encrypted);
        }
        else
        {
            Assert.True(File.Exists(binPath), "测试环境中既无 Core.dll 也无 Core.bin");
        }

        // 1. 读取加密的二进制文件
        byte[] payload = File.ReadAllBytes(binPath);
        Assert.True(payload.Length > 1000);

        // 2. 内存解密
        byte[] decryptedKey = EncryptionHelper.DeriveKey();
        byte[] rawAssemblyBytes = EncryptionHelper.Decrypt(payload, decryptedKey);
        Assert.NotNull(rawAssemblyBytes);

        // 3. 动态从内存字节流载入 Assembly
        Assembly loadedAssembly = Assembly.Load(rawAssemblyBytes);
        Assert.NotNull(loadedAssembly);

        // 4. 定位并反射实例化 CoreApp
        Type? coreType = loadedAssembly.GetType("Jinnangdai.Core.CoreApp");
        Assert.NotNull(coreType);

        var coreInstance = Activator.CreateInstance(coreType) as ICoreApp;
        Assert.NotNull(coreInstance);
        Assert.Equal(ClientVersionInfo.DisplayVersion, coreInstance.Version);
        Assert.Equal("Zephyr", coreInstance.Codename);

        // 5. 调用初始化
        coreInstance.Initialize(AppDomain.CurrentDomain.BaseDirectory, Array.Empty<string>());

        // 6. 验证各个子服务已初始化就绪
        dynamic app = coreInstance;
        Assert.NotNull(app.Credentials);
        Assert.NotNull(app.Plugins);
        Assert.NotNull(app.GmRequests);
        Assert.NotNull(app.GmStorage);
        Assert.NotNull(app.SharedAssets);
        Assert.NotNull(app.Settings);
        Assert.NotNull(app.Injector);
    }
}
