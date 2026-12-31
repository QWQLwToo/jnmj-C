#if DEBUG || UPDATE_WINDOW_SMOKE
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Updater;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Helpers;

// An existing signed binary is data, not an installer. Real production download,
// hash, WinTrust and same-key checks are used; installation is unreachable.
internal static class TrustedUpdateWindowSmoke
{
    private sealed class InstallGuard(IClientUpdateBackend backend) : IClientUpdateBackend
    {
        internal int Installs;
        public Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token) => backend.CheckAsync(channel, token);
        public Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token)
            => backend.DownloadAsync(offer, progress, token);
        public Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token)
        { Installs++; throw new InvalidOperationException("Diagnostic guard: executing fixture data is forbidden."); }
    }
    private sealed class SlowStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            bool phases = Environment.GetEnvironmentVariable("JND_SUPPLEMENTAL_ACCEPTANCE") == "1";
            await Task.Delay(phases ? 1000 : 120, cancellationToken);
            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, phases ? 1024 : 4096)], cancellationToken);
        }
    }
    private sealed class Source(byte[] bytes, string hash) : HttpMessageHandler
    {
        internal int Checks, Downloads;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            HttpContent content;
            if (request.RequestUri!.Host == "api.github.com")
            {
                Checks++;
                content = new StringContent(JsonSerializer.Serialize(new[] { new { tag_name = "v99.0.0", body = "非生产签名数据夹具；禁止执行。", assets = new[] {
                    new { name = "Jinnangdai_Setup_v99.0.0.exe", size = bytes.Length, digest = "sha256:" + hash,
                        browser_download_url = "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v99.0.0/Jinnangdai_Setup_v99.0.0.exe" } } } }));
            }
            else
            {
                if (request.RequestUri.Host != "github.com") throw new InvalidOperationException("Unexpected fixture URL");
                Downloads++; content = new StreamContent(new SlowStream(bytes)); content.Headers.ContentLength = bytes.LongLength;
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
    internal static async Task RunAsync()
    {
        string root = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
        if (!File.Exists(Path.Combine(root, ".diagnostic-sandbox"))) throw new InvalidOperationException("Isolated root required");
        string output = Path.Combine(root, "report"); Directory.CreateDirectory(output);
        var checks = new List<string>();
        void Check(bool condition, string message)
        { if (!condition) throw new Exception(message); checks.Add(message); File.WriteAllLines(Path.Combine(output, "checkpoints.txt"), checks); }
        async Task Until(Func<Task<bool>> predicate)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!await predicate())
            { if (watch.Elapsed.TotalSeconds > 30) throw new TimeoutException("Signed fixture state timeout"); await Task.Delay(40); }
        }
        try
        {
            string binary = Environment.GetEnvironmentVariable("JND_TEST_TRUSTED_BINARY") ?? throw new InvalidOperationException("Signed fixture path required");
            byte[] bytes = File.ReadAllBytes(binary); string hash = Convert.ToHexString(SHA256.HashData(bytes));
            string installed = Path.Combine(root, "signed-data-fixture"); Directory.CreateDirectory(installed);
            File.Copy(binary, Path.Combine(installed, "Jinnangdai.Client.exe"), overwrite: false);
            var settings = new SettingsService(Path.Combine(root, "settings.json"));
            typeof(SettingsService).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, settings);
            var source = new Source(bytes, hash); using var client = new HttpClient(source);
            var updater = new OverwriteUpdater(installed, new GitHubUpdateService(client));
            var guard = new InstallGuard(updater); var session = new ClientUpdateSession(guard);
            string stage = (string)typeof(OverwriteUpdater).GetField("_stagingDir", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(updater)!;
            ClientUpdateWindows.UseSmokeSession(session); ClientUpdateWindows.Show(); var window = ClientUpdateWindows.Current!;
            await window.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30));
            var core = window.SmokeSurface!.Core!;
            async Task Click(string text)
            {
                string value = JsonSerializer.Serialize(text);
                await Until(async () => await core.ExecuteScriptAsync("[...document.querySelectorAll('button')].some(b=>b.textContent.trim()===" + value + ")") == "true");
                using var point = JsonDocument.Parse(await core.ExecuteScriptAsync("(()=>{const b=[...document.querySelectorAll('button')].find(b=>b.textContent.trim()===" + value + ");b.scrollIntoView({block:'center'});const r=b.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2};})()"));
                double x = point.RootElement.GetProperty("x").GetDouble(), y = point.RootElement.GetProperty("y").GetDouble();
                foreach (string type in new[] { "mousePressed", "mouseReleased" })
                    await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type, x, y, button = "left", clickCount = 1 }));
                await Task.Delay(100);
            }
            if (Environment.GetEnvironmentVariable("JND_SUPPLEMENTAL_ACCEPTANCE") == "1")
            {
                var phases = new List<object>();
                async Task Phase(string name, int seconds)
                {
                    File.WriteAllText(Path.Combine(output, "phase.json"), JsonSerializer.Serialize(new { phase = name, at = DateTimeOffset.Now }));
                    long before = session.Snapshot.DownloadedBytes;
                    phases.Add(new { at = DateTimeOffset.Now, name, kind = "start", bytes = before, visible = window.AppWindow.IsVisible });
                    await Task.Delay(TimeSpan.FromSeconds(seconds));
                    phases.Add(new { at = DateTimeOffset.Now, name, kind = "end", bytes = session.Snapshot.DownloadedBytes, visible = window.AppWindow.IsVisible });
                    File.WriteAllText(Path.Combine(output, "phases.json"), JsonSerializer.Serialize(phases, new JsonSerializerOptions { WriteIndented = true }));
                    if (name.Contains("downloading") && session.Snapshot.DownloadedBytes <= before) throw new Exception("Phase did not transfer bytes: " + name);
                }
                await Phase("visible-idle", 30);
                await Click("检查更新"); await Until(() => Task.FromResult(session.Snapshot.Phase == "available"));
                await Click("下载并校验"); await Until(() => Task.FromResult(session.Snapshot.DownloadedBytes > 0));
                await Phase("visible-downloading", 30);
                await Click("隐藏窗口，后台继续"); await Phase("hidden-downloading", 30);
                ClientUpdateWindows.Show(); await Phase("restored-downloading", 30);
                Check(source.Downloads == 1 && ReferenceEquals(window, ClientUpdateWindows.Current), "phase probe restores same HWND and one real byte transfer");
                await Click("取消下载"); await Until(() => Task.FromResult(session.Snapshot.Phase == "cancelled"));
                Check(!Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Any(), "phase probe cancellation removes partial bytes");
                await Click("隐藏窗口，后台继续"); await Phase("hidden-cancelled-idle", 30);
                Check(guard.Installs == 0, "phase probe never invokes installation");
                await ClientUpdateWindows.ShutdownAsync();
                checks.Add("UPDATE_WINDOW_PASSED"); File.WriteAllLines(Path.Combine(output, "result.txt"), checks);
                return;
            }
            await Click("检查更新"); await Until(() => Task.FromResult(session.Snapshot.Phase == "available"));
            await Click("下载并校验"); await Until(() => Task.FromResult(session.Snapshot.DownloadedBytes > 0));
            await Click("隐藏窗口，后台继续"); long hiddenBefore = session.Snapshot.DownloadedBytes;
            await Until(() => Task.FromResult(session.Snapshot.DownloadedBytes > hiddenBefore + 4096));
            long hiddenAfter = session.Snapshot.DownloadedBytes; int progress = session.Snapshot.Progress;
            Check(!window.AppWindow.IsVisible && hiddenAfter < bytes.LongLength, "actual signed data bytes continue transferring while HWND hidden");
            ClientUpdateWindows.Show();
            await Until(async () => int.TryParse((await core.ExecuteScriptAsync("document.querySelector('[role=progressbar]')?.getAttribute('aria-valuenow')")).Trim('"'), out int value) && value >= progress);
            Check(source.Downloads == 1 && ReferenceEquals(window, ClientUpdateWindows.Current), "restore shows current real-byte progress without starting another transfer");
            await Click("取消下载"); await Until(() => Task.FromResult(session.Snapshot.Phase == "cancelled"));
            Check(!Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).Any(), "real download cancellation cleans partial file before retry");
            await Click("重新下载并校验"); await Click("隐藏窗口，后台继续");
            await Until(() => Task.FromResult(session.Snapshot.Phase is "ready" or "failed"));
            Check(session.Snapshot.Phase == "ready", "actual SHA256 WinTrust same-key package validation reaches ready: " + session.Snapshot.Message);
            Check(session.Snapshot.DownloadedBytes == bytes.LongLength && source.Downloads == 2 && guard.Installs == 0,
                "hidden signed completion preserves full byte count and never invokes installation");
            ClientUpdateWindows.Show(); await Click("安装更新…"); await Click("继续留在应用");
            Check(guard.Installs == 0, "cancelling signed-ready install confirmation leaves installer guard untouched");
            using (var stream = File.Create(Path.Combine(output, "ready.png")))
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream.AsRandomAccessStream());
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(binary));
            File.WriteAllText(Path.Combine(output, "signed-fixture.json"), JsonSerializer.Serialize(new {
                sha256 = hash, bytes = bytes.LongLength, subject = cert.Subject, thumbprint = cert.Thumbprint,
                spkiSha256 = Convert.ToHexString(SHA256.HashData(cert.PublicKey.ExportSubjectPublicKeyInfo())),
                hiddenBefore, hiddenAfter, restoredProgressAtLeast = progress, finalBytes = session.Snapshot.DownloadedBytes,
                source.Checks, source.Downloads, guard.Installs,
                classification = "Existing Microsoft-signed binary copied as inert fixture data; in-memory HTTP streaming, real production trust gate, real native HWND/React; not Jinnangdai product publisher or real network/install acceptance."
            }, new JsonSerializerOptions { WriteIndented = true }));
            await ClientUpdateWindows.ShutdownAsync();
            checks.Add("UPDATE_WINDOW_PASSED"); File.WriteAllLines(Path.Combine(output, "result.txt"), checks);
        }
        catch (Exception ex)
        { Environment.ExitCode = 1; File.WriteAllText(Path.Combine(output, "result.txt"), string.Join("\n", checks) + "\nFAILED\n" + ex); }
        finally { Application.Current.Exit(); }
    }
}
#endif
