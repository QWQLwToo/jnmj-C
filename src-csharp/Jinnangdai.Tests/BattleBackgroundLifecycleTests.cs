using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Jinnangdai.Common.Security;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class BattleBackgroundLifecycleTests
{
    [Theory]
    [InlineData("atomic")]
    [InlineData("stale")]
    [InlineData("video")]
    [InlineData("video-failure")]
    [InlineData("isolation")]
    [InlineData("unsupported")]
    [InlineData("scene-change")]
    [InlineData("selector")]
    [InlineData("v30-selector")]
    [InlineData("replace-selected")]
    [InlineData("remote")]
    [InlineData("transition")]
    [InlineData("official")]
    [InlineData("skin-ineligible")]
    [InlineData("stale-shared")]
    [InlineData("rejected")]
    [InlineData("official-toggle")]
    [InlineData("dynamic-preference")]
    [InlineData("capture-cleanup")]
    [InlineData("choice-retry")]
    [InlineData("thumbnail")]
    [InlineData("thumbnail-error")]
    [InlineData("projection-error")]
    [InlineData("rebind")]
    [InlineData("preview-retry")]
    [InlineData("settings-apply")]
    public async Task BackgroundBridgePreservesGameAndOwnsItsResources(string mode)
    {
        using var fixture = typeof(BattleBackgroundLifecycleTests).Assembly.GetManifestResourceStream("Jinnangdai.Tests.Fixtures.battle-background.cjs")!;
        string fixturePath = Path.Combine(Path.GetTempPath(), $"jnd-battle-background-{Guid.NewGuid():N}.cjs");
        try
        {
            await using (var file = new FileStream(fixturePath, FileMode.CreateNew, FileAccess.Write))
                await fixture.CopyToAsync(file);
            var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
            start.ArgumentList.Add("--unhandled-rejections=strict");
            start.ArgumentList.Add(fixturePath);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script = BackgroundBridgeScript.Install, mode }));
            process.StandardInput.Close();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
            catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
            Assert.True(process.ExitCode == 0, await stderr + await stdout);
        }
        finally { File.Delete(fixturePath); }
    }

    [Fact]
    public void BundledRuntimeAdaptationRequiresExactFingerprintAndIsIdempotent()
    {
        var payload = PayloadArchiveHelper.DecryptAndLoadPayload(ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory,"Payload"));
        string original = payload["jinnangdai.runtime.js"];
        Assert.Equal(BackgroundBridgeScript.BundledHash, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original))));
        Assert.True(BackgroundBridgeScript.SupportsHostBackgroundAdapter(original));
        string prepared = BackgroundBridgeScript.Prepare(original);
        Assert.Contains("jinnangdai-runtime-version: 1.8.1",original);
        Assert.Contains(BackgroundBridgeScript.V30FrameContract,original);
        Assert.Contains(BackgroundBridgeScript.CaptureMarker,original);
        Assert.Contains(BackgroundBridgeScript.CaptureMarker,prepared);
        Assert.Contains(BackgroundBridgeScript.V30FrameContract,prepared);
        Assert.DoesNotContain("__JND_HOST_STARGAZER_STARTED",prepared);
        Assert.Equal(prepared, BackgroundBridgeScript.Prepare(prepared));
        string future = original + "\n// changed component";
        Assert.NotEqual(future, BackgroundBridgeScript.Prepare(future));
        Assert.True(BackgroundBridgeScript.SupportsHostBackgroundAdapter(future));
        string incomplete = future.Replace("bindCustomRendererData:", "bindCustomRendererDataV2:", StringComparison.Ordinal);
        Assert.Equal(incomplete, BackgroundBridgeScript.Prepare(incomplete));
        Assert.False(BackgroundBridgeScript.SupportsHostBackgroundAdapter(incomplete));
        string duplicateContract = future.Replace(BackgroundBridgeScript.V30FrameContract,
            BackgroundBridgeScript.V30FrameContract + "," + BackgroundBridgeScript.V30FrameContract, StringComparison.Ordinal);
        Assert.False(BackgroundBridgeScript.SupportsHostBackgroundAdapter(duplicateContract));
        Assert.Contains(BackgroundBridgeScript.CaptureMarker, original);
    }
}
