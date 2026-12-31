using System;
using System.IO;
using System.Text;
using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

public class EncryptionHelperTests
{
    [Fact]
    public void TestEncryptDecryptBytesRoundtrip()
    {
        byte[] original = Encoding.UTF8.GetBytes("锦囊妙计 C# + WinUI 3 核心加密载荷测试！");
        byte[] key = EncryptionHelper.DeriveKey("test-secret-key-1234");

        byte[] encrypted = EncryptionHelper.Encrypt(original, key);
        Assert.NotNull(encrypted);
        Assert.True(encrypted.Length > original.Length);

        byte[] decrypted = EncryptionHelper.Decrypt(encrypted, key);
        Assert.Equal(original, decrypted);
    }

    [Fact]
    public void TestEncryptDecryptStringRoundtrip()
    {
        string original = "Zephyr 26.0.21 - 一将成名三国杀微端";
        string encryptedBase64 = EncryptionHelper.EncryptString(original);
        Assert.DoesNotContain("Zephyr", encryptedBase64, StringComparison.Ordinal);

        string decrypted = EncryptionHelper.DecryptString(encryptedBase64);
        Assert.Equal(original, decrypted);
    }

    [Fact]
    public void TestTamperedPayloadFails()
    {
        byte[] original = Encoding.UTF8.GetBytes("secret payload");
        byte[] encrypted = EncryptionHelper.Encrypt(original);

        // 篡改密文最后一个字节
        encrypted[^1] ^= 0xFF;

        Assert.ThrowsAny<Exception>(() => EncryptionHelper.Decrypt(encrypted));
    }

    [Fact]
    public void TestLocaleArchiveHelperPackAndExtract()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "jnd_test_locale_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string zhDir = Path.Combine(tempDir, "zh-CN");
            Directory.CreateDirectory(zhDir);
            File.WriteAllText(Path.Combine(zhDir, "Microsoft.ui.xaml.dll.mui"), "fake-mui-content-chinese");

            string enDir = Path.Combine(tempDir, "en-US");
            Directory.CreateDirectory(enDir);
            File.WriteAllText(Path.Combine(enDir, "Microsoft.ui.xaml.dll.mui"), "fake-mui-content-english");

            string datPath = Path.Combine(tempDir, "languages.dat");
            int count = LocaleArchiveHelper.PackAndEncryptLocales(tempDir, datPath, removeSourceDirs: true);

            Assert.Equal(2, count);
            Assert.True(File.Exists(datPath));
            Assert.False(Directory.Exists(zhDir));
            Assert.False(Directory.Exists(enDir));

            // 测试按需解密提取 zh-CN
            LocaleArchiveHelper.EnsureCurrentLocale(tempDir);
            Assert.True(Directory.Exists(zhDir));
            Assert.True(File.Exists(Path.Combine(zhDir, "Microsoft.ui.xaml.dll.mui")));
            Assert.Equal("fake-mui-content-chinese", File.ReadAllText(Path.Combine(zhDir, "Microsoft.ui.xaml.dll.mui")));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void TestPayloadArchiveHelperPackAndDecrypt()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "jnd_test_payload_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            File.WriteAllText(Path.Combine(tempDir, "jinnangdai.runtime.js"), "window.runtimeReady = true;");
            File.WriteAllText(Path.Combine(tempDir, "unified-login.user.js"), "window.loginReady = true;");
            File.WriteAllText(Path.Combine(tempDir, "daxiaochao.user.js"), "window.smallReady = true;");
            string datPath = Path.Combine(tempDir, "payload.dat");

            int count = PayloadArchiveHelper.PackAndEncryptPayload(tempDir, datPath);
            var payload = PayloadArchiveHelper.DecryptAndLoadPayload(datPath);

            Assert.Equal(3, count);
            Assert.Equal("window.runtimeReady = true;", payload["jinnangdai.runtime.js"]);
            Assert.Equal("window.loginReady = true;", payload["unified-login.user.js"]);
            Assert.Equal("window.smallReady = true;", payload["daxiaochao.user.js"]);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
}
