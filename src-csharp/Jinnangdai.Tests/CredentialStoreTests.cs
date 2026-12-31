using System;
using System.IO;
using Jinnangdai.Core.Security;
using Xunit;

namespace Jinnangdai.Tests;

public class CredentialStoreTests
{
    [Fact]
    public void PersistenceFailureKeepsCredentialInMemoryAndCanRetry()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-vault-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "blocked");
        try
        {
            var store = new CredentialStore(Path.Combine(path, "vault.json"));
            Assert.False(store.Set("4399", "test", "secret"));
            Assert.NotNull(store.LastPersistenceError);
            Assert.Equal("secret", store.Get("4399")?.Password);
            File.Delete(path);
            Assert.True(store.Set("4399", "test", "secret"));
            Assert.Null(store.LastPersistenceError);
            Assert.Equal("secret", new CredentialStore(Path.Combine(path, "vault.json")).Get("4399")?.Password);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path); }
    }

    [Fact]
    public void TestCredentialStoreOperations()
    {
        string tmpFile = Path.Combine(Path.GetTempPath(), $"cred_test_{Guid.NewGuid():N}.json");
        try
        {
            var store = new CredentialStore(tmpFile);
            Assert.Empty(store.List("guanfu"));

            Assert.Equal("new", store.Compare("guanfu", "user1", "pass1"));
            Assert.True(store.Set("guanfu", "user1", "pass1", "大都督", "uid1001"));

            Assert.Null(store.Compare("guanfu", "user1", "pass1"));
            Assert.Equal("changed", store.Compare("guanfu", "user1", "new_pass"));

            // 存储第二个账号
            store.Set("guanfu", "user2", "pass2", "谋诸葛", "uid1002");
            var list = store.List("guanfu");
            Assert.Equal(2, list.Count);
            Assert.Equal("user2", list[0].Account); // 最近保存的排前

            // 验证磁盘上不出现明文密码
            string diskContent = File.ReadAllText(tmpFile);
            Assert.DoesNotContain("pass1", diskContent);
            Assert.DoesNotContain("pass2", diskContent);

            // 重新载入
            var reloaded = new CredentialStore(tmpFile);
            var item = reloaded.Get("guanfu");
            Assert.NotNull(item);
            Assert.Equal("user2", item.Account);
            Assert.Equal("pass2", item.Password);

            // 删除
            Assert.True(reloaded.Remove("guanfu", "user2"));
            Assert.Single(reloaded.List("guanfu"));
        }
        finally
        {
            if (File.Exists(tmpFile)) File.Delete(tmpFile);
        }
    }

    [Fact]
    public void TestDefaultVaultDirectoryIsHidden()
    {
        var store = new CredentialStore();
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string hiddenDir = Path.Combine(userProfile, ".jinnangdai_vault");

        Assert.True(Directory.Exists(hiddenDir));
        var di = new DirectoryInfo(hiddenDir);
        Assert.True((di.Attributes & FileAttributes.Hidden) != 0, "用户目录下的凭据箱文件夹必须带有隐藏属性 (Hidden)");
    }
}
