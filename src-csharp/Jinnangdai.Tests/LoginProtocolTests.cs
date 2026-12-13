using System.Diagnostics;
using Jinnangdai.Common.Security;
using Xunit;

namespace Jinnangdai.Tests;

[Collection("Global diagnostic and process fixtures")]
public sealed class LoginProtocolTests
{
    [Fact]
    public async Task AllChannelProtocolsPreserveAttemptOwnershipAndAccountBinding()
    {
        var payload = PayloadArchiveHelper.DecryptAndLoadPayload(ResourceAssemblyLoader.ReadEncrypted(AppContext.BaseDirectory, "Payload"));
        using var fixture = typeof(LoginProtocolTests).Assembly.GetManifestResourceStream("Jinnangdai.Tests.Fixtures.unified-login.cjs")!;
        string file = Path.Combine(Path.GetTempPath(), "jnd-login-protocol-" + Guid.NewGuid().ToString("N") + ".cjs");
        string payloadFile = Path.Combine(Path.GetTempPath(), "jnd-login-payload-" + Guid.NewGuid().ToString("N") + ".js");
        try
        {
            using (var reader = new StreamReader(fixture)) await File.WriteAllTextAsync(file, await reader.ReadToEndAsync());
            await File.WriteAllTextAsync(payloadFile, payload["unified-login.user.js"]);
            var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
            start.ArgumentList.Add("--unhandled-rejections=strict"); start.ArgumentList.Add(file); start.ArgumentList.Add(payloadFile);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            }
            catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
            Assert.True(process.ExitCode == 0, await stderr + await stdout);
        }
        finally
        {
            File.Delete(file);
            File.Delete(payloadFile);
        }
    }
}
