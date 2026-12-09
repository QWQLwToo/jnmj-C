using Jinnangdai.Common.Runtime;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class SessionCacheManagerTests
{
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
