using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class ChannelSecureStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-channel-vault-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    [Theory]
    [InlineData("unified.steam.pending.v1")]
    [InlineData("wegame.qq.handoff.v1")]
    public void LegacyPendingAndHandoffMigrateEncryptBothCopiesAndDeleteWithoutBackupResurrection(string key)
    {
        string folder = Path.Combine(_root, "slot-1"); Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "unified-login.json");
        var checkpoint = new { expires = DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds(), token = "fixture-private-token", cookies = "fixture-private-cookie" };
        File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, object> { [key] = checkpoint, ["ordinary"] = 42 }));
        var storage = new GmStorageHost(_root);
        var restored = Assert.IsType<JsonElement>(storage.GetValue(1, "unified-login", key, null));
        Assert.Equal("fixture-private-token", restored.GetProperty("token").GetString());
        foreach (string copy in new[] { file, file + ".bak" }) Assert.DoesNotContain("fixture-private", File.ReadAllText(copy));
        storage.DeleteValue(1, "unified-login", key);
        foreach (string copy in new[] { file, file + ".bak" }) Assert.DoesNotContain(key, File.ReadAllText(copy));
        File.Delete(file);
        Assert.Null(new GmStorageHost(_root).GetValue(1, "unified-login", key, null));
    }

    [Fact]
    public void ExpiredCheckpointsArePurgedButLongTermSessionAndPluginDataStay()
    {
        var storage = new GmStorageHost(_root);
        storage.SetValue(1, "unified-login", "ordinary", 42);
        storage.SetValue(1, "unified-login", "wegame.qq.session.v1", new { provider = "qq", token = "fixture-session" });
        storage.SetValue(1, "unified-login", "unified.steam.pending.v1", new { expires = 1L, token = "fixture-pending" });
        Assert.Null(storage.GetValue(1, "unified-login", "unified.steam.pending.v1", null));
        Assert.NotNull(storage.GetValue(1, "unified-login", "wegame.qq.session.v1", null));
        Assert.Equal(42, storage.GetValue(1, "unified-login", "ordinary", null));
        string file = Path.Combine(_root, "slot-1", "unified-login.json");
        foreach (string copy in new[] { file, file + ".bak" }) Assert.DoesNotContain("unified.steam.pending.v1", File.ReadAllText(copy));
        storage.SetValue(2, "ordinary-plugin", "wegame.qq.session.v1", "plugin-value");
        Assert.Equal("plugin-value", new GmStorageHost(_root).GetValue(2, "ordinary-plugin", "wegame.qq.session.v1", null)?.ToString());
    }

    [Fact]
    public void AlreadyEncryptedPrimaryAlsoUpgradesPlaintextBackup()
    {
        var storage = new GmStorageHost(_root);
        storage.SetValue(1, "unified-login", "unified.steam.pending.v1", new { expires = DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds(), token = "fixture-secret" });
        string file = Path.Combine(_root, "slot-1", "unified-login.json");
        File.WriteAllText(file + ".bak", "{\"unified.steam.pending.v1\":{\"expires\":9999999999999,\"token\":\"fixture-secret\"}}");
        Assert.NotNull(new GmStorageHost(_root).GetValue(1, "unified-login", "unified.steam.pending.v1", null));
        Assert.DoesNotContain("fixture-secret", File.ReadAllText(file + ".bak"));
    }

    [Fact]
    public void UnreadableProtectedCheckpointIsRetainedWithoutUsingPlaintextFallback()
    {
        string folder = Path.Combine(_root, "slot-1"); Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "unified-login.json");
        File.WriteAllText(file, "{\"unified.steam.pending.v1\":{\"$jndDpapi\":\"not-ciphertext\"}}");
        var storage = new GmStorageHost(_root);
        Assert.Null(storage.GetValue(1, "unified-login", "unified.steam.pending.v1", null));
        Assert.Contains("原密文已保留", storage.LastPersistenceError);
        Assert.Contains("not-ciphertext", File.ReadAllText(file));
    }

    [Fact]
    public void MalformedExpiryCheckpointIsPreservedForRecovery()
    {
        var storage = new GmStorageHost(_root);
        storage.SetValue(1, "unified-login", "unified.steam.pending.v1", new { expires = "corrupt-but-recoverable", token = "fixture-token" });
        var restored = Assert.IsType<JsonElement>(storage.GetValue(1, "unified-login", "unified.steam.pending.v1", null));
        Assert.Equal("corrupt-but-recoverable", restored.GetProperty("expires").GetString());
        Assert.Equal("fixture-token", restored.GetProperty("token").GetString());
    }

    [Fact]
    public void ValidPrimaryCanReplaceMalformedBackupWithoutLosingProtectedData()
    {
        var storage = new GmStorageHost(_root);
        storage.SetValue(1, "unified-login", "unified.steam.pending.v1", new { expires = DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds(), token = "fixture-token" });
        string backup = Path.Combine(_root, "slot-1", "unified-login.json.bak");
        File.WriteAllText(backup, "{broken backup");
        var restored = Assert.IsType<JsonElement>(new GmStorageHost(_root).GetValue(1, "unified-login", "unified.steam.pending.v1", null));
        Assert.Equal("fixture-token", restored.GetProperty("token").GetString());
        Assert.DoesNotContain("fixture-token", File.ReadAllText(backup));
    }
}
