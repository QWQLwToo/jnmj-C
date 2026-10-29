using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class RuntimePayloadStoreTests
{
    private static JsonElement Record(string version, string code, bool valid = true) => JsonSerializer.SerializeToElement(new
    {
        schema = 1, version, code, bytes = Encoding.UTF8.GetByteCount(code),
        sha256 = valid ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant() : new string('0', 64)
    });

    [Fact]
    public void VerifiedCacheSurvivesCorruptionAndRejectsBadUpdates()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-runtime-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RuntimePayloadStore(dir);
            store.Commit(Record("1.7.2", "// first"));
            store.Commit(Record("1.7.3", "// next"));
            Assert.Throws<InvalidDataException>(() => store.Commit(Record("1.7.4", "// bad", false)));
            Assert.Equal("1.7.3", store.Load()!.Value.GetProperty("version").GetString());
            File.WriteAllText(Path.Combine(dir, "current.json"), "broken");
            Assert.Equal("1.7.2", store.Load()!.Value.GetProperty("version").GetString());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void WriteFailurePreservesExistingCache()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-runtime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new RuntimePayloadStore(dir);
            store.Commit(Record("1.7.2", "// good"));
            Directory.CreateDirectory(Path.Combine(dir, "last-known-good.json"));
            var error = Assert.ThrowsAny<Exception>(() => store.Commit(Record("1.7.3", "// next")));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Equal("1.7.2", store.Load()!.Value.GetProperty("version").GetString());
        }
        finally { Directory.Delete(dir, true); }
    }
}
