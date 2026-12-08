using Jinnangdai.Common.Installation;
using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class ReleaseLayoutRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-release-layout-" + Guid.NewGuid().ToString("N"));

    public ReleaseLayoutRegressionTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData("workloads.json")]
    [InlineData("workloads.365.json")]
    [InlineData("workloads.j32.json")]
    [InlineData("workloads.lnl.json")]
    [InlineData("workloads.qnn.json")]
    [InlineData("workloads.stx.json")]
    public void ExactSdkWorkloadFilesRemainHashValidatedRuntimeDependencies(string name)
    {
        Assert.True(ReleasePackage.IsRuntimeFile(name));
        foreach (string required in new[] { "Jinnangdai.exe", "Jinnangdai.Client.exe", "Jinnangdai.Client.dll", "Jinnangdai.Assets.dll", "Jinnangdai.Resources.dll", "Jinnangdai.Common.dll", "Jinnangdai.Client.runtimeconfig.json", "Jinnangdai.Client.deps.json", name })
            File.WriteAllText(Path.Combine(_root, required), "fixture");
        ReleasePackage.WriteManifest(_root);
        ReleasePackage.Validate(_root);
        File.AppendAllText(Path.Combine(_root, name), "tampered");
        Assert.Throws<InvalidDataException>(() => ReleasePackage.Validate(_root));
    }

    [Theory]
    [InlineData("workloads.custom.json")]
    [InlineData("workloads.365.json.bak")]
    [InlineData("sub/workloads.365.json")]
    [InlineData("../workloads.365.json")]
    [InlineData("settings.json")]
    [InlineData("random.json")]
    public void SdkCompatibilityDoesNotPermitArbitraryJsonOrPaths(string path) =>
        Assert.False(ReleasePackage.IsRuntimeFile(path));

    [Fact]
    public void IncompleteEncryptedOutputFailsBeforeLaunchingAnotherProcess()
    {
        var error = Assert.Throws<InvalidDataException>(() => RuntimeCachePreparer.RequiresRuntimeCache(_root));
        Assert.Contains("release-manifest.json", error.Message);
        File.WriteAllText(Path.Combine(_root, "Jinnangdai.Client.exe"), "fixture");
        Assert.Throws<InvalidDataException>(() => RuntimeCachePreparer.RequiresRuntimeCache(_root));
    }

    [Fact]
    public void CompletePackedLayoutUsesCacheAndDevelopmentLayoutKeepsLooseResources()
    {
        File.WriteAllText(Path.Combine(_root, "Jinnangdai.Client.pri"), "fixture");
        Assert.False(RuntimeCachePreparer.RequiresRuntimeCache(_root));
        File.WriteAllText(Path.Combine(_root, "release-manifest.json"), "fixture");
        Assert.True(RuntimeCachePreparer.RequiresRuntimeCache(_root));
    }
}
