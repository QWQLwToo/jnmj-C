using Jinnangdai.Common.Runtime;
using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class UserCacheMaintenanceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-cache-maintenance-" + Guid.NewGuid().ToString("N"));
    private readonly ClientLaunchContext _context;

    public UserCacheMaintenanceTests()
    {
        _context = new ClientLaunchContext
        {
            DataRoot = Path.Combine(_root, "roaming"),
            LocalRoot = Path.Combine(_root, "local")
        };
        Directory.CreateDirectory(_context.DataRoot);
        Directory.CreateDirectory(_context.LocalRoot);
    }

    [Fact]
    public void RemovesExpiredOwnedStagingButPreservesActiveUnknownAndUserData()
    {
        string staging = Path.Combine(_context.LocalRoot, "staging");
        string abandoned = Path.Combine(staging, "session-2147483647-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(abandoned);
        File.WriteAllText(Path.Combine(abandoned, "update_package.zip"), "stale");
        SetTreeTime(abandoned, DateTime.UtcNow.AddDays(-10));

        string ownedWorkspace = Path.Combine(_context.DataRoot, ".tmp", "plugin-import", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ownedWorkspace);
        File.WriteAllText(Path.Combine(ownedWorkspace, ".owner"), "2147483647");
        File.WriteAllText(Path.Combine(ownedWorkspace, "partial.js"), "stale import");
        SetTreeTime(ownedWorkspace, DateTime.UtcNow.AddDays(-10));

        string active = Path.Combine(staging, $"session-{Environment.ProcessId}-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(active);
        File.WriteAllText(Path.Combine(active, "update_package.zip"), "active");
        SetTreeTime(active, DateTime.UtcNow.AddDays(-10));

        string handedOff = Path.Combine(staging, "session-2147483646-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(handedOff);
        File.WriteAllText(Path.Combine(handedOff, "apply_overwrite.cmd"), "pending update");
        SetTreeTime(handedOff, DateTime.UtcNow.AddDays(-10));

        string unknown = Path.Combine(staging, "diagnostic-session");
        Directory.CreateDirectory(unknown);
        File.WriteAllText(Path.Combine(unknown, "keep.txt"), "unknown");
        SetTreeTime(unknown, DateTime.UtcNow.AddDays(-10));

        string profile = Path.Combine(_context.DataRoot, "browser-profiles", "slot-1", "profile.db");
        Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
        File.WriteAllText(profile, "user data");
        string gameStorage = Path.Combine(_context.DataRoot, "gm-storage", "slot-1", "data.json");
        Directory.CreateDirectory(Path.GetDirectoryName(gameStorage)!);
        File.WriteAllText(gameStorage, "user data");
        string arbitraryTemp = Path.Combine(_context.DataRoot, ".tmp", "custom", "keep.tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(arbitraryTemp)!);
        File.WriteAllText(arbitraryTemp, "unknown");
        SetTreeTime(Path.GetDirectoryName(arbitraryTemp)!, DateTime.UtcNow.AddDays(-10));

        UserCacheMaintenance.CleanupNow(_context, DateTime.UtcNow);

        Assert.False(Directory.Exists(abandoned));
        Assert.False(Directory.Exists(ownedWorkspace));
        Assert.True(File.Exists(Path.Combine(active, "update_package.zip")));
        Assert.True(File.Exists(Path.Combine(handedOff, "apply_overwrite.cmd")));
        Assert.True(File.Exists(Path.Combine(unknown, "keep.txt")));
        Assert.True(File.Exists(profile));
        Assert.True(File.Exists(gameStorage));
        Assert.True(File.Exists(arbitraryTemp));
    }

    [Fact]
    public void RemovesExpiredRuntimeCopiesButKeepsRecentAndUnrecognizedDirectories()
    {
        string cacheBase = Path.Combine(_context.LocalRoot, "runtime");
        string runtimeRoot = Path.GetDirectoryName(RuntimeCachePreparer.GetCacheDirectory(cacheBase, new string('a', 64)))!;
        string oldCache = CreateRuntimeCache(runtimeRoot, new string('a', 64), DateTime.UtcNow.AddDays(-40));
        string recentCache = CreateRuntimeCache(runtimeRoot, new string('b', 64), DateTime.UtcNow.AddDays(-2));
        string unrecognized = Path.Combine(runtimeRoot, new string('c', 24));
        Directory.CreateDirectory(unrecognized);
        File.WriteAllText(Path.Combine(unrecognized, "user-file.dat"), "preserve");
        SetTreeTime(unrecognized, DateTime.UtcNow.AddDays(-40));

        UserCacheMaintenance.CleanupNow(_context, DateTime.UtcNow);

        Assert.False(Directory.Exists(oldCache));
        Assert.True(File.Exists(Path.Combine(recentCache, ".ready")));
        Assert.True(File.Exists(Path.Combine(unrecognized, "user-file.dat")));
    }

    [Fact]
    public void RemovesAbandonedImportDirectoriesButKeepsBackgroundAssets()
    {
        string mediaRoot = Path.Combine(_context.DataRoot, "background-media");
        string abandoned = Path.Combine(mediaRoot, ".import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(abandoned);
        File.WriteAllText(Path.Combine(abandoned, "source.bin"), "partial");
        SetTreeTime(abandoned, DateTime.UtcNow.AddDays(-10));

        string active = Path.Combine(mediaRoot, ".import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(active);
        File.WriteAllText(Path.Combine(active, ".owner"), Environment.ProcessId.ToString());
        File.WriteAllText(Path.Combine(active, "source.bin"), "active import");
        SetTreeTime(active, DateTime.UtcNow.AddDays(-10));

        string asset = Path.Combine(mediaRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(asset);
        File.WriteAllText(Path.Combine(asset, "display.png"), "user background");
        SetTreeTime(asset, DateTime.UtcNow.AddDays(-100));

        UserCacheMaintenance.CleanupNow(_context, DateTime.UtcNow);

        Assert.False(Directory.Exists(abandoned));
        Assert.True(File.Exists(Path.Combine(active, "source.bin")));
        Assert.True(File.Exists(Path.Combine(asset, "display.png")));
    }

    [Fact]
    public void RemovesOnlyUnreferencedOldBuiltInPluginPayloads()
    {
        string folder = Path.Combine(_context.DataRoot, "builtin-plugins", "daxiaochao");
        Directory.CreateDirectory(folder);
        string currentName = "1.21.0-" + new string('a', 64) + ".user.js";
        string previousName = "1.20.0-" + new string('b', 64) + ".user.js";
        string orphanName = "1.19.0-" + new string('c', 64) + ".user.js";
        File.WriteAllText(Path.Combine(folder, currentName), "current");
        File.WriteAllText(Path.Combine(folder, previousName), "last known good");
        File.WriteAllText(Path.Combine(folder, orphanName), "orphan");
        File.WriteAllText(Path.Combine(folder, "current.json"), $$"""{"file":"{{currentName}}"}""");
        File.WriteAllText(Path.Combine(folder, "last-known-good.json"), $$"""{"file":"{{previousName}}"}""");
        DateTime old = DateTime.UtcNow.AddDays(-40);
        File.SetLastWriteTimeUtc(Path.Combine(folder, currentName), old);
        File.SetLastWriteTimeUtc(Path.Combine(folder, previousName), old);
        File.SetLastWriteTimeUtc(Path.Combine(folder, orphanName), old);

        UserCacheMaintenance.CleanupNow(_context, DateTime.UtcNow);

        Assert.True(File.Exists(Path.Combine(folder, currentName)));
        Assert.True(File.Exists(Path.Combine(folder, previousName)));
        Assert.False(File.Exists(Path.Combine(folder, orphanName)));
    }

    private static string CreateRuntimeCache(string runtimeRoot, string identity, DateTime lastWriteUtc)
    {
        string directory = Path.Combine(runtimeRoot, identity[..24]);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, ".ready"), identity);
        File.WriteAllText(Path.Combine(directory, "payload.bin"), "cache");
        SetTreeTime(directory, lastWriteUtc);
        return directory;
    }

    private static void SetTreeTime(string directory, DateTime lastWriteUtc)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, lastWriteUtc);
        foreach (string child in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories).Reverse()) Directory.SetLastWriteTimeUtc(child, lastWriteUtc);
        Directory.SetLastWriteTimeUtc(directory, lastWriteUtc);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
