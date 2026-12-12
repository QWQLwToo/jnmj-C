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
        using var reader = new StreamReader(fixture);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
        start.ArgumentList.Add("--unhandled-rejections=strict"); start.ArgumentList.Add("-e"); start.ArgumentList.Add(await reader.ReadToEndAsync());
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script = BackgroundBridgeScript.Install, mode })); process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (TimeoutException) { process.Kill(entireProcessTree:true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }

    [Fact]
    public async Task BundledSelectorExecutesTheAdaptedProjectionRendererAndClickPaths()
    {
        var payload = PayloadArchiveHelper.DecryptAndLoadPayload(ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory,"Payload"));
        string original = payload["jinnangdai.runtime.js"];
        using var fixture = typeof(BattleBackgroundLifecycleTests).Assembly.GetManifestResourceStream("Jinnangdai.Tests.Fixtures.background-runtime.cjs")!;
        using var reader = new StreamReader(fixture);
        using var patchResource = typeof(BackgroundBridgeScript).Assembly.GetManifestResourceStream("Jinnangdai.Core.Scripting.BackgroundRuntimePatches.json")!;
        using var patches = await JsonDocument.ParseAsync(patchResource);
        var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
        start.ArgumentList.Add("--unhandled-rejections=strict"); start.ArgumentList.Add("-e"); start.ArgumentList.Add(await reader.ReadToEndAsync());
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { original, prepared = BackgroundBridgeScript.Prepare(original), patches = patches.RootElement }));
        process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException) { process.Kill(entireProcessTree:true); await process.WaitForExitAsync(); throw; }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }

    [Fact]
    public void BundledRuntimeAdaptationRequiresExactFingerprintAndIsIdempotent()
    {
        var payload = PayloadArchiveHelper.DecryptAndLoadPayload(ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory,"Payload"));
        string original = payload["jinnangdai.runtime.js"];
        Assert.Equal(BackgroundBridgeScript.BundledHash, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original))));
        Assert.True(BackgroundBridgeScript.SupportsHostBackgroundAdapter(original));
        string prepared = BackgroundBridgeScript.Prepare(original);
        Assert.Contains("window.__JND_HOST_BACKGROUND={architecture:a,state:a.stateFor('controller')}",prepared);
        Assert.Contains("window.__JND_HOST_FRAME_COORDINATOR?.allowsOrigin?.(bADGECOUNt)",prepared);
        Assert.DoesNotContain("__JND_HOST_STARGAZER_STARTED",prepared);
        Assert.Equal(prepared, BackgroundBridgeScript.Prepare(prepared));
        string future = original + "\n// changed component";
        Assert.Equal(future, BackgroundBridgeScript.Prepare(future));
        Assert.False(BackgroundBridgeScript.SupportsHostBackgroundAdapter(future));
        Assert.Contains(BackgroundBridgeScript.CaptureMarker, original);
    }
}
