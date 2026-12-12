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
        try
        {
            using (var reader = new StreamReader(fixture)) await File.WriteAllTextAsync(file, await reader.ReadToEndAsync());
            var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
            start.ArgumentList.Add("--unhandled-rejections=strict"); start.ArgumentList.Add(file);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            string? inputFailure = null;
            try
            {
                try { await process.StandardInput.WriteAsync(payload["unified-login.user.js"]).WaitAsync(TimeSpan.FromSeconds(10)); }
                catch (IOException error) { inputFailure = error.Message; }
                try { process.StandardInput.Close(); } catch (IOException) { }
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            }
            catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); throw; }
            Assert.True(process.ExitCode == 0 && inputFailure == null, "stdin=" + inputFailure + "\n" + await stderr + await stdout);
        }
        finally { File.Delete(file); }
    }
}
