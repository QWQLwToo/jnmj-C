using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class RuntimeCachePathTests
{
    private const string Fingerprint = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";

    [Fact]
    public void LongInstallationAndDiagnosticRootsUseBoundedIndependentRuntimePaths()
    {
        string root = Path.Combine(Path.GetTempPath(), new string('a', 180));
        string first = RuntimeCachePreparer.GetCacheDirectory(root, Fingerprint);
        string second = RuntimeCachePreparer.GetCacheDirectory(root + "-other-account", Fingerprint);
        Assert.True(first.Length <= RuntimeCachePreparer.MaximumRuntimeDirectoryLength);
        Assert.NotEqual(first, second);
        Assert.Equal(first, RuntimeCachePreparer.GetCacheDirectory(root, Fingerprint));
        Assert.NotEqual(first, RuntimeCachePreparer.GetCacheDirectory(root, new string('B', 64)));
    }

    [Theory]
    [InlineData("../../invalid")]
    [InlineData("")]
    [InlineData("GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    public void InvalidCacheIdentitiesCannotBecomePaths(string identity) =>
        Assert.Throws<ArgumentException>(() => RuntimeCachePreparer.GetCacheDirectory(Path.GetTempPath(), identity));
}
