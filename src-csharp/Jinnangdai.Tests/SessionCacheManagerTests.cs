using Jinnangdai.Common.Runtime;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class SessionCacheManagerTests
{
    [Fact]
    public void QuotasRejectWritesWithoutOverwritingExistingMeasurements()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-cache-quota-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var caches = new List<SessionCacheManager>();
        try
        {
            var first = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
            caches.Add(first);
            Assert.True(first.WriteLayoutMeasurement("main", 1000, 800, 96));
            string original = File.ReadAllText(Path.Combine(first.RootPath, "layout-main.json"));
            string padding = Path.Combine(first.RootPath, "layout-terminal.json");
            using (var file = File.Create(padding)) file.SetLength(first.CapacityBytes);
            Assert.False(first.WriteLayoutMeasurement("main", 1200, 900, 96));
            Assert.Equal(original, File.ReadAllText(Path.Combine(first.RootPath, "layout-main.json")));
            File.Delete(padding);
            for (int i = 0; i < 4; i++)
            {
                var cache = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
                caches.Add(cache);
                using var file = File.Create(Path.Combine(cache.RootPath, "layout-terminal.json"));
                file.SetLength(cache.CapacityBytes);
            }
            Assert.False(first.WriteLayoutMeasurement("settings", 1120, 760, 96));
            Assert.False(File.Exists(Path.Combine(first.RootPath, "layout-settings.json")));
        }
        finally
        {
            foreach (var cache in caches) cache.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void OrphanCleanupChecksProcessCreationAndPreservesUnknownMaterial()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-cache-orphans-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var live = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
            string parent = Path.GetDirectoryName(live.RootPath)!;
            string MakeOrphan(bool unknown)
            {
                var lease = JsonNode.Parse(File.ReadAllText(Path.Combine(live.RootPath, "lease.json")))!;
                string id = Guid.NewGuid().ToString("N");
                // Reused PID: the current process exists, but this creation time
                // cannot be its identity. A PID-only check would leak the orphan.
                lease["CreationTicks"] = 1L;
                lease["SessionId"] = id;
                string path = Path.Combine(parent, $"{Environment.ProcessId}-1-{id}");
                new DirectoryInfo(path).Create(new DirectoryInfo(live.RootPath).GetAccessControl());
                File.WriteAllText(Path.Combine(path, "lease.json"), lease.ToJsonString());
                File.WriteAllText(Path.Combine(path, unknown ? "user-notes.txt" : "layout-main.json"), "keep-if-unknown");
                return path;
            }
            string orphan = MakeOrphan(false), unknown = MakeOrphan(true);
            using var next = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
            Assert.False(Directory.Exists(orphan));
            Assert.True(Directory.Exists(live.RootPath));
            Assert.Equal("keep-if-unknown", File.ReadAllText(Path.Combine(unknown, "user-notes.txt")));
            string foreignFile = Path.Combine(next.RootPath, "user-notes.txt");
            File.WriteAllText(foreignFile, "must survive normal disposal");
            Assert.False(next.WriteLayoutMeasurement("main", 1000, 800, 96));
            next.Dispose();
            Assert.Equal("must survive normal disposal", File.ReadAllText(foreignFile));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void BlockedInstallCacheFallsBackAcrossDrivesAndCleansOnlyOwnedData()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-cache-fallback-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string blocker = Path.Combine(root, ".tmp");
        File.WriteAllText(blocker, "user material must survive");
        string? session = null;
        try
        {
            using (var cache = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N")))
            {
                session = cache.RootPath;
                Assert.True(cache.UsingFallback);
                Assert.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "jinnangdai-micro", "cache-fallback"), cache.RootPath, StringComparison.OrdinalIgnoreCase);
                Assert.True(cache.WriteLayoutMeasurement("main", 1000, 800, 144));
                var security = new DirectoryInfo(cache.RootPath).GetAccessControl();
                using var identity = WindowsIdentity.GetCurrent();
                Assert.Equal(identity.User, security.GetOwner(typeof(SecurityIdentifier)));
                Assert.True(security.AreAccessRulesProtected);
            }
            Assert.False(Directory.Exists(session));
            Assert.Equal("user material must survive", File.ReadAllText(blocker));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void DriveRootPathValidationDoesNotBecomeDriveRelative()
    {
        var check = typeof(SessionCacheManager).GetMethod("EnsureNoReparsePoints",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        check.Invoke(null, [Path.GetPathRoot(local)!, local]);
        var error = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
            check.Invoke(null, [Path.Combine(local, "approved"), Path.Combine(local, "outside")]));
        Assert.IsType<IOException>(error.InnerException);
    }

    [Fact]
    public void HiddenInstallCacheIsIsolatedPerSessionAndLastExitRemovesOnlyItsOwnTree()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-cache-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string untouched = Path.Combine(root, "user-data.txt");
            File.WriteAllText(untouched, "keep");
            var first = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
            var second = SessionCacheManager.Initialize(root, Guid.NewGuid().ToString("N"));
            Assert.False(first.UsingFallback);
            Assert.False(second.UsingFallback);
            Assert.True((File.GetAttributes(Path.Combine(root, ".tmp")) & FileAttributes.Hidden) != 0);
            Assert.True(first.WriteLayoutMeasurement("main", 1280, 800, 144));
            Assert.True(second.WriteLayoutMeasurement("settings", 1120, 760, 96));
            string secondPath = second.RootPath;

            first.Dispose();
            Assert.False(Directory.Exists(first.RootPath));
            Assert.True(Directory.Exists(secondPath));
            Assert.Equal("keep", File.ReadAllText(untouched));

            second.Dispose();
            Assert.False(Directory.Exists(secondPath));
            Assert.False(Directory.Exists(Path.Combine(root, ".tmp")));
            Assert.Equal("keep", File.ReadAllText(untouched));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { } }
    }
}
