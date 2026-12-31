using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Shell.Helpers;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    internal static RuntimeSlotSnapshot CaptureRuntimeSlotSnapshot(MainWindow? window = null)
    {
        var windows = LiveWindows.Where(candidate => !candidate._closed).ToArray();
        var tabs = windows.SelectMany(candidate => candidate._tabs).Where(tab => !tab.Closed)
            .Select(tab => RootTab(tab) ?? tab).Distinct().ToArray();
        var scopedWindow = _settingsOwner is { _closed: false } owner ? owner : window is { _closed: false } ? window : windows.LastOrDefault();
        int windowSlots = scopedWindow?._tabs.Where(tab => !tab.Closed).Select(tab => RootTab(tab) ?? tab).Distinct().Count() ?? 0;
        return RuntimeSlotSnapshotStore.Publish(tabs.Length, windowSlots,
            tabs.Count(tab => !tab.Loaded && tab.FailureMessage == null), tabs.Count(tab => tab.FailureMessage != null));
    }

    internal static string RuntimeStatusSummary()
    {
        var snapshot = CaptureRuntimeSlotSnapshot();
        var tabs = LiveWindows.Where(w => !w._closed).SelectMany(w => w._tabs).Where(t => !t.Closed).ToArray();
        int pending = tabs.Sum(t => t.GmRequests.PendingRequestCount + t.CustomRequests.Values.Sum(h => h.PendingRequestCount));
        return snapshot.ActiveSlotCount == 0 ? "当前没有游戏卡槽" :
            $"{snapshot.ActiveSlotCount} 个卡槽 · 本窗口 {snapshot.WindowSlotCount} 个 · {snapshot.LoadingCount} 个加载中 · {snapshot.FailedCount} 个页面异常 · {pending} 个通信请求处理中";
    }

    internal async Task RunDiagnosticScenarioAsync()
    {
        if (!ClientLaunchContext.Current.Diagnostic) throw new InvalidOperationException("仅隔离诊断允许执行。");
        if (_heroTabs?.FirstPaint.IsCompletedSuccessfully != true)
            throw new IOException("主窗口显示前，标题栏应已完成准备。");
        bool settingsTerminalPrepared = _settingsWindow?.StartupSurfacesPainted == true;
        bool optionalWindowsDeferred = _sharedSettingsWindow == null && ClientUpdateWindows.Current == null;
        if (!optionalWindowsDeferred || _tabs.Any(tab => tab.HeaderSlot != null))
            throw new IOException("非关键设置、终端和更新视图应在首屏交互前保持延迟创建。");
        DiagnosticLog.Write("startup-stage", "settings-terminal=deferred; update=deferred");
        await _startupRestore.WaitAsync(TimeSpan.FromSeconds(60));
        int restoredTabs = _tabs.Count(t => t.RestoreRequested);
        int Number(string key, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(key), out int value) ? value : fallback;
        async Task ReadyAsync()
        {
            var wait = Stopwatch.StartNew();
            while (_tabs.Count == 0 || _tabs.Any(t => !t.Loaded))
            {
                if (_closed || _tabs.Any(t => t.FailureMessage != null) || wait.Elapsed.TotalSeconds > 30) throw new IOException("隔离启动页面未就绪。");
                await Task.Delay(100);
            }
        }
        await ReadyAsync();
        if (Environment.GetEnvironmentVariable("JND_DUAL_WINDOW_TEST") == "1")
            await ExerciseDualWindowPreferencesAsync();
        int count = Math.Clamp(Number("JND_TABS", 1), 1, 8);
        for (int i = _tabs.Count; i < count; i++) await CreateNewTabAsync("guanfu");
        await ReadyAsync();
        int frameCycles = Math.Clamp(Number("JND_FRAME_CYCLES", 0), 0, 1000);
        int windowCycles = Math.Clamp(Number("JND_WINDOW_CYCLES", 0), 0, 200);
        if (frameCycles > 0 || windowCycles > 0)
            await ExerciseFrameAndWindowLifecycleAsync(frameCycles, windowCycles, ReadyAsync);
        var pulses = new Dictionary<int, int>();
        int cycles = Math.Clamp(Number("JND_POPUP_CYCLES", 0), 0, 1000);
        if (cycles > 0)
        {
            var tab = _tabs[0];
            MainTabView.SelectedItem = tab.TabItem;
            async Task UntilAsync(Func<bool> condition)
            {
                var wait = Stopwatch.StartNew();
                while (!condition())
                {
                    if (_closed || wait.Elapsed.TotalSeconds > 15) throw new IOException("主窗口内渠道网页未达到预期状态。");
                    await Task.Delay(50);
                }
            }
            await tab.WebView.CoreWebView2.ExecuteScriptAsync("window.fixturePopup=window.open('','diagnostic-blank');");
            await UntilAsync(() => _popupTabs.Keys.Any(p => p.Ready.Task.IsCompletedSuccessfully && p.Ready.Task.Result));
            if (_popups.Presented != null) throw new IOException("空白辅助页遮挡了游戏。");
            await tab.WebView.CoreWebView2.ExecuteScriptAsync("fixturePopup.document.write('<html><body><form><input placeholder=authorization></form></body></html>');fixturePopup.document.close();");
            await UntilAsync(() => _popups.Presented != null);
            var page = _popups.Presented!;
            if (!ReferenceEquals(page.PresentationOwner, tab) ||
                page.View.CoreWebView2.Profile.ProfileName != tab.WebView.CoreWebView2.Profile.ProfileName ||
                await page.View.CoreWebView2.ExecuteScriptAsync("!!opener") != "true") throw new IOException("渠道子页面的归属、Profile 或 opener 丢失。");
            if (_tabs.Count > 1)
            {
                MainTabView.SelectedItem = _tabs[1].TabItem;
                if (_popups.Presented != null) throw new IOException("渠道子页面泄漏至另一个账号标签。");
                MainTabView.SelectedItem = tab.TabItem;
                if (!ReferenceEquals(_popups.Presented, page)) throw new IOException("切回账号后渠道子页面未恢复。");
            }
            page.Surface.CloseRequested?.Invoke();
            await UntilAsync(() => _popups.Count == 0);
            if (InlineBrowserHost.Children.Count != 0 || await tab.WebView.CoreWebView2.ExecuteScriptAsync("fixturePopup.closed") != "true")
                throw new IOException("返回后渠道子页面未完全释放。");
            DiagnosticLog.Write("diagnostic-inline-popup", "blankHidden=true; contentVisible=true; profile=true; opener=true; returnClosed=true; tabs=" + _tabs.Count);
            foreach (var entry in Core.Entries.EntriesManager.Entries)
            {
                await RunViewOperationAsync(tab, () => SwitchTabEntryCoreAsync(tab, entry.Id));
                if (_popups.Count != 0 || InlineBrowserHost.Children.Count != 0) throw new IOException("换服后仍保留旧渠道子页面。");
                await ReadyAsync();
                await tab.WebView.CoreWebView2.ExecuteScriptAsync("window.fixturePopup=window.open('https://web.sanguosha.com/auth','diagnostic-channel');");
                await UntilAsync(() => _popups.Presented != null);
                if (!ReferenceEquals(_popups.Presented!.PresentationOwner, tab)) throw new IOException("渠道网页归属错误。");
                var otherTabs = _tabs.Where(candidate => candidate != tab).ToDictionary(candidate => candidate, candidate => candidate.Muted);
                SetTabMuted(tab, true);
                if (!tab.WebView.CoreWebView2.IsMuted || !_popups.Presented.View.CoreWebView2.IsMuted ||
                    otherTabs.Any(pair => pair.Key.Muted != pair.Value || pair.Key.WebView.CoreWebView2.IsMuted != pair.Value))
                    throw new IOException("单标签静音影响了其他标签，或渠道子页面未同步。");
                if (otherTabs.Count > 0)
                {
                    foreach (var other in otherTabs.Keys) SetTabMuted(other, false);
                    tab.WebView.CoreWebView2.IsMuted = false;
                    tab.WebView.CoreWebView2.IsMuted = true;
                    BtnMuteAll_Click(BtnMuteAll, new());
                    if (!PartiallyMuted || tab.WebView.CoreWebView2.IsMuted || _popups.Presented.View.CoreWebView2.IsMuted ||
                        otherTabs.Keys.Any(other => !other.WebView.CoreWebView2.IsMuted))
                        throw new IOException("混合静音状态未按标签逐个反转。");
                    BtnMuteAll_Click(BtnMuteAll, new());
                    if (!tab.WebView.CoreWebView2.IsMuted || otherTabs.Keys.Any(other => other.WebView.CoreWebView2.IsMuted))
                        throw new IOException("两次静音切换未恢复各标签的状态。");
                }
                SetTabMuted(tab, false);
                BtnMuteAll_Click(BtnMuteAll, new());
                if (!_allMuted || _tabs.Any(candidate => !candidate.WebView.CoreWebView2.IsMuted) || !_popups.Presented.View.CoreWebView2.IsMuted)
                    throw new IOException("全体静音未覆盖当前窗口全部标签和子页面。");
                BtnMuteAll_Click(BtnMuteAll, new());
                if (_allMuted || _tabs.Any(candidate => candidate.WebView.CoreWebView2.IsMuted) || _popups.Presented.View.CoreWebView2.IsMuted)
                    throw new IOException("取消全体静音后仍有标签或子页面静音。");
                DiagnosticLog.Write("diagnostic-channel-popup", "entry=" + entry.Id + "; inline=true; singleMute=true; windowMute=true");
            }
            await RunViewOperationAsync(tab, () => SwitchTabEntryCoreAsync(tab, "guanfu"));
            await ReadyAsync();
            SetTabMuted(tab, true);
            await RunViewOperationAsync(tab, () => RecreateTabWebViewAsync(tab));
            await ReadyAsync();
            if (!tab.WebView.CoreWebView2.IsMuted) throw new IOException("WebView 重建后丢失单标签静音状态。");
            RequestWebUrlForTab(tab, "qq");
            var attempt = _authorizationAttempt ?? throw new IOException("隔离授权会话没有初始化。");
            await EnsureWebSheetRetirementAsync();
            await WebViewEnvironmentManager.Shared.InitializeShellAsync(WebSheetWebView);
            var authorization = WebSheetWebView.CoreWebView2;
            AttachAuthorizationController(tab, attempt, authorization, _webSheetSubscriptions);
            if (!authorization.IsMuted) throw new IOException("打开官方授权页时未继承标签静音状态。");
            var authorizationPopup = await _popups.OpenAsync(attempt, authorization, "diagnostic-web-mute", false, child =>
            {
                AttachAuthorizationController(tab, attempt, child.View.CoreWebView2, child.Subscriptions);
                return Task.CompletedTask;
            }, attempt.Token);
            if (!authorizationPopup.View.CoreWebView2.IsMuted) throw new IOException("官方授权弹窗未继承标签静音状态。");
            SetTabMuted(tab, false);
            if (authorization.IsMuted || authorizationPopup.View.CoreWebView2.IsMuted) throw new IOException("取消单标签静音后官方授权页仍然静音。");
            BtnMuteAll_Click(BtnMuteAll, new());
            if (!authorization.IsMuted || !authorizationPopup.View.CoreWebView2.IsMuted) throw new IOException("全体静音未覆盖官方授权页和弹窗。");
            BtnMuteAll_Click(BtnMuteAll, new());
            CloseWebSheet();
            await _webSheetRetirement;
            DiagnosticLog.Write("diagnostic-authorization-mute", "singleMute=true; windowMute=true; viewRecreated=true");
        }
        for (int i = 0; i < cycles; i++)
        {
            var tab = _tabs[0];
            await tab.WebView.CoreWebView2.ExecuteScriptAsync("window.fixturePopup=window.open('https://web.sanguosha.com/auth','diagnostic-auth');");
            var deadline = Stopwatch.StartNew();
            while (_popups.Count == 0 && deadline.Elapsed.TotalSeconds < 10) await Task.Delay(50);
            if (_popups.Count != 1) throw new IOException("授权弹窗未创建。");
            if (i % 10 == 9)
            {
                // Navigate the parent while its child page still exists.
                await CloseTabPagesAsync(tab);
                await RunViewOperationAsync(tab, () => { tab.Loaded = false; tab.WebView.CoreWebView2.Reload(); return Task.CompletedTask; });
                await ReadyAsync();
            }
            else await tab.WebView.CoreWebView2.ExecuteScriptAsync("fixturePopup.close();");
            while (_popups.Count > 0 && deadline.Elapsed.TotalSeconds < 15) await Task.Delay(50);
            if (_popups.Count != 0) throw new IOException("授权弹窗未释放。");
            DiagnosticLog.Write("diagnostic-popup", $"cycle={i + 1}; closed=true");
        }
        int seconds = Math.Clamp(Number("JND_SECONDS", 8), 1, 7200);
        int reopenCount = 0;
        var watch = Stopwatch.StartNew();
        int samples = 0;
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            await Task.Delay(1000);
            samples++;
            if (_processFailures > 0) throw new IOException("出现非预期浏览器进程故障。");
            MainTabView.SelectedItem = _tabs[samples / 10 % _tabs.Count].TabItem;
            if (samples % 5 != 0) continue;
            foreach (var tab in _tabs)
            {
                int pulse = int.Parse(await tab.WebView.CoreWebView2.ExecuteScriptAsync("window.fixturePulses"));
                if (pulse <= pulses.GetValueOrDefault(tab.Slot)) throw new IOException("后台心跳停止。");
                pulses[tab.Slot] = pulse;
            }
            await SamplePerformanceAsync();
            DiagnosticLog.Write("diagnostic-heartbeat", JsonSerializer.Serialize(pulses));
            if (samples % 30 == 0 && count > 1 && Environment.GetEnvironmentVariable("JND_REOPEN") == "1")
            {
                var retiring = _tabs[^1]; int slot = retiring.Slot;
                CloseTab(retiring, createReplacement: false);
                await retiring.CloseCompletion.Task.WaitAsync(TimeSpan.FromSeconds(15));
                await CreateNewTabAsync("guanfu", restoreSlot: slot);
                await ReadyAsync(); pulses.Remove(slot); reopenCount++;
                DiagnosticLog.Write("diagnostic-reopen", $"cycle={reopenCount}; slot={slot}; tabs={_tabs.Count}");
            }
        }
        File.WriteAllText(Path.Combine(ClientLaunchContext.Current.DataRoot, "diagnostic-result.json"), JsonSerializer.Serialize(new
        {
            passed = true, pid = Environment.ProcessId, ClientLaunchContext.Current.SessionId, count, restoredTabs,
            displaySlots = _tabs.Select(tab => tab.DisplaySlot).ToArray(), cycles, frameCycles, windowCycles, seconds,
            startupMs = _startupMilliseconds, _processFailures, _recoveries, reopenCount,
            splashReadyMs = StartupHandoffMilliseconds,
            runtime = _tabs[0].BrowserEnvironment?.BrowserVersionString,
            compatibility = ClientLaunchContext.Current.Compatibility,
            gpu = WebViewEnvironmentManager.Shared.HardwareAccelerationEnabled,
            settingsTerminalPrepared, preparedWindowsHidden = optionalWindowsDeferred,
            startupSurfacePolicy = "main-menu-settings-terminal-update=deferred"
        }));
    }

    private async Task ExerciseDualWindowPreferencesAsync()
    {
        // Isolated fixture pages have no real game engine. Drive the same document
        // bridge and account reports used by production WebView2 pages.
        const string uid = "fixture-account";
        const string page = "https://web.sanguosha.com/x/pc/fixture.html";
        const string setting = "JSON.parse(localStorage.getItem('jnd:settings')||'{}').voicePhrases";
        async Task WaitForAsync(Func<Task<bool>> condition)
        {
            var clock = Stopwatch.StartNew();
            while (!await condition())
            {
                if (clock.Elapsed.TotalSeconds > 15) throw new IOException("双窗口启动或偏好同步超时。");
                await Task.Delay(30);
            }
        }
        async Task BindAsync(TabModel tab, bool seed)
        {
            var core = tab.WebView.CoreWebView2;
            tab.Loaded = false;
            core.Navigate(page);
            await WaitForAsync(() => Task.FromResult(tab.Loaded && core.Source == page));
            string token = tab.RuntimeReportToken = Guid.NewGuid().ToString("N");
            string script = "window.__JND_REPORT_TOKEN=" + JsonSerializer.Serialize(token) + ";" +
                (seed ? "localStorage.setItem('jnd:settings','{\"voicePhrases\":false}');" : "") +
                "window.__JND={saveSettings(v){localStorage.setItem('jnd:settings',JSON.stringify(v));return true}};" +
                Core.Scripting.AccountPreferenceScript.Install + "\n__jndPrefs.start();" +
                "window.chrome.webview.postMessage({type:'account-identity',documentToken:window.__JND_REPORT_TOKEN," +
                "userId:'" + uid + "',nickname:'双开验证',slot:" + tab.Slot + "});";
            await core.ExecuteScriptAsync("(()=>{" + script + "})()");
            await WaitForAsync(() => Task.FromResult(PreferenceDocuments.GetValueOrDefault(token)?.Snapshot != null));
        }
        var first = _tabs[0];
        await BindAsync(first, true);
        var other = new MainWindow(_core, first.EntryId, first.ProviderId);
        MainWindow? transferred = null;
        try
        {
            await other.ShowPreparedAsync();
            var second = other._tabs.Single();
            await WaitForAsync(() => Task.FromResult(second.Loaded));
            await BindAsync(second, false);
            var a = first.WebView.CoreWebView2;
            var b = second.WebView.CoreWebView2;
            if (first.Slot == second.Slot || a.Profile.ProfileName == b.Profile.ProfileName)
                throw new IOException("双开窗口共用了登录空间。");
            await WaitForAsync(async () => await b.ExecuteScriptAsync(setting) == "false");
            await b.ExecuteScriptAsync("window.__JND.saveSettings({voicePhrases:true})");
            await WaitForAsync(async () => await a.ExecuteScriptAsync(setting) == "true");
            await a.ExecuteScriptAsync("window.__JND.saveSettings({voicePhrases:false})");
            await WaitForAsync(async () => await b.ExecuteScriptAsync(setting) == "false");
            if (PreferenceDocuments.Values.Count(d => d.Uid == uid && d.CanClaim) != 1)
                throw new IOException("同一账号的自动领取执行窗口数量错误。");
            int slot = second.Slot;
            other.SetTabMuted(second, true);
            await other.TransferTabAsync(second);
            transferred = LiveWindows.Single(w => !w._closed && w._tabs.Any(t => t.Slot == slot));
            var restored = transferred._tabs.Single();
            await WaitForAsync(() => Task.FromResult(restored.Loaded));
            if (restored.IdentityUid != uid || !restored.WebView.CoreWebView2.IsMuted ||
                !second.CloseCompletion.Task.IsCompletedSuccessfully)
                throw new IOException("拖出窗口时账号、槽位或静音状态未恢复。");
            await BindAsync(restored, false);
            await WaitForAsync(async () => await restored.WebView.CoreWebView2.ExecuteScriptAsync(setting) == "false");
            DiagnosticLog.Write("diagnostic-dual-window", "profile=isolated; preferences=bidirectional; claimOwner=one; transfer=true");
        }
        finally
        {
            if (transferred != null) await transferred.CloseForRestartAsync();
            if (!other._closed) await other.CloseForRestartAsync();
        }
    }

    private async Task ExerciseFrameAndWindowLifecycleAsync(int frameCycles, int windowCycles, Func<Task> ready)
    {
        var tab = _tabs[0];
        MainTabView.SelectedItem = tab.TabItem;
        async Task UntilAsync(Func<bool> condition)
        {
            var clock = Stopwatch.StartNew();
            while (!condition()) { if (_closed || clock.Elapsed.TotalSeconds > 15) throw new IOException("iframe 生命周期测试超时。"); await Task.Delay(25); }
        }
        for (int cycle = 0; cycle < frameCycles; cycle++)
        {
            var core = tab.WebView.CoreWebView2;
            await core.ExecuteScriptAsync("window.testFrame=document.createElement('iframe');testFrame.src='https://web.sanguosha.com/x/pc/frame.html';document.body.appendChild(testFrame);");
            await UntilAsync(() => tab.FrameUrls.Values.Count(u => u.Contains("frame.html", StringComparison.Ordinal)) >= 2);
            await core.ExecuteScriptAsync("window.testNested=document.createElement('iframe');testNested.src='https://web.sanguosha.com/x/pc/frame.html';testFrame.contentDocument.body.appendChild(testNested);");
            await UntilAsync(() => tab.FrameUrls.Values.Count(u => u.Contains("frame.html", StringComparison.Ordinal)) >= 3);
            if (cycle % 3 == 0)
            {
                await core.ExecuteScriptAsync("testFrame.src='https://web.sanguosha.com/x/pc/frame.html?replace=1';");
                await UntilAsync(() => tab.Frames.Count <= 2);
            }
            await core.ExecuteScriptAsync("testFrame.remove();testFrame=null;testNested=null;");
            await UntilAsync(() => tab.Frames.Count <= 1);
            if (cycle % 10 == 9)
            {
                await RunViewOperationAsync(tab, () => { tab.Loaded = false; core.Reload(); return Task.CompletedTask; });
                await ready();
            }
            DiagnosticLog.Write("diagnostic-frame-cycle", $"cycle={cycle + 1}; remaining={tab.Frames.Count}");
        }
        var presenter = AppWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter;
        for (int cycle = 0; cycle < windowCycles; cycle++)
        {
            presenter?.Maximize(); await Task.Delay(120);
            presenter?.Restore(); await Task.Delay(120);
            presenter?.Minimize(); await Task.Delay(120);
            presenter?.Restore(); await Task.Delay(120);
            ToggleFullScreen(); await Task.Delay(120); ToggleFullScreen(); await Task.Delay(120);
            for (int i = 0; i < _tabs.Count; i++) { MainTabView.SelectedItem = _tabs[i].TabItem; await Task.Delay(20); }
            if (_processFailures != 0) throw new IOException("窗口状态切换出现浏览器进程故障。");
            DiagnosticLog.Write("diagnostic-window-cycle", $"cycle={cycle + 1}; tabs={_tabs.Count}");
        }
        AppWindow.Move(new(-20000, -20000));
    }
}
