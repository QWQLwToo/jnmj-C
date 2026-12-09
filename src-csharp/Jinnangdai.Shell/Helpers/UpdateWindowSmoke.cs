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
        internal int Checks, Downloads, Installs, ActiveDownloads, RetiredDownloads;
        internal bool FailDownload;
        internal IProgress<UpdateDownloadProgress>? Progress;
        internal TaskCompletionSource Gate = new();
        public Task<ClientUpdateCheck> CheckAsync(ClientUpdateChannel channel, CancellationToken token)
        { Checks++; return Task.FromResult(new ClientUpdateCheck(new("v99.0.0", "https://github.com/fixture.exe", new string('A',64), "原生窗口隔离夹具\n不会下载或安装真实更新。", true), "已找到夹具更新")); }
        public async Task<string> DownloadAsync(ClientUpdateOffer offer, IProgress<UpdateDownloadProgress> progress, CancellationToken token)
        {
            Downloads++; Interlocked.Increment(ref ActiveDownloads); Progress = progress;
            try
            {
                await Gate.Task.WaitAsync(token);
                if (FailDownload) throw new IOException("injected download failure");
                progress.Report(100); await Task.Delay(80, token); return "fixture-only.exe";
            }
            finally { Interlocked.Decrement(ref ActiveDownloads); Interlocked.Increment(ref RetiredDownloads); }
        }
        public Task InstallAsync(ClientUpdateOffer offer, string path, CancellationToken token)
        { Installs++; throw new IOException("injected launch denied; no executable launched"); }
    }
    [DllImport("user32.dll")] private static extern nint SendMessage(nint handle, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint handle);
    internal static async Task RunAsync()
    {
        if (Environment.GetCommandLineArgs().Contains("--update-window-signed-package-smoke"))
        { await TrustedUpdateWindowSmoke.RunAsync(); return; }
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
            MainWindow? lastMain = null;
            ClientUpdateWindows.UseSmokeSession(session); ClientUpdateWindows.Show();
            var window = ClientUpdateWindows.Current!;
            await window.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30));
            CoreWebView2? lastClickedCore = null;
            string? lastClickedText = null, lastClickedSelector = null, lastClickedPoint = null;
            async Task Until(Func<bool> predicate, [System.Runtime.CompilerServices.CallerArgumentExpression("predicate")] string? condition = null)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!predicate())
                {
                    if (watch.Elapsed.TotalSeconds > 15)
                    {
                        // Failure-only observation. No focus, click, retry, or assertion changes.
                        nint foreground = GetForegroundWindow();
                        GetWindowThreadProcessId(foreground, out uint foregroundPid);
                        string processName;
                        try { using var process = System.Diagnostics.Process.GetProcessById((int)foregroundPid); processName = process.ProcessName; }
                        catch (ArgumentException) { processName = "already-exited"; }
                        async Task<string?> Dom(CoreWebView2? core)
                        {
                            if (core == null) return null;
                            try { return await core.ExecuteScriptAsync("({hasFocus:document.hasFocus(),active:document.activeElement?.outerHTML?.slice(0,700),heading:document.querySelector('h1')?.textContent,body:document.body.innerText.slice(0,2400)})"); }
                            catch (Exception error) { return error.GetType().Name; }
                        }
                        File.WriteAllText(Path.Combine(output, "native-timeout.json"), JsonSerializer.Serialize(new {
                            at = DateTimeOffset.Now, condition, elapsedMs = watch.Elapsed.TotalMilliseconds,
                            foreground = foreground.ToInt64(), foregroundPid, foregroundProcess = processName,
                            updateHwnd = WinRT.Interop.WindowNative.GetWindowHandle(window).ToInt64(),
                            updateVisible = window.AppWindow.IsVisible, sameUpdateOwner = ReferenceEquals(window, ClientUpdateWindows.Current),
                            session = session.Snapshot, backend.Checks, backend.Downloads, backend.ActiveDownloads, backend.Installs,
                            lastClickedText, lastClickedSelector, lastClickedPoint,
                            sourceDom = await Dom(lastClickedCore), updateDom = await Dom(window.SmokeSurface?.Core)
                        }, new JsonSerializerOptions { WriteIndented = true }));
                        throw new TimeoutException("Native state timeout: " + condition);
                    }
                    await Task.Delay(30);
                }
            }
            async Task WaitText(string text)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (window.SmokeSurface?.Core == null || await window.SmokeSurface.Core.ExecuteScriptAsync("document.body.innerText.includes(" + JsonSerializer.Serialize(text) + ")") != "true")
                { if (watch.Elapsed.TotalSeconds > 20) throw new TimeoutException("Native UI text: " + text); await Task.Delay(40); }
            }
            async Task ClickCore(CoreWebView2 core, string text, string selector = "button")
            {
                await Until(() => core != null);
                // Cold settings first paint can finish before its offscreen
                // preheater has been resized. Scroll, allow actual layout to
                // settle, and verify hit-testing before sending pointer input.
                // No DOM click or retry may substitute for a missing command.
                string target = "[...document.querySelectorAll(" + JsonSerializer.Serialize(selector) + ")].find(b=>" + (text.Length == 0 ? "true" : "b.textContent.trim()===" + JsonSerializer.Serialize(text)) + ")";
                await core.ExecuteScriptAsync("(()=>{const b=" + target + ";if(!b)throw Error('Click target missing');b.scrollIntoView({block:'center'});})()");
                await Task.Delay(100); // compositor/layout settle; final hit test remains mandatory
                string point = await core.ExecuteScriptAsync("(()=>{const b=" + target + ";const r=b.getBoundingClientRect();const x=r.left+r.width/2,y=r.top+r.height/2;return {x,y,hit:r.width>0&&r.height>0&&b.contains(document.elementFromPoint(x,y)),width:innerWidth,height:innerHeight};})()");
                lastClickedCore = core; lastClickedText = text; lastClickedSelector = selector; lastClickedPoint = point;
                using var document = JsonDocument.Parse(point);
                if (!document.RootElement.GetProperty("hit").GetBoolean())
                    throw new InvalidOperationException("Native click target is not hit-testable: " + text + "; " + point);
                double x = document.RootElement.GetProperty("x").GetDouble(), y = document.RootElement.GetProperty("y").GetDouble();
                if (text == "客户端更新窗口") UpdateActivationTrace.Record("input.update-entry.before");
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mousePressed", x, y, button = "left", clickCount = 1 }));
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mouseReleased", x, y, button = "left", clickCount = 1 }));
                if (text == "客户端更新窗口") UpdateActivationTrace.Record("input.update-entry.after");
                await Task.Delay(80);
            }
            async Task Click(string text)
            { await WaitText(text); await ClickCore(window.SmokeSurface!.Core!, text); }
            await WaitText("尚未检查更新");
            var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
            bool updateClosed = false;
            window.Closed += (_, _) => updateClosed = true;
            nint beforePreparation = GetForegroundWindow();
            await SystemMenuSmoke.PrepareForegroundAsync(window);
            File.WriteAllText(Path.Combine(output, "foreground-preparation.json"), JsonSerializer.Serialize(new {
                method = "diagnostic-only AttachThreadInput/SetForegroundWindow before any reopen assertions",
                before = beforePreparation.ToInt64(), after = GetForegroundWindow().ToInt64(), expected = handle.ToInt64()
            }));
            for (int i=0;i<50;i++) { ClientUpdateWindows.Show(); Check(ReferenceEquals(window,ClientUpdateWindows.Current), "single instance reopen " + i); }
            File.WriteAllText(Path.Combine(output, "foreground.json"), JsonSerializer.Serialize(new { expected = handle.ToInt64(), observedBeforeWait = GetForegroundWindow().ToInt64() }));
            await Until(() => GetForegroundWindow() == handle);
            Check(GetForegroundWindow() == handle, "reopen activates existing native HWND");
            ((OverlappedPresenter)window.AppWindow.Presenter).Minimize();
            ClientUpdateWindows.Show();
            await Until(() => ((OverlappedPresenter)window.AppWindow.Presenter).State != OverlappedPresenterState.Minimized && GetForegroundWindow() == handle);
            Check(((OverlappedPresenter)window.AppWindow.Presenter).State != OverlappedPresenterState.Minimized && GetForegroundWindow() == handle,
                "reopen restores minimized native HWND");
            await Click("检查更新"); await Until(()=>session.Snapshot.Phase=="available");
            await Click("下载并校验"); await Until(()=>session.Snapshot.Phase=="downloading");
            backend.Progress!.Report(17); await WaitText("17%");
            await Click("隐藏窗口，后台继续"); Check(!window.AppWindow.IsVisible,"hide removes native window");
            backend.Progress.Report(68); await Task.Delay(150); ClientUpdateWindows.Show(); await WaitText("68%");
            Check(backend.Downloads==1,"hidden download survives and reopens with real session progress");
            if (Environment.GetCommandLineArgs().Contains("--update-window-active-menu-smoke"))
                await SystemMenuSmoke.VerifyExistingAsync(window, "update-downloading", output);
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
            var activationRecords = new List<object>();
            for (int i = 0; i < 3; i++)
            {
                window.HideProgress(); settingsWindow.Activate();
                await SystemMenuSmoke.PrepareForegroundAsync(settingsWindow);
                nint foregroundBeforeClick = GetForegroundWindow();
                await ClickCore(settingsCore, "打开独立更新窗口");
                nint foregroundAfterClick = GetForegroundWindow();
                await Until(() => window.AppWindow.IsVisible && GetForegroundWindow() == handle);
                activationRecords.Add(new { repeat = i, settingsHwnd = WinRT.Interop.WindowNative.GetWindowHandle(settingsWindow).ToInt64(),
                    updateHwnd = handle.ToInt64(), foregroundBeforeClick = foregroundBeforeClick.ToInt64(),
                    foregroundAfterClick = foregroundAfterClick.ToInt64(), foregroundAfterWait = GetForegroundWindow().ToInt64() });
                File.WriteAllText(Path.Combine(output, "settings-activation.json"), JsonSerializer.Serialize(activationRecords, new JsonSerializerOptions { WriteIndented = true }));
                Check(ReferenceEquals(window, ClientUpdateWindows.Current) && backend.Downloads == 1,
                    "actual settings entry restores same HWND and worker " + i);
            }
            settingsWindow.CloseFromOwner();
            backend.Progress.Report(72); await WaitText("72%");
            Check(backend.Downloads == 1, "closing settings does not cancel independent download");
            if (Environment.GetCommandLineArgs().Contains("--update-window-settings-entry-only-smoke"))
            {
                await ClientUpdateWindows.ShutdownAsync();
                Check(!session.Snapshot.Busy && backend.ActiveDownloads == 0,
                    "focused settings-entry run retires its controlled worker");
                File.WriteAllText(Path.Combine(output, "settings-entry-summary.json"), JsonSerializer.Serialize(new
                {
                    backend.Checks,
                    backend.Downloads,
                    backend.Installs,
                    backend.ActiveDownloads,
                    backend.RetiredDownloads,
                    session = session.Snapshot
                }, new JsonSerializerOptions { WriteIndented = true }));
                checks.Add("UPDATE_WINDOW_PASSED"); File.WriteAllLines(Path.Combine(output, "result.txt"), checks);
                return;
            }
            }
            if (Environment.GetCommandLineArgs().Contains("--update-window-main-entry-smoke"))
            {
                var firstMain = new MainWindow(smokeOnly: true); lastMain = new MainWindow(smokeOnly: true);
                firstMain.EnableUpdateCloseSmoke(); lastMain.EnableUpdateCloseSmoke();
                firstMain.AppWindow.Move(new(40, 40)); lastMain.AppWindow.Move(new(80, 80));
                firstMain.Activate(); lastMain.Activate();
                await firstMain.UpdateSmokeDock.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30));
                await lastMain.UpdateSmokeDock.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30));
                var topActivationRecords = new List<object>();
                for (int i = 0; i < 3; i++)
                {
                    var owner = i % 2 == 0 ? firstMain : lastMain;
                    window.HideProgress(); owner.Activate();
                    await SystemMenuSmoke.PrepareForegroundAsync(owner);
                    await ClickCore(owner.UpdateSmokeDock.Core!, "", "button[aria-label='更多功能']");
                    await Until(() => owner.UpdateSmokeMenu?.IsShown == true);
                    var menu = owner.UpdateSmokeMenu!;
                    await Task.Delay(250); // Let the actual popup's entering transform settle before pointer coordinates.
                    Check(await menu.Surface.Core!.ExecuteScriptAsync("document.body.innerText.includes('客户端更新窗口')") == "true", "actual top menu contains update entry " + i);
                    void RequireInteractiveMenu(string stage)
                    {
                        bool interactive = menu.AcceptsPageChange && menu.IsShown;
                        UpdateActivationTrace.Record("input.update-entry.precondition", menu.ActivationSource, owner,
                            $"stage={stage};interactive={interactive}");
                        File.WriteAllText(Path.Combine(output, "top-precondition.json"), JsonSerializer.Serialize(new {
                            repeat = i, stage, interactive, menuHwnd = menu.Handle.ToInt64(),
                            foreground = GetForegroundWindow().ToInt64()
                        }));
                        Check(interactive, "top menu remains interactive before input (" + stage + ") " + i);
                    }
                    // A deactivated popup may already be animating out. Never
                    // reactivate it and then mistake a click on closing DOM for
                    // a delivered command. Fail setup explicitly; no retry.
                    RequireInteractiveMenu("before-foreground-setup");
                    // CDP input alone does not establish an OS foreground source.
                    // Prepare the actual popup before input, never after the command.
                    await SystemMenuSmoke.PrepareForegroundAsync(menu.ActivationSource);
                    RequireInteractiveMenu("after-foreground-setup");
                    nint foregroundBeforeClick = GetForegroundWindow();
                    Check(foregroundBeforeClick == menu.Handle, "actual top menu is foreground before input " + i);
                    await ClickCore(menu.Surface.Core!, "客户端更新窗口", "[role=menuitem]");
                    nint foregroundAfterClick = GetForegroundWindow();
                    topActivationRecords.Add(new { repeat = i, mainHwnd = WinRT.Interop.WindowNative.GetWindowHandle(owner).ToInt64(),
                        menuHwnd = menu.Handle.ToInt64(), updateHwnd = handle.ToInt64(),
                        foregroundBeforeClick = foregroundBeforeClick.ToInt64(), foregroundAfterClick = foregroundAfterClick.ToInt64() });
                    File.WriteAllText(Path.Combine(output, "top-activation.json"), JsonSerializer.Serialize(topActivationRecords, new JsonSerializerOptions { WriteIndented = true }));
                    await Until(() => window.AppWindow.IsVisible && GetForegroundWindow() == handle);
                    Check(ReferenceEquals(window, ClientUpdateWindows.Current) && backend.Downloads == 1,
                        "actual top entry across main owners restores same HWND and worker " + i);
                }
                if (Environment.GetCommandLineArgs().Contains("--update-window-settings-lifetime-smoke"))
                {
                    var records = new List<object>();
                    SettingsWindow? OwnerSettings() => (SettingsWindow?)typeof(MainWindow).GetField("_settingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(firstMain);
                    HeroWebSurface Surface(SettingsWindow s) => (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(s)!;
                    void Record(string phase, object data)
                    {
                        records.Add(new { at = DateTimeOffset.Now, phase, data });
                        File.WriteAllText(Path.Combine(output, "settings-lifetime.json"), JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
                    }
                    async Task OpenOwnerSettings()
                    {
                        firstMain.Activate();
                        await SystemMenuSmoke.PrepareForegroundAsync(firstMain);
                        await ClickCore(firstMain.UpdateSmokeDock.Core!, "", "button[aria-label='客户端设置']");
                        await Until(() => OwnerSettings() is { } settings && settings.AppWindow.IsVisible &&
                            settings.AppWindow.IsShownInSwitchers &&
                            typeof(SettingsWindow).GetField("_heroPreparedBounds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(settings) == null &&
                            !(bool)typeof(SettingsWindow).GetField("_heroShowPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(settings)!);
                        await OwnerSettings()!.WaitForHeroPaintAsync().WaitAsync(TimeSpan.FromSeconds(30));
                    }
                    await OpenOwnerSettings();
                    var cached = OwnerSettings()!; var cachedSurface = Surface(cached);
                    nint cachedHandle = WinRT.Interop.WindowNative.GetWindowHandle(cached);
                    bool cachedClosed = false; cached.Closed += (_, _) => cachedClosed = true;
                    cached.NavigateToSection("Updates");
                    await UntilAsync(async () => await cachedSurface.Core!.ExecuteScriptAsync("document.body.innerText.includes('打开独立更新窗口')") == "true");
                    for (int repeat = 0; repeat < 3; repeat++)
                    {
                        window.HideProgress(); cached.ShowHeroSettings();
                        await SystemMenuSmoke.PrepareForegroundAsync(cached);
                        await ClickCore(cachedSurface.Core!, "打开独立更新窗口");
                        await Until(() => GetForegroundWindow() == handle);
                        Check(ReferenceEquals(window, ClientUpdateWindows.Current) && backend.Downloads == 1,
                            "bounded settings actual entry restores same update HWND and worker " + repeat);
                        await ClickCore(cachedSurface.Core!, "", "button.caption-close");
                        await Until(() => !cached.AppWindow.IsVisible && !cached.AppWindow.IsShownInSwitchers);
                        Check(!cachedClosed && ReferenceEquals(cached, OwnerSettings()) && cachedSurface.Core != null,
                            "settings caption close retains one hidden bounded owner " + repeat);
                        backend.Progress!.Report(73 + repeat); await WaitText((73 + repeat) + "%");
                        await OpenOwnerSettings();
                        Check(ReferenceEquals(cached, OwnerSettings()) && !cachedClosed,
                            "actual main entry restores cached settings without a second owner " + repeat);
                        Record("cached-reopen", new { repeat, settingsHwnd = cachedHandle.ToInt64(), updateHwnd = handle.ToInt64(), phase = session.Snapshot.Phase, backend.Downloads, progress = session.Snapshot.Progress });
                    }
                    // Observe actual elapsed time beyond speculative expiry. Once
                    // opened, the shared settings owner stays warm and suspended.
                    // Only never-opened speculative preparation expires after 20s.
                    await ClickCore(cachedSurface.Core!, "", "button.caption-close");
                    window.HideProgress();
                    var expiry = (DispatcherTimer)typeof(SettingsWindow).GetField("_heroPrepareExpiry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(cached)!;
                    Check(expiry.Interval == TimeSpan.FromSeconds(20) && !expiry.IsEnabled,
                        "explicitly opened settings stops speculative 20-second expiry");
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    await Task.Delay(TimeSpan.FromSeconds(25));
                    backend.Progress!.Report(76);
                    Check(!cachedClosed && ReferenceEquals(cached, OwnerSettings()) && cachedSurface.Core?.IsSuspended == true && IsWindow(cachedHandle),
                        "opened settings stays warm and suspended beyond speculative expiry");
                    Check(session.Snapshot.Phase == "downloading" && backend.Downloads == 1 && backend.ActiveDownloads == 1 &&
                        ReferenceEquals(window, ClientUpdateWindows.Current) && IsWindow(handle) && !window.AppWindow.IsVisible,
                        "warm suspended settings leaves hidden independent update and worker alive");
                    Record("warm-retention", new { configuredSeconds = expiry.Interval.TotalSeconds, expiryEnabled = expiry.IsEnabled,
                        elapsedMs = watch.Elapsed.TotalMilliseconds, settingsSuspended = cachedSurface.Core?.IsSuspended,
                        cachedClosed, settingsOwnerNull = OwnerSettings() == null, settingsCoreNull = cachedSurface.Core == null, settingsHwndExists = IsWindow(cachedHandle),
                        updateHwnd = handle.ToInt64(), updateHwndExists = IsWindow(handle), updateVisible = window.AppWindow.IsVisible,
                        phase = session.Snapshot.Phase, backend.Downloads, backend.ActiveDownloads });
                    await OpenOwnerSettings(); var replacement = OwnerSettings()!; var replacementSurface = Surface(replacement);
                    Check(ReferenceEquals(cached, replacement) && !cachedClosed && !replacementSurface.Core!.IsSuspended,
                        "after long hide actual main entry resumes same settings HWND and WebView");
                    replacement.NavigateToSection("Updates");
                    await UntilAsync(async () => await replacementSurface.Core!.ExecuteScriptAsync("document.body.innerText.includes('打开独立更新窗口')") == "true");
                    await SystemMenuSmoke.PrepareForegroundAsync(replacement);
                    await ClickCore(replacementSurface.Core!, "打开独立更新窗口"); await WaitText("76%");
                    Check(ReferenceEquals(window, ClientUpdateWindows.Current) && backend.Downloads == 1,
                        "resumed settings entry restores same update HWND with current progress");
                    replacement.CloseFromOwner();
                    Check(OwnerSettings() == null && replacementSurface.Core == null && backend.ActiveDownloads == 1,
                        "settings owner disposal does not stop independent download");
                    Record("owner-released", new { settingsOwnerNull = OwnerSettings() == null, settingsCoreNull = replacementSurface.Core == null, phase = session.Snapshot.Phase, backend.Downloads, backend.ActiveDownloads });
                    ClientUpdateWindows.Show();
                    await SystemMenuSmoke.VerifyExistingAsync(window, "update-downloading", output);
                    Check(session.Snapshot.Phase == "downloading" && backend.Downloads == 1 && backend.ActiveDownloads == 1 && ReferenceEquals(window, ClientUpdateWindows.Current),
                        "six OS system-menu and single-Escape paths preserve active update worker");
                }
                // A real asynchronous retirement keeps the first HWND in LiveWindows.
                // The second WM_CLOSE must wait, then re-evaluate last-window consent.
                var retirement = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                firstMain.QueueUpdateSmokeRetirement(retirement.Task);
                SendMessage(WinRT.Interop.WindowNative.GetWindowHandle(firstMain), 0x0010, 0, 0);
                await Until(() => firstMain.UpdateSmokeClosed);
                SendMessage(WinRT.Interop.WindowNative.GetWindowHandle(lastMain), 0x0010, 0, 0);
                await Task.Delay(200);
                Check(!lastMain.UpdateSmokeClosed && MainWindow.LiveWindows.Count == 2 && session.Snapshot.Busy,
                    "concurrent second main close waits for first asynchronous retirement");
                retirement.SetResult(); await Until(() => MainWindow.LiveWindows.Count == 1);
                var core = lastMain.UpdateSmokeDock.Core!;
                await UntilAsync(async () => await core.ExecuteScriptAsync("document.body.innerText.includes('退出会停止后台更新任务')") == "true");
                Check(!lastMain.UpdateSmokeClosed && session.Snapshot.Phase == "downloading", "last main close warns before stopping background update");
                await ClickCore(core, "取消"); await Until(() => !lastMain.UpdateSmokeClosePending);
                backend.Progress.Report(79); ClientUpdateWindows.Show(); await WaitText("79%");
                Check(backend.Downloads == 1, "cancel last-main close preserves current download and restored progress");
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
            if (lastMain != null)
            {
                bool legacyReport = Environment.GetCommandLineArgs().Contains("--update-window-legacy-report-smoke");
                bool terminalObserved = false;
                // Both exit paths can stop the UI dispatcher before an awaited CDP
                // command resumes. Observe the real Closed event, after production
                // cleanup and LiveWindows removal, without initiating shutdown here.
                void ObserveTerminal(object sender, WindowEventArgs args)
                {
                    if (MainWindow.LiveWindows.Count != 0 || terminalObserved) return;
                    terminalObserved = true;
                    try
                    {
                        var state = session.Snapshot;
                        var work = (Task)typeof(ClientUpdateSession).GetField("_work", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
                        var terminal = new
                        {
                            processId = Environment.ProcessId, source = "last-main.Closed", legacyReport,
                            liveMainWindows = MainWindow.LiveWindows.Count, phase = state.Phase, busy = state.Busy,
                            workCompleted = work.IsCompletedSuccessfully, activeDownloads = Volatile.Read(ref backend.ActiveDownloads),
                            downloads = backend.Downloads, retiredDownloads = Volatile.Read(ref backend.RetiredDownloads),
                            updateOwnerReleased = ClientUpdateWindows.Current == null, updateClosed,
                            updateHwnd = handle.ToInt64(), updateHwndExists = IsWindow(handle), backend.Installs
                        };
                        File.WriteAllText(Path.Combine(output, "terminal-state.json"), JsonSerializer.Serialize(terminal));
                        Check(terminal.phase == "stopped" && !terminal.busy && terminal.workCompleted && terminal.activeDownloads == 0 &&
                            terminal.downloads == terminal.retiredDownloads,
                            "real last-main Closed observes stopped session and fully retired worker");
                        Check(terminal.updateOwnerReleased && terminal.updateClosed && !terminal.updateHwndExists,
                            "real last-main Closed observes update Closed, released owner and destroyed native HWND");
                        Check(backend.Checks >= 2 && backend.Downloads >= 3, "checks and retries reached controlled backend through real UI bridge");
                        // The diagnostic control retains the old post-CDP reporter;
                        // it must still fail if that continuation never runs.
                        if (!legacyReport)
                            File.WriteAllLines(Path.Combine(output, "result.txt"), checks.Append("UPDATE_WINDOW_PASSED"));
                    }
                    catch (Exception ex)
                    { Environment.ExitCode = 1; File.WriteAllText(Path.Combine(output, "result.txt"), string.Join("\n", checks) + "\nFAILED\n" + ex); }
                }
                lastMain.Closed += ObserveTerminal;
                lastMain.Activate(); SendMessage(WinRT.Interop.WindowNative.GetWindowHandle(lastMain), 0x0010, 0, 0);
                await UntilAsync(async () => await lastMain.UpdateSmokeDock.Core!.ExecuteScriptAsync("document.body.innerText.includes('退出会停止后台更新任务')") == "true");
                if (Environment.GetCommandLineArgs().Contains("--update-window-coordinated-exit-smoke"))
                {
                    // Explicit app exit while a normal close awaits consent and two
                    // main windows exist. It must settle the pending dialog safely.
                    var another = new MainWindow(smokeOnly: true); another.EnableUpdateCloseSmoke(); another.Activate();
                    await another.UpdateSmokeDock.FirstPaint.WaitAsync(TimeSpan.FromSeconds(30));
                    ClientUpdateWindows.Show(); await Click("退出应用…"); await Click("继续留在应用");
                    Check(MainWindow.LiveWindows.Count == 2 && session.Snapshot.Phase == "downloading", "cancel update-window app-exit confirmation preserves both main owners and worker");
                    another.Closed += ObserveTerminal;
                    File.WriteAllText(Path.Combine(output, "close-command-awaiting.txt"), "update-window confirmed app exit");
                    await Click("退出应用…"); await Click("确认退出应用");
                }
                else
                {
                    File.WriteAllText(Path.Combine(output, "close-command-awaiting.txt"), "ordinary last-main confirmed close");
                    await ClickCore(lastMain.UpdateSmokeDock.Core!, "关闭窗口");
                }
                File.WriteAllText(Path.Combine(output, "close-command-resumed.txt"), "post-CDP diagnostic continuation resumed");
                await Until(() => terminalObserved);
                if (legacyReport && Environment.ExitCode == 0)
                    File.WriteAllLines(Path.Combine(output, "result.txt"), checks.Append("UPDATE_WINDOW_PASSED"));
                return;
            }
            else await session.StopAsync();
            Check(!session.Snapshot.Busy,"true exit waits for active worker cancellation");
            Check(backend.Checks>=2 && backend.Downloads>=3,"checks and retries reached controlled backend through real UI bridge");
            checks.Add("UPDATE_WINDOW_PASSED"); File.WriteAllLines(Path.Combine(output,"result.txt"),checks);
            await ClientUpdateWindows.ShutdownAsync();
        }
        catch(Exception ex)
        {
            Environment.ExitCode=1; File.WriteAllText(Path.Combine(output,"result.txt"),string.Join("\n",checks)+"\nFAILED\n"+ex);
            // Failure may leave real main owners and their normal close consent
            // alive. Retire the fixture via coordinated shutdown, never count it
            // as success merely because Application.Exit was requested.
            await ClientRestart.ShutdownAsync();
        }
        finally { Application.Current.Exit(); }
    }
    private static async Task UntilAsync(Func<Task<bool>> predicate)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!await predicate())
        { if (watch.Elapsed.TotalSeconds > 20) throw new TimeoutException("Native asynchronous state timeout"); await Task.Delay(40); }
    }
}
#endif
