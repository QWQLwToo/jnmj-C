using System;
using System.IO;
using Jinnangdai.Common.Installation;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class InstallPayloadPolicyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-install-policy-" + Guid.NewGuid().ToString("N"));
    public InstallPayloadPolicyTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData("src-csharp/MainWindow.xaml.cs")]
    [InlineData("helper/OBJ/test.dll")]
    [InlineData(".vs/settings.json")]
    [InlineData("Jinnangdai.csproj")]
    [InlineData("runtimes/test/AGENTS.md")]
    [InlineData("runtimes/test/install.ps1")]
    [InlineData("docs/README.md")]
    [InlineData("vault_credentials.db.bak")]
    [InlineData(".jinnangdai_vault/vault_credentials.db")]
    [InlineData("settings.json")]
    [InlineData("../outside.dll")]
    public void RejectsProjectFilesUserDataAndTraversal(string path) => Assert.True(InstallPayloadPolicy.IsForbidden(path));

    [Theory]
    [InlineData("Jinnangdai.exe")]
    [InlineData("Jinnangdai.Client.exe")]
    [InlineData("Jinnangdai.Client.deps.json")]
    [InlineData("Microsoft.UI.Xaml.dll")]
    [InlineData("runtimes/win-x64/native/WebView2Loader.dll")]
    [InlineData("data/payload.bin")]
    [InlineData("crash.log")]
    public void KeepsRequiredRuntimeDependencies(string path) => Assert.False(InstallPayloadPolicy.IsForbidden(path));

    [Fact]
    public void ValidatesWholePayloadBeforeCopyingAndRequiresLauncherAndClient()
    {
        Assert.Throws<InvalidDataException>(() => InstallPayloadPolicy.ValidateDirectory(_root));
        File.WriteAllBytes(Path.Combine(_root, "Jinnangdai.exe"), new byte[] { 1 });
        Assert.Throws<InvalidDataException>(() => InstallPayloadPolicy.ValidateDirectory(_root));
        File.WriteAllBytes(Path.Combine(_root, "Jinnangdai.Client.exe"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(_root, "payload.bin"), new byte[] { 2 });
        InstallPayloadPolicy.ValidateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "project.csproj"), "<Project/>");
        Assert.Throws<InvalidDataException>(() => InstallPayloadPolicy.ValidateDirectory(_root));
    }

    [Fact]
    public void RejectsOverlappingAndRootInstallDirectories()
    {
        Assert.Throws<InvalidOperationException>(() => InstallPayloadPolicy.ValidateSeparateDirectories(_root, _root));
        Assert.Throws<InvalidOperationException>(() => InstallPayloadPolicy.ValidateSeparateDirectories(_root, Path.Combine(_root, "nested")));
        Assert.Throws<InvalidOperationException>(() => InstallPayloadPolicy.ValidateSeparateDirectories(Path.GetPathRoot(_root)!, _root));
        Assert.Throws<InvalidOperationException>(() => InstallPayloadPolicy.ValidateSeparateDirectories(Path.Combine(_root, "nested"), _root));
        Assert.Throws<InvalidOperationException>(() => InstallPayloadPolicy.ValidateSeparateDirectories(_root, Path.GetPathRoot(_root)!));
        InstallPayloadPolicy.ValidateSeparateDirectories(Path.Combine(_root, "source"), Path.Combine(_root, "target"));
    }
}
