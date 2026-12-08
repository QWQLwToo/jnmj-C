#if DEBUG || UPDATE_WINDOW_SMOKE
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

// Explicit diagnostic builds only: actual HWND, WebView bridge and production React. The backend
// never accesses a network, executes an installer, or changes an installation.
internal static class UpdateWindowSmoke
{
    private sealed class Backend : IClientUpdateBackend
    {
        internal int Checks, Downloads, Installs;
        internal bool FailDownload;
        internal IProgress<UpdateDownloadProgress>? Progress;
        internal TaskCompletionSource Gate = new();
        public Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token)
        { Checks++; return Task.FromResult(new ClientUpdateCheck(new("v99.0.0", "https://github.com/fixture.exe", new string('A',64), "原生窗口隔离夹具\n不会下载或安装真实更新。", true), "已找到夹具更新")); }
        public async Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token)
        {
            Downloads++; Progress = progress; await Gate.Task.WaitAsync(token);
            if (FailDownload) throw new IOException("injected download failure");
            progress.Report(100); await Task.Delay(80, token); return "fixture-only.exe";
        }
        public Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token)
        { Installs++; throw new IOException("injected launch denied; no executable launched"); }
    }
    [DllImport("user32.dll")] private static extern nint SendMessage(nint handle, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    internal static async Task RunAsync()
    {
        string root = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
        if (!File.Exists(Path.Combine(root, ".diagnostic-sandbox"))) throw new InvalidOperationException("Isolated diagnostic root required");
        string output = Path.Combine(root, "report"); Directory.CreateDirectory(output);
        var checks = new List<string>();
        void Check(bool condition, string text)
        { if (!condition) throw new Exception(text); checks.Add(text); File.WriteAllLines(Path.Combine(output,"checkpoints.txt"), checks); }
        try
        {
            var settings = new SettingsService(Path.Combine(root, "settings.json"));
            typeof(SettingsService).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, settings);
            var backend = new Backend(); var session = new ClientUpdateSession(backend);
            ClientUpdateWindows.UseSmokeSession(session); ClientUpdateWindows.Show();
            var window = ClientUpdateWindows.Current!;
            await window.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30));
            async Task Until(Func<bool> predicate)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!predicate()) { if (watch.Elapsed.TotalSeconds > 15) throw new TimeoutException("Native state timeout"); await Task.Delay(30); }
            }
            async Task WaitText(string text)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (window.SmokeSurface?.Core == null || await window.SmokeSurface.Core.ExecuteScriptAsync("document.body.innerText.includes(" + JsonSerializer.Serialize(text) + ")") != "true")
                { if (watch.Elapsed.TotalSeconds > 20) throw new TimeoutException("Native UI text: " + text); await Task.Delay(40); }
            }
            async Task ClickCore(CoreWebView2 core, string text)
            {
                await Until(() => core != null);
                string point = await core.ExecuteScriptAsync("(()=>{const b=[...document.querySelectorAll('button')].find(b=>b.textContent.trim()===" + JsonSerializer.Serialize(text) + ");b.scrollIntoView({block:'center'});const r=b.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2};})()");
                using var document = JsonDocument.Parse(point);
                double x = document.RootElement.GetProperty("x").GetDouble(), y = document.RootElement.GetProperty("y").GetDouble();
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mousePressed", x, y, button = "left", clickCount = 1 }));
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mouseReleased", x, y, button = "left", clickCount = 1 }));
                await Task.Delay(80);
            }
            async Task Click(string text)
            { await WaitText(text); await ClickCore(window.SmokeSurface!.Core!, text); }
            await WaitText("尚未检查更新");
            var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
            for (int i=0;i<50;i++) { ClientUpdateWindows.Show(); Check(ReferenceEquals(window,ClientUpdateWindows.Current), "single instance reopen " + i); }
            Check(GetForegroundWindow() == handle, "reopen activates existing native HWND");
            ((OverlappedPresenter)window.AppWindow.Presenter).Minimize();
            ClientUpdateWindows.Show();
            Check(((OverlappedPresenter)window.AppWindow.Presenter).State != OverlappedPresenterState.Minimized && GetForegroundWindow() == handle,
                "reopen restores minimized native HWND");
            await Click("检查更新"); await Until(()=>session.Snapshot.Phase=="available");
            await Click("下载并校验"); await Until(()=>session.Snapshot.Phase=="downloading");
            backend.Progress!.Report(17); await WaitText("17%");
            await Click("隐藏窗口，后台继续"); Check(!window.AppWindow.IsVisible,"hide removes native window");
            backend.Progress.Report(68); await Task.Delay(150); ClientUpdateWindows.Show(); await WaitText("68%");
            Check(backend.Downloads==1,"hidden download survives and reopens with real session progress");
            // Exercise the actual settings projection -> bridge -> shared owner, not
            // a direct call to ClientUpdateWindows.Show(). The backend stays controlled.
            if (Environment.GetCommandLineArgs().Contains("--update-window-settings-entry-smoke"))
            {
            var settingsWindow = new SettingsWindow(); settingsWindow.Activate();
            await settingsWindow.WaitForHeroPaintAsync().WaitAsync(TimeSpan.FromSeconds(30));
            settingsWindow.NavigateToSection("Updates");
            var settingsSurface = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(settingsWindow)!;
            var settingsCore = settingsSurface.Core!;
            var settingsWatch = System.Diagnostics.Stopwatch.StartNew();
            while (await settingsCore.ExecuteScriptAsync("document.body.innerText.includes('打开独立更新窗口')") != "true")
            { if (settingsWatch.Elapsed.TotalSeconds > 20) throw new TimeoutException("settings update entry"); await Task.Delay(40); }
            for (int i = 0; i < 3; i++)
            {
                window.HideProgress(); settingsWindow.Activate();
                await ClickCore(settingsCore, "打开独立更新窗口");
                await Until(() => window.AppWindow.IsVisible && GetForegroundWindow() == handle);
                Check(ReferenceEquals(window, ClientUpdateWindows.Current) && backend.Downloads == 1,
                    "actual settings entry restores same HWND and worker " + i);
            }
            settingsWindow.CloseFromOwner();
            backend.Progress.Report(72); await WaitText("72%");
            Check(backend.Downloads == 1, "closing settings does not cancel independent download");
            }
            // Actual native WM_CLOSE (same path as Alt+F4), while downloading.
            SendMessage(handle,0x0010,0,0); Check(!window.AppWindow.IsVisible,"WM_CLOSE hides without disposing");
            backend.Progress.Report(83); ClientUpdateWindows.Show(); await WaitText("83%");
            for(int i=0;i<20;i++){window.HideProgress();backend.Progress.Report(84);ClientUpdateWindows.Show();}
            Check(backend.Downloads==1,"20 native hide/reopen cycles preserve exactly one download");
            window.SmokeSurfaceFailure(); backend.Progress.Report(86); await Task.Delay(100);
            window.SmokeReloadSurface(); await window.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30)); await WaitText("86%");
            Check(backend.Downloads==1,"injected view failure and reload preserve background session");
            await Click("取消下载"); await Until(()=>session.Snapshot.Phase=="cancelled");
            backend.Gate = new(); backend.FailDownload = true; await Click("重新下载并校验"); backend.Gate.SetResult();
            await Until(()=>session.Snapshot.Phase=="failed"); await WaitText("injected download failure");
            backend.Gate = new(); backend.FailDownload = false; await Click("重新下载并校验");
            window.HideProgress(); backend.Gate.SetResult(); await Until(()=>session.Snapshot.Phase=="ready");
            ClientUpdateWindows.Show(); await WaitText("安装更新…");
            Check(backend.Installs==0,"hidden completion becomes ready without installing");
            // Let the shared progress transition settle before visual evidence.
            await Task.Delay(500);
            using(var stream=File.Create(Path.Combine(output,"ready.png"))) await window.SmokeSurface!.Core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream.AsRandomAccessStream());
            await Click("安装更新…"); await Click("继续留在应用"); Check(backend.Installs==0,"cancel install confirmation does not launch");
            await Click("安装更新…"); await Click("确认安装并关闭应用"); await Until(()=>session.Snapshot.FailedAction=="install");
            Check(backend.Installs==1,"explicit install attempts once; injected launch failure remains retryable");
            await Click("检查更新"); backend.Gate = new(); await Click("下载并校验");
            // A fresh pending gate keeps work active at real application shutdown.
            await Until(()=>session.Snapshot.Phase=="downloading");
            await session.StopAsync();
            Check(!session.Snapshot.Busy,"true exit waits for active worker cancellation");
            Check(backend.Checks>=2 && backend.Downloads>=3,"checks and retries reached controlled backend through real UI bridge");
            checks.Add("UPDATE_WINDOW_PASSED"); File.WriteAllLines(Path.Combine(output,"result.txt"),checks);
            await ClientUpdateWindows.ShutdownAsync();
        }
        catch(Exception ex) { Environment.ExitCode=1; File.WriteAllText(Path.Combine(output,"result.txt"),string.Join("\n",checks)+"\nFAILED\n"+ex); }
        finally { Application.Current.Exit(); }
    }
}
#endif
