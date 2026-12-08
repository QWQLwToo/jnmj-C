using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class UiUnificationSecurityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-ui-archive-" + Guid.NewGuid().ToString("N"));
    public UiUnificationSecurityTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private byte[] Pack()
    {
        string input = Path.Combine(_root, "input"); Directory.CreateDirectory(Path.Combine(input, "assets"));
        File.WriteAllText(Path.Combine(input, "index.html"), "<html>private-ui-fixture</html>");
        File.WriteAllText(Path.Combine(input, "assets", "app-a1.js"), "window.privateUiFixture=true;");
        string target = Path.Combine(_root, "UI.bin"); UiResourceArchive.Pack(input, target); return File.ReadAllBytes(target);
    }
    [Fact]
    public void EncryptedArchiveReadsInMemoryAndReusesBoundedCache()
    {
        byte[] bytes = Pack();
        Assert.DoesNotContain("private-ui-fixture", Encoding.UTF8.GetString(bytes));
        using var archive = new UiResourceArchive(bytes);
        Assert.True(archive.TryRead("index.html", out var html)); Assert.Contains("private-ui-fixture", Encoding.UTF8.GetString(html));
        Assert.True(archive.TryRead("index.html", out var again)); Assert.Same(html, again);
        Assert.True(archive.TryRead("assets/app-a1.js", out _)); Assert.InRange(archive.CachedBytes, 1, 8 * 1024 * 1024);
        archive.Dispose(); Assert.Equal(0, archive.CachedBytes);
        Assert.Throws<ObjectDisposedException>(() => archive.TryRead("index.html", out _));
    }
    [Theory]
    [InlineData("../index.html")]
    [InlineData("assets/../../index.html")]
    [InlineData("assets/%2e%2e/private.js")]
    [InlineData("/index.html")]
    [InlineData("assets/app.js.map")]
    [InlineData("assets/nested/app.js")]
    public void ArchiveRejectsTraversalAndSourceMaps(string path)
    {
        using var archive = new UiResourceArchive(Pack()); Assert.False(archive.TryRead(path, out _));
    }
    [Fact]
    public void ManifestAndAssetTamperingBothFailAuthentication()
    {
        byte[] bytes = Pack(), manifest = bytes.ToArray(); manifest[12] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => new UiResourceArchive(manifest));
        bytes[^2] ^= 1;
        using var archive = new UiResourceArchive(bytes);
        Assert.ThrowsAny<CryptographicException>(() => archive.TryRead("index.html", out _));
    }
    [Fact]
    public void ArchiveCacheEvictsWithoutExceedingEightMiB()
    {
        string input = Path.Combine(_root, "large"); Directory.CreateDirectory(Path.Combine(input, "assets"));
        File.WriteAllText(Path.Combine(input, "index.html"), "fixture");
        for (int i = 0; i < 3; i++) File.WriteAllBytes(Path.Combine(input, "assets", "large" + i + ".js"), new byte[3 * 1024 * 1024]);
        string packed = Path.Combine(_root, "large.bin"); UiResourceArchive.Pack(input, packed);
        using var archive = new UiResourceArchive(File.ReadAllBytes(packed));
        for (int i = 0; i < 3; i++) { Assert.True(archive.TryRead("assets/large" + i + ".js", out _)); Assert.InRange(archive.CachedBytes, 1, 8 * 1024 * 1024); }
        Assert.Equal(6 * 1024 * 1024, archive.CachedBytes);
    }
    private string LegacyUi()
    {
        string target = Path.Combine(_root, "install"); Directory.CreateDirectory(Path.Combine(target, "UI", "assets"));
        File.WriteAllText(Path.Combine(target, "UI", "index.html"), "old-ui");
        File.WriteAllText(Path.Combine(target, "UI", "assets", "old-a1.js"), "old-ui-script");
        var files = Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories).Select(path => new {
            Path = Path.GetRelativePath(target, path).Replace('\\', '/'), Bytes = new FileInfo(path).Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) }).ToArray();
        File.WriteAllText(Path.Combine(target, ReleasePackage.ManifestName), JsonSerializer.Serialize(new { Schema = 1, Version = "1.0.4", Files = files }));
        return target;
    }
    [Fact]
    public void UpgradeRetiresOnlyManifestOwnedUiIntoBackup()
    {
        string target = LegacyUi(); ReleasePackage.PreflightTarget(target);
        string backup = Path.Combine(_root, "backup");
        Assert.Equal(2, InstallerMaintenance.RetireLegacyUiAssets(target, Path.Combine(target, ReleasePackage.ManifestName), backup));
        Assert.False(Directory.Exists(Path.Combine(target, "UI"))); Assert.Equal(2, Directory.GetFiles(backup, "*", SearchOption.AllDirectories).Length);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangedOrUnownedUiBlocksUpgradeAndKeepsEveryFile(bool changed)
    {
        string target = LegacyUi();
        string path = Path.Combine(target, "UI", "assets", changed ? "old-a1.js" : "unowned.js"); File.WriteAllText(path, "must-keep");
        Assert.Throws<InvalidDataException>(() => ReleasePackage.PreflightTarget(target));
        Assert.Throws<InvalidDataException>(() => InstallerMaintenance.RetireLegacyUiAssets(target, Path.Combine(target, ReleasePackage.ManifestName), Path.Combine(_root, "backup")));
        Assert.Equal("must-keep", File.ReadAllText(path)); Assert.True(File.Exists(Path.Combine(target, "UI", "index.html")));
    }
}
