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
    [Fact]
    public void StagedFailuresPreserveLastActivatedPayloadAcrossStoreInstances()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-activation-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RuntimePayloadStore(dir);
            var good = Record("10.0.0", "// usable");
            var pending = Record("11.0.0", "// never activated");
            var failed = Record("12.0.0", "// init throws");
            store.Commit(good);
            store.Commit(pending, stage: true);
            store.Commit(failed, stage: true);
            var worker = new RuntimePayloadStore(dir);
            Assert.False(worker.Confirm(pending.GetProperty("sha256").GetString()!, "11.0.0", true));
            Assert.True(worker.Confirm(failed.GetProperty("sha256").GetString()!, "12.0.0", false));
            Assert.Equal("10.0.0", store.Load()!.Value.GetProperty("version").GetString());
            Assert.Equal("10.0.0", new RuntimePayloadStore(dir).Load()!.Value.GetProperty("version").GetString());
            var repaired = Record("12.0.0", "// fixed content under same upstream version");
            store.Commit(repaired, stage: true);
            Assert.True(new RuntimePayloadStore(dir).Confirm(repaired.GetProperty("sha256").GetString()!, "12.0.0", true));
            var next = Record("13.0.0", "// fails next");
            store.Commit(next, stage: true);
            Assert.True(worker.Confirm(next.GetProperty("sha256").GetString()!, "13.0.0", false));
            Assert.Equal("12.0.0", store.Load()!.Value.GetProperty("version").GetString());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static JsonElement Record(string version, string code, bool valid = true) => JsonSerializer.SerializeToElement(new
    {
        schema = 1, version, code, bytes = Encoding.UTF8.GetByteCount(code),
        sha256 = valid ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant() : new string('0', 64)
    });

    [Fact]
    public void InvalidActivationReceiptDoesNotCrashVerifiedCacheSelection()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-receipt-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RuntimePayloadStore(dir);
            store.Commit(Record("10.0.0", "// verified"));
            File.WriteAllText(Path.Combine(dir, "activation.json"), "{\"Phase\":\"pending\"}");
            Assert.Equal("10.0.0", store.Load()!.Value.GetProperty("version").GetString());
            Assert.Throws<IOException>(() => store.Commit(Record("11.0.0", "// next"), stage: true));
            Assert.Contains("pending", File.ReadAllText(Path.Combine(dir, "activation.json")));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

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

    [Fact]
    public void RuntimeStoreFingerprintTracksOnlyItsTwoRecords()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-runtime-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RuntimePayloadStore(dir);
            store.Commit(Record("1.7.3", "// cached"));
            Assert.Equal("1.7.3", store.Load()!.Value.GetProperty("version").GetString());
            File.WriteAllText(Path.Combine(dir, "unrelated.tmp"), "ignored");
            Assert.Equal("1.7.3", store.Load()!.Value.GetProperty("version").GetString());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void DefaultStoreMovesVerifiedLegacyCacheUnderTemporaryData()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-runtime-migration-" + Guid.NewGuid().ToString("N"));
        string legacy = Path.Combine(root, "runtime-cache");
        try
        {
            Directory.CreateDirectory(legacy);
            File.WriteAllText(Path.Combine(legacy, "current.json"), Record("1.7.3", "// verified").GetRawText());
            var store = new RuntimePayloadStore(Path.Combine(root, ".tmp", "runtime-cache"), legacy);
            Assert.Equal("1.7.3", store.Load()!.Value.GetProperty("version").GetString());
            Assert.True(File.Exists(Path.Combine(root, ".tmp", "runtime-cache", "current.json")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData("1.0.5", "2.0.0")]
    [InlineData("1.2.0", "2.0.0")]
    public void ReloadAcceptsVerifiedCacheDespiteHigherShellRecommendation(string minimumShell, string selectedVersion)
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-runtime-minimum-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RuntimePayloadStore(directory);
            store.Commit(Record("1.9.0", "// previous"));
            var record = JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, object>>(Record("2.0.0", "// next").GetRawText())!;
            record["minimum"] = new { shell = minimumShell };
            store.Commit(JsonSerializer.SerializeToElement(record));
            Assert.Equal(selectedVersion, new RuntimePayloadStore(directory).Load()!.Value.GetProperty("version").GetString());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void FourPartRuntimeAndShellVersionsCompareRevisionNumerically()
    {
        Assert.True(RuntimePayloadStore.IsNewer("1.0.5.1", "1.0.5"));
        Assert.False(RuntimePayloadStore.IsNewer("1.0.5", "1.0.5.1"));
        Assert.True(RuntimePayloadStore.IsNewer("1.0.5.10", "1.0.5.2"));
    }
}
