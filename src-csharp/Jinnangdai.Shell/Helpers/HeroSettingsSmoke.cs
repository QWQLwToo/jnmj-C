#if DEBUG
using System.Reflection;
using System.Text.Json;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics.Imaging;
using Windows.Storage;

namespace Jinnangdai.Shell.Helpers;

// A real WinUI/WebView test. The caller supplies an isolated JND_DATA_ROOT.
internal static class HeroSettingsSmoke
{
    // Flush completed assertions so an unmanaged host failure cannot erase earlier evidence.
    private sealed class CheckpointReport(string path) : List<string>
    {
        public new void Add(string entry) { base.Add(entry); File.WriteAllLines(path, this); }
    }
    internal static async Task RunAsync()
    {
        string root = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
        if (!File.Exists(Path.Combine(root, ".diagnostic-sandbox"))) throw new InvalidOperationException("Isolated smoke directory required");
        string output = Path.Combine(root, "report"); Directory.CreateDirectory(output);
        var report = new CheckpointReport(Path.Combine(output, "checkpoints.txt"));
        SettingsWindow? window = null;
        MainWindow? main = null;
        Action? restorePointer = null;
        try
        {
            var settings = new SettingsService(Path.Combine(root, "settings.json"));
            typeof(SettingsService).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, settings);
            if (Environment.GetEnvironmentVariable("JND_HERO_LOADING_ONLY") == "1")
            {
                main = new MainWindow(smokeOnly: true); main.SetSmokeTabs(2);
                main.AppWindow.MoveAndResize(new(-20000, -20000, 800, 800)); main.AppWindow.Show(false);
                await main.VerifyHeroLoadingMotionAsync(settings, report, output);
                report.Add("HERO_LOADING_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_HERO_QR_ONLY") == "1")
            {
                main = new MainWindow(smokeOnly: true); main.SetSmokeTabs(2);
                var work = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(main.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
                main.AppWindow.MoveAndResize(new(work.X + 24, work.Y + 24, Math.Min(1550, work.Width - 48), Math.Min(950, work.Height - 48)));
                main.Activate();
                var qrSurface = (HeroWebSurface)typeof(MainWindow).GetField("_heroTabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main)!;
                await qrSurface.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
                await main.VerifyHeroMainStatesAsync(report, output, useDesktopPointer: false);
                report.Add("HERO_QR_ONLY_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_HERO_OPERATIONS_ONLY") == "1")
            {
                await UiOperationSmoke.RunAsync(root, settings, report);
                report.Add("HERO_SETTINGS_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_SYSTEM_MENU_SMOKE") == "1")
            {
                await SystemMenuSmoke.RunAsync(output);
                report.Add("HERO_SETTINGS_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_SUPPLEMENTAL_ACCEPTANCE") == "1")
            {
                await SupplementalAcceptanceSmoke.RunAsync(root, report);
                report.Add("HERO_SETTINGS_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_HERO_TOOLTIP_ONLY") == "1")
            {
                main = new MainWindow(smokeOnly: true);
                main.AppWindow.MoveAndResize(new(-20000, -20000, 1800, 900)); main.AppWindow.Show(false);
                var dock = (HeroWebSurface)typeof(MainWindow).GetField("_heroTabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main)!;
                async Task Until(Func<Task<bool>> condition)
                {
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    while (!await condition()) { if (elapsed.Elapsed.TotalSeconds > 10) throw new Exception("Isolated tooltip lifecycle timed out"); await Task.Delay(25); }
                }
                HeroOverlayWindow? Current() => (HeroOverlayWindow?)typeof(MainWindow).GetField("_heroOverlay", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main);
                await Until(async () => dock.Core != null && await dock.Core.ExecuteScriptAsync("Boolean(document.querySelector('[aria-label=\"更多功能\"]'))") == "true");
                async Task Move(string script)
                {
                    string point = await dock.Core!.ExecuteScriptAsync(script);
                    await dock.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", point); await Task.Delay(100);
                }
                for (int cycle = 0; cycle < 3; cycle++)
                {
                    await Move("({type:'mouseMoved',x:400,y:160})");
                    await Move("(()=>{const r=document.querySelector('[aria-label=\"更多功能\"]').getBoundingClientRect();return {type:'mouseMoved',x:r.left+r.width/2,y:r.top+r.height/2}})()");
                    await Until(async () => Current() is { IsShown: true } tooltip && await tooltip.Surface.Core!.ExecuteScriptAsync("document.querySelector('[role=tooltip]')?.textContent.includes('更多功能')===true") == "true");
                    var shown = Current()!;
                    await Move("({type:'mouseMoved',x:400,y:160})");
                    await Until(() => Task.FromResult(!shown.IsShown));
                    await dock.Core!.ExecuteScriptAsync("document.querySelector('[aria-label=\"更多功能\"]').click()");
                    await Until(async () => Current() is { IsShown: true } menu && await menu.Surface.Core!.ExecuteScriptAsync("document.body.innerText.includes('脚本与插件管理')") == "true");
                    Current()!.Dispose();
                    report.Add("TOOLTIP cycle=" + cycle + ": virtual pointer opens/closes actual HeroUI Tooltip; More menu replaces lease; rehover works");
                }
                report.Add("TOOLTIP_ONLY_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_HERO_PREPARED_ONLY") == "1")
            {
                // Keep an owner alive when replacing standalone settings; WinUI
                // shuts down the dispatcher after its final HWND closes.
                main = new MainWindow(smokeOnly: true); main.SetSmokeTabs(2);
                main.AppWindow.Move(new(-20000, -20000)); main.AppWindow.Show(false);
                var mainTabs = (HeroWebSurface)typeof(MainWindow).GetField("_heroTabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main)!;
                var mainShow = main.ShowPreparedAsync();
                await mainTabs.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
                // A slow account controller must not keep a painted shell offscreen.
                await mainShow.WaitAsync(TimeSpan.FromSeconds(5));
                report.Add("MAIN visible after title bar paint with no game browser initialized");
                window = new SettingsWindow(); window.PrepareHeroOpen();
                var preparedOnly = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                // Explicit intent while the first paint is guaranteed pending:
                // stale speculative expiration must not close this HWND.
                if (preparedOnly.FirstPaint.IsCompleted) throw new Exception("Cold settings fixture already painted");
                window.ShowHeroSettings();
                typeof(SettingsWindow).GetMethod("OnHeroPrepareExpired", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [null, new object()]);
                if ((bool)typeof(SettingsWindow).GetField("_closed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!)
                    throw new Exception("Stale expiry retired explicit open before FirstPaint");
                var preparedWait = System.Diagnostics.Stopwatch.StartNew();
                while (preparedOnly.Core == null || await preparedOnly.Core.ExecuteScriptAsync("Boolean(document.querySelector('.setting-card'))") != "true")
                { if (preparedWait.Elapsed.TotalSeconds > 10) throw new Exception("Prepared-only settings timeout"); await Task.Delay(25); }
                window.ShowHeroSettings();
                await preparedOnly.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
                for (int attempt = 0; !window.AppWindow.IsShownInSwitchers && attempt < 100; attempt++) await Task.Delay(25);
                // This mode checks preloading/resource ownership only. Physical
                // caption dragging remains in the full native interaction run.
                if (preparedOnly.Core!.IsSuspended) throw new Exception("Intent-prepared settings did not resume on show");
                typeof(SettingsWindow).GetMethod("OnHeroPrepareExpired", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [null, new object()]);
                if (!window.AppWindow.IsVisible || preparedOnly.Core == null) throw new Exception("Stale cache timer closed visible settings");
                await HeroPreloadSmoke.VerifyTerminalAsync(window, report);
                report.Add("SETTINGS deterministic cold explicit intent before FirstPaint survives stale speculative expiry; repeated open joins the same surface.");
                window.CloseFromOwner();
                window = new SettingsWindow(); window.PrepareHeroOpen(startup: true);
                var cached = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                await cached.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
                window.CompleteStartupPreparation();
                var suspendWait = System.Diagnostics.Stopwatch.StartNew();
                while (cached.Core?.IsSuspended != true && suspendWait.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(50);
                if (window.AppWindow.IsVisible || cached.Core == null || !cached.Core.IsSuspended)
                    throw new Exception("Startup settings must retain a hidden, suspended prepared WebView");
                typeof(SettingsWindow).GetMethod("OnHeroPrepareExpired", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [null, new object()]);
                if (cached.Core == null) throw new Exception("Stale speculative expiry discarded startup settings");
                window.ShowHeroSettings();
                if (!window.AppWindow.IsVisible || cached.Core.IsSuspended) throw new Exception("Prepared settings failed to resume");
                window.CloseFromOwner();
                if (cached.Core != null) throw new Exception("Owner exit did not release prepared settings");
                window = null;
                report.Add("PREPARED startup settings: hidden/suspended; stale expiry ignored; same surface resumes; owner exit releases WebView");
                var getSettings = typeof(MainWindow).GetMethod("GetSettingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var shared = (SettingsWindow)getSettings.Invoke(main, [false, false])!;
                await shared.WaitForHeroPaintAsync().WaitAsync(TimeSpan.FromSeconds(25));
                var sharedSurface = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shared)!;
                var second = new MainWindow(smokeOnly: true); second.SetSmokeTabs(2);
                second.AppWindow.Move(new(-20000, -20000)); second.AppWindow.Show(false);
                var first = main; main = second;
                if (!ReferenceEquals(shared, getSettings.Invoke(second, [false, false]))) throw new Exception("Multiple main windows allocated duplicate settings");
                first.Close();
                if (sharedSurface.Core == null) throw new Exception("Closing the previous settings owner discarded the shared surface");
                await shared.PrepareHeroTerminalAsync().WaitAsync(TimeSpan.FromSeconds(25));
                var terminal = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroTerminalSurface", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(shared)!;
                var hide = typeof(SettingsWindow).GetMethod("HideOrCloseHeroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var expire = typeof(SettingsWindow).GetMethod("OnHeroIdleExpired", BindingFlags.Instance | BindingFlags.NonPublic)!;
                hide.Invoke(shared, null);
                shared.ShowHeroSettings();
                expire.Invoke(shared, [null, new object()]);
                if (!shared.AppWindow.IsVisible || sharedSurface.Core == null || terminal.Core == null)
                    throw new Exception("Stale idle callback retired reopened settings");
                hide.Invoke(shared, null);
                var hiddenSince = typeof(SettingsWindow).GetField("_heroHiddenSince", BindingFlags.Instance | BindingFlags.NonPublic)!;
                hiddenSince.SetValue(shared, System.Diagnostics.Stopwatch.GetTimestamp() - 91 * System.Diagnostics.Stopwatch.Frequency);
                expire.Invoke(shared, [null, new object()]);
                if (sharedSurface.Core != null || terminal.Core != null)
                    throw new Exception("Idle retirement retained settings or terminal controller");
                var replacement = (SettingsWindow)getSettings.Invoke(main, [false, false])!;
                if (ReferenceEquals(shared, replacement)) throw new Exception("Idle retirement retained the shared settings owner");
                await replacement.WaitForHeroPaintAsync().WaitAsync(TimeSpan.FromSeconds(25));
                replacement.ShowHeroSettings();
                if (!replacement.AppWindow.IsVisible) throw new Exception("Settings did not reopen after idle retirement");
                replacement.CloseFromOwner();
                report.Add("SHARED two main windows reuse settings; quick reopen survives stale expiry; idle expiry releases settings and terminal; fresh settings reopens");
                foreach (bool motion in new[] { false, true })
                {
                    settings.Update(s => s.UiAnimationsEnabled = motion);
                    await HeroPreloadSmoke.VerifySplashAsync(report, output);
                }
                await HeroPreloadSmoke.VerifyUpdateAsync(report);
                report.Add("PREPARED_ONLY_PASSED"); return;
            }
            if (Environment.GetEnvironmentVariable("JND_HERO_MOTION_ONLY") == "1")
            {
                main = new MainWindow(smokeOnly: true);
                main.SetSmokeTabs(2);
                var work = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(main.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
                main.AppWindow.MoveAndResize(new(work.X + 24, work.Y + 24, Math.Min(1550, work.Width - 48), Math.Min(950, work.Height - 48)));
                main.Activate();
                await main.VerifyHeroMotionAsync(report, output);
                report.Add("HERO_MOTION_PASSED"); return;
            }
            if (int.TryParse(Environment.GetEnvironmentVariable("JND_HERO_LONG_IDLE_SECONDS"), out int longIdleSeconds))
            {
                main = new MainWindow(smokeOnly: true); main.SetSmokeTabs(2);
                main.AppWindow.MoveAndResize(new(40, 40, 1500, 900)); main.Activate();
                await main.VerifyHeroLongIdleAsync(report, output, longIdleSeconds);
                report.Add("LONG_IDLE_PASSED"); return;
            }
            var vault = new CredentialStore(Path.Combine(root, "vault.json"));
            vault.Set("guanfu", "private-account-fixture", "private-password-fixture", "锦囊测试昵称", "fixture-uid", verified: true);
            var plugins = new PluginStore(Path.Combine(root, "plugins"));
            string script = Path.Combine(root, "fixture.js"); await File.WriteAllTextAsync(script, "window.fixture=true;");
            await plugins.InstallAsync(script);
            var coldSettings = System.Diagnostics.Stopwatch.StartNew();
            var marketStore = new MarketplaceInstallStore(Path.Combine(root, "market.json"));
            window = new SettingsWindow(vault, plugins, marketStore);
            var defaultSize = window.AppWindow.Size;
            report.Add($"DEFAULT settings physical={defaultSize.Width}x{defaultSize.Height}");
            window.AppWindow.MoveAndResize(new(100, 100, 1120, 800)); window.Activate();
            var surface = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            async Task<JsonElement> Eval(string code)
            {
                if (surface.Core == null) return JsonSerializer.SerializeToElement(false);
                using var document = JsonDocument.Parse(await surface.Core.ExecuteScriptAsync(code));
                return document.RootElement.Clone();
            }
            async Task Wait(string expression)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (watch.Elapsed.TotalSeconds < 25)
                { if ((await Eval("Boolean(" + expression + ")")).ValueKind == JsonValueKind.True) return; await Task.Delay(100); }
                throw new Exception("UI timeout: " + expression + "; " + (surface.Core == null ? "WebView not initialized" : await surface.Core.ExecuteScriptAsync("document.body.innerText")));
            }
            async Task Click(string text)
            {
                await Wait("[...document.querySelectorAll('button')].some(b=>b.textContent.trim()===" + JsonSerializer.Serialize(text) + ")");
                bool found = (await Eval("(()=>{const b=[...document.querySelectorAll('button')].find(b=>b.textContent.trim()===" + JsonSerializer.Serialize(text) + ");if(!b)return false;b.click();return true;})()" )).GetBoolean();
                if (!found) throw new Exception("Button missing: " + text);
            }
            async Task Capture(string name)
            {
                await Task.Delay(150);
                using var stream = File.Create(Path.Combine(output, name + ".png"));
                using var random = stream.AsRandomAccessStream();
                await surface.Core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, random);
            }
            await Wait("document.querySelector('.setting-card')");
            report.Add("READY real HeroUI Card + Pro Sidebar");
            await Wait("document.querySelector('.window-dock .caption-controls button')");
            if (!(await Eval("document.querySelectorAll('.dock-mark').length===1 && !document.querySelector('.brand img,.page-icon') && [...document.querySelectorAll('.settings-sidebar .sidebar__menu-item')].every(n=>n.querySelectorAll('.sidebar__menu-icon').length<=1)")).GetBoolean()) throw new Exception("Settings contains duplicate decorative icons");
            report.Add("BRANDING one dock logo; no repeated page/brand logo; each Pro sidebar category has at most one navigation icon");
            report.Add("DOCK settings: Pro Navbar and HeroUI caption controls ready; cold=" + coldSettings.ElapsedMilliseconds + "ms");
            bool settingsOnly = Environment.GetEnvironmentVariable("JND_HERO_SETTINGS_ONLY") == "1";
            if (!settingsOnly)
            {
                await HeroNativeSmoke.DragAsync(window, surface);
                report.Add("DRAG actual OS mouse press/move/release moved settings HWND");
            }
            else report.Add("DRAG_UNVERIFIED settings-only run uses CDP/DOM input, not physical caption dragging");
            var monitor = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(window.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
            window.AppWindow.MoveAndResize(new(monitor.X + 20, monitor.Y + 20, Math.Min(monitor.Width - 40, 1800), Math.Min(monitor.Height - 40, 1000)));
            await Task.Delay(200); await Capture("settings-general");
            await Eval("[...document.querySelectorAll('button')].find(b=>b.textContent.trim()==='说明').focus()");
            await Click("说明");
            await Wait("document.querySelector('[role=dialog]')?.contains(document.activeElement) && document.activeElement?.textContent.includes('设置说明')");
            // Send the focused document the same key event even if an unrelated
            // foreground HWND owns OS focus during this isolated smoke.
            await Eval("document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',code:'Escape',bubbles:true,cancelable:true}))");
            await Wait("!document.querySelector('[role=dialog]') && document.activeElement?.textContent.trim()==='说明'");
            report.Add("SETTINGS_HELP Escape closes the HeroUI Popover, removes its dialog and restores trigger focus in the native window");
            await VerifyBackgroundPixelsAsync(root, report);
            await Click("打开外观设置"); await Wait("document.querySelector('h1')?.textContent==='界面与主题'");
            report.Add("COMMAND native button invoked from collapsed backing model");
            var backingPanel = (StackPanel)typeof(SettingsWindow).GetField("ContentPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var progressFixture = new ProgressBar { Minimum = 10, Maximum = 90, Value = 37 };
            var noticeFixture = new InfoBar { IsOpen = true, Title = "隔离状态提示", Message = "状态同步验证", Severity = InfoBarSeverity.Warning };
            var stateFixture = new StackPanel { Tag = "hero-card" };
            stateFixture.Children.Add(new TextBlock { Text = "动态反馈验证" }); stateFixture.Children.Add(new TextBlock { Text = "临时测试数据" });
            stateFixture.Children.Add(progressFixture); stateFixture.Children.Add(noticeFixture); backingPanel.Children.Add(stateFixture);
            typeof(SettingsWindow).GetMethod("PublishHeroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            await Wait("document.querySelector('.setting-progress [role=progressbar][aria-valuenow=\"37\"],.setting-progress[role=progressbar][aria-valuenow=\"37\"]') && document.querySelector('.notice.alert--warning')");
            await Wait("document.querySelector('.notice .alert__title')?.textContent==='隔离状态提示'");
            progressFixture.Value = 68; progressFixture.Minimum = 20; progressFixture.Maximum = 120;
            noticeFixture.Severity = InfoBarSeverity.Error; noticeFixture.Title = "状态已变化";
            await Wait("document.querySelector('.setting-progress[aria-valuenow=\"68\"][aria-valuemin=\"20\"][aria-valuemax=\"120\"]') && document.querySelector('.notice.alert--danger .alert__title')?.textContent==='状态已变化'");
            progressFixture.IsIndeterminate = true; noticeFixture.Message = "仅保留标题";
            await Wait("!document.querySelector('.setting-progress').hasAttribute('aria-valuenow') && document.querySelector('.notice .alert__description')?.textContent==='仅保留标题'");
            noticeFixture.Message = "";
            await Wait("document.querySelector('.notice .alert__title') && !document.querySelector('.notice .alert__description')");
            noticeFixture.IsOpen = false;
            await Wait("!document.querySelector('.notice')");
            backingPanel.Children.Remove(stateFixture);
            report.Add("FEEDBACK actual HeroUI ProgressBar value/range/indeterminate and Alert title/message/severity/open track native changes");
            // The genuine Select opens a React Aria list box and dispatches the existing setting handler.
            await Eval("document.querySelector('.select__trigger').click()"); await Wait("document.querySelector('[role=option]')");
            await Eval("[...document.querySelectorAll('[role=option]')].find(n=>n.textContent.includes('深色')).click()");
            await Wait("document.documentElement.classList.contains('dark')");
            if (settings.Current.UiThemeMode != "Dark") throw new Exception("Theme was not persisted");
            await Capture("settings-dark"); report.Add("THEME Select -> native persistence -> dark rendering");
            var coverage = new List<object>();
            static object Describe(SettingsWebProjection.Node node) => new
            {
                node.kind, node.text, node.heading, node.disabled, node.min, node.max, node.options,
                children = node.children?.Select(Describe).ToArray()
            };
            foreach (string section in new[] { "General", "Appearance", "Accounts", "Experimental", "Plugins", "Performance", "Permissions", "Updates", "Experiments" })
            {
                await Eval("window.__sectionPaint=[];window.__observeSection=true;requestAnimationFrame(function sample(){if(!window.__observeSection)return;const grid=document.querySelector('.settings-grid');const frame=document.querySelector('.settings-frame');window.__sectionPaint.push(!!frame&&getComputedStyle(frame).backgroundColor!=='rgba(0, 0, 0, 0)'&&(!grid||getComputedStyle(grid).opacity==='1'));requestAnimationFrame(sample)})");
                window.NavigateToSection(section); await Task.Delay(250);
                if (!(await Eval("window.__observeSection=false;window.__sectionPaint.length>0&&window.__sectionPaint.every(Boolean)")).GetBoolean())
                    throw new Exception("Settings background or content became transparent during section change: " + section);
                if ((string)typeof(SettingsWindow).GetField("_currentSection", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)! != section) throw new Exception("Hidden backing navigation changed section: " + section);
                var projection = (SettingsWebProjection)typeof(SettingsWindow).GetField("_heroProjection", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                var sectionPanel = (StackPanel)typeof(SettingsWindow).GetField("ContentPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                coverage.Add(new { section, nodes = projection.Read(sectionPanel).Select(Describe).ToArray(),
                    rendered = await Eval("[...document.querySelectorAll('.settings-content button,.settings-content input,.settings-content [role=combobox],.settings-content [role=switch]')].map(n=>({role:n.getAttribute('role')||n.tagName.toLowerCase(),label:n.getAttribute('aria-label')||n.textContent?.trim(),disabled:n.matches(':disabled,[aria-disabled=true]')}))") });
                if ((await Eval("document.body.innerText.includes('加载失败：')")).GetBoolean()) throw new Exception("Section failed: " + section);
                if ((await Eval("document.querySelector('main').scrollWidth>document.querySelector('main').clientWidth+2")).GetBoolean()) throw new Exception("Horizontal overflow: " + section);
                report.Add("SECTION " + section);
            }
            window.NavigateToSection("Performance");
            const string weakNetworkSwitch = "document.querySelector('[role=switch][aria-label=\"弱网自动模式\"]')";
            await Wait(weakNetworkSwitch);
            await Eval(weakNetworkSwitch + ".click()");
            for (int attempt = 0; settings.Current.WeakNetworkAutoModeEnabled && attempt < 50; attempt++) await Task.Delay(20);
            if (settings.Current.WeakNetworkAutoModeEnabled || new SettingsService(Path.Combine(root, "settings.json")).Current.WeakNetworkAutoModeEnabled)
                throw new Exception("Weak network automatic mode switch did not persist");
            await Wait(weakNetworkSwitch + "?.checked===false");
            await Eval(weakNetworkSwitch + ".click()");
            for (int attempt = 0; !settings.Current.WeakNetworkAutoModeEnabled && attempt < 50; attempt++) await Task.Delay(20);
            if (!settings.Current.WeakNetworkAutoModeEnabled || !new SettingsService(Path.Combine(root, "settings.json")).Current.WeakNetworkAutoModeEnabled)
                throw new Exception("Weak network automatic mode switch did not restore its default");
            report.Add("WEAK_NETWORK automatic mode toggles through Performance and persists both states");
            await File.WriteAllTextAsync(Path.Combine(output, "coverage-inventory.json"), JsonSerializer.Serialize(coverage, new JsonSerializerOptions { WriteIndented = true }));
            window.NavigateToSection("Experimental"); await Wait("document.querySelector('.viewport-settings .select__trigger')");
            await Eval("document.querySelector('.viewport-settings .select__trigger').click()"); await Wait("document.querySelector('[role=option]')");
            await Eval("[...document.querySelectorAll('[role=option]')].find(n=>n.textContent.includes('手动调整')).click()");
            await Wait("document.querySelector('.viewport-manual input.number-field__input')");
            if (settings.Current.GameViewportHandlesVisible) throw new Exception("Entering manual mode changed the adjustment frame preference");
            await Eval("document.querySelector('.viewport-manual .actions button:first-child').click()");
            await Wait("document.querySelector('.viewport-manual .actions button:first-child').textContent.includes('隐藏调整框')");
            await Task.Delay(350);
            await Eval("(()=>{const input=document.querySelector('.viewport-manual input.number-field__input');input.focus();input.select()})()");
            await surface.Core!.CallDevToolsProtocolMethodAsync("Input.insertText", "{\"text\":\"87\"}");
            await Task.Delay(100); await Eval("document.querySelector('.viewport-manual input.number-field__input').blur()"); await Task.Delay(150);
            await Wait("document.querySelector('.viewport-manual input.number-field__input').value==='87'");
            if (Math.Abs(settings.Current.ExperimentalGameViewportScale - .87) > .001) throw new Exception("Manual scale input was not persisted");
            double? previewedScale = null;
            void CapturePreview(double scale) => previewedScale = scale;
            settings.ExperimentalGameViewportScalePreviewed += CapturePreview;
            try
            {
                var thumb = await Eval("(()=>{const r=document.querySelector('.viewport-manual .slider__thumb').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
                double dragX = thumb.GetProperty("x").GetDouble(), dragY = thumb.GetProperty("y").GetDouble();
                await surface.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mouseMoved", x = dragX, y = dragY, button = "none", buttons = 0 }));
                await surface.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mousePressed", x = dragX, y = dragY, button = "left", buttons = 1, clickCount = 1 }));
                await surface.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mouseMoved", x = dragX + 30, y = dragY, button = "left", buttons = 1 }));
                await Task.Delay(100);
                double livePreview = double.Parse((await Eval("document.querySelector('.viewport-manual input[type=range]').value")).GetString()!, System.Globalization.CultureInfo.InvariantCulture);
                if (previewedScale is null || Math.Abs(settings.Current.ExperimentalGameViewportScale - .87) > .001 ||
                    Math.Abs(livePreview / 100 - previewedScale.Value) > .011)
                    throw new Exception("Slider drag did not preview the game scale before saving: " +
                        JsonSerializer.Serialize(new { previewedScale, livePreview, persisted = settings.Current.ExperimentalGameViewportScale }));
                await surface.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new { type = "mouseReleased", x = dragX + 30, y = dragY, button = "left", buttons = 0, clickCount = 1 }));
                await Task.Delay(150);
                if (Math.Abs(settings.Current.ExperimentalGameViewportScale - livePreview / 100) > .001)
                    throw new Exception("Slider drag did not persist its final value");
            }
            finally { settings.ExperimentalGameViewportScalePreviewed -= CapturePreview; }

            await Eval("document.querySelector('.viewport-manual .actions button:first-child').click()");
            await Task.Delay(100);
            if (settings.Current.GameViewportHandlesVisible) throw new Exception("Hiding the adjustment frame was not persisted");
            await Eval("document.querySelector('.viewport-manual .actions button:first-child').click()");
            await Task.Delay(100);
            if (!settings.Current.GameViewportHandlesVisible) throw new Exception("Showing the adjustment frame was not persisted");
            var reopenedViewport = new SettingsService(Path.Combine(root, "settings.json")).Current;
            if (reopenedViewport.GameViewportMode != Jinnangdai.Common.Models.GameViewportMode.Manual ||
                Math.Abs(reopenedViewport.ExperimentalGameViewportScale - settings.Current.ExperimentalGameViewportScale) > .001 ||
                !reopenedViewport.GameViewportHandlesVisible)
                throw new Exception("Manual mode, slider value, and frame visibility did not read back after reopening");
            await Click("详情");
            await Wait("[...document.querySelectorAll('[role=dialog]')].some(node => /\\d{1,2}:\\d{2}:\\d{2}/.test(node.textContent))");
            await Click("详情");
            await Capture("settings-viewport"); report.Add("VIEWPORT manual mode shows adjustment frame; slider drag previews before commit; scale and frame visibility read back after reopening");
            surface.Post(new { type = "toast", text = "界面验证提示", error = false });
            await Wait("document.querySelector('.toast')");
            await Task.Delay(450);
            if (!(await Eval("(()=>{const b=document.querySelector('.toast').getBoundingClientRect();return b.left>=0&&b.right<=innerWidth&&b.right>=innerWidth-32&&b.bottom<=innerHeight&&b.top>innerHeight/2})()")).GetBoolean()) throw new Exception("Settings toast is not at bottom end: " + await Eval("({width:innerWidth,height:innerHeight,toast:document.querySelector('.toast').getBoundingClientRect().toJSON()})"));
            await Capture("settings-toast"); report.Add("NOTIFICATION settings actual HeroUI Toast at bottom end");
            window.NavigateToSection("Accounts"); await Wait("document.querySelector('.account-card')");
            if ((await Eval("/private-account-fixture|private-password-fixture/.test(document.documentElement.outerHTML)")).GetBoolean()) throw new Exception("Secret rendered in shell UI");
            int login = 0; window.RequestOpenAccountInNewTab += (entry, account) => { if (entry == "guanfu" && account == "private-account-fixture") login++; };
            await Click("登录"); await Task.Delay(100); if (login != 1) throw new Exception("Credential routing failed");
            await Capture("settings-accounts"); report.Add("VAULT nickname only; opaque login id routed exactly once");
            await Eval("document.querySelector('[aria-label*=删除]').click()"); await Wait("document.querySelector('[role=dialog]')");
            string dialogId = (string)typeof(SettingsWindow).GetField("_heroDialogId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            if (string.IsNullOrEmpty(dialogId)) throw new Exception("Confirmation has no operation token");
            await Eval("window.chrome.webview.postMessage({action:'dialog',id:'stale-reply',result:'primary'})");
            await Task.Delay(100);
            if (!(await Eval("Boolean(document.querySelector('[role=dialog]'))")).GetBoolean() || vault.ListSummaries("guanfu").Count != 1) throw new Exception("Stale dialog reply was accepted");
            report.Add("DIALOG stale id ignored; active confirmation and fixture vault preserved");
            await Click("取消"); await Wait("!document.querySelector('[role=dialog]')");
            if (vault.ListSummaries("guanfu").Count != 1) throw new Exception("Cancel deleted credentials");
            report.Add("MODAL HeroUI confirmation cancellation preserved vault");
            for (int index = 0; index < 50; index++) vault.Set("guanfu", "bulk-fixture-" + index, "bulk-password", "批量昵称 " + index, "bulk-uid-" + index, verified: true);
            window.NavigateToSection("General"); window.NavigateToSection("Accounts");
            await Wait("document.querySelectorAll('.account-card').length===24");
            await Click("加载更多账号"); await Wait("document.querySelectorAll('.account-card').length===48");
            await Eval("document.querySelector('[aria-label=\"搜索账号昵称或渠道\"] input, input[aria-label=\"搜索账号昵称或渠道\"]').focus()");
            await surface.Core.CallDevToolsProtocolMethodAsync("Input.insertText", "{\"text\":\"不存在的昵称\"}");
            await Wait("document.body.innerText.includes('没有匹配的账号') && !document.querySelector('.account-card')");
            await Click("清除搜索"); await Wait("document.querySelector('.account-card')");
            if ((await Eval("/bulk-password|bulk-fixture-/.test(document.documentElement.outerHTML)")).GetBoolean()) throw new Exception("Bulk vault leaked secret account fields");
            for (int index = 0; index < 50; index++) vault.Remove("guanfu", "bulk-fixture-" + index);
            report.Add("VAULT 51 verified fixtures paged 24 -> 48; search empty/reset; secret fields excluded");
            window.NavigateToSection("Plugins"); await Wait("document.querySelector('.plugin-card')");
            await Click("新增脚本");
            await Wait("document.querySelector('[role=dialog] input[type=file]') && document.querySelector('[role=dialog] input[type=url]')");
            await Click("取消"); await Wait("!document.querySelector('[role=dialog]')");
            report.Add("PLUGIN install modal exposes local file drop zone and HTTPS link");
            await Eval("document.querySelector('.plugin-card button').click()"); await Wait("document.querySelector('[role=dialog]')");
            await Click("关闭"); await Wait("!document.querySelector('[role=dialog]')");
            if (plugins.ListSummaries().Count() != 1) throw new Exception("Plugin management cancellation removed fixture");
            report.Add("PLUGIN management actual HeroUI Modal; cancellation preserved installed script");
            await Click("新增脚本");
            await Wait("document.querySelector('[role=dialog] input[type=file]')");
            await Eval("""
                (() => {
                  const input = document.querySelector('[role=dialog] input[type=file]');
                  const data = new DataTransfer();
                  data.items.add(new File(['window.uploadFixture=true;\n/*', 'x'.repeat(70000), '*/'], 'chunked-fixture.user.js'));
                  input.files = data.files;
                  input.dispatchEvent(new Event('change', { bubbles: true }));
                })()
                """);
            await Wait("document.querySelector('.drop-zone__label').textContent==='chunked-fixture.user.js'");
            await Click("安装本地脚本");
            await Wait("!document.querySelector('[role=dialog]') && document.body.innerText.includes('chunked-fixture.user')");
            var importRoot = Path.Combine(root, ".tmp", "plugin-import");
            if (!Directory.Exists(importRoot) || Directory.EnumerateFileSystemEntries(importRoot).Any() || !plugins.ListSummaries().Any(plugin => plugin.Id == "chunked-fixture"))
                throw new Exception("Chunked launch fixture was not installed or left temporary files");
            report.Add("PLUGIN file picker input -> multiple upload chunks -> installation and temporary cleanup");
            window.NavigateToSection("General");
            await Wait("document.querySelector('.settings-details [data-slot=accordion-trigger][aria-expanded=false]')");
            await Eval("document.querySelector('.settings-details [data-slot=accordion-trigger]').click()");
            await Wait("document.querySelector('.settings-details [data-slot=accordion-trigger][aria-expanded=true]')");
            await Eval("document.querySelector('.settings-details [data-slot=accordion-trigger]').click()");
            await Wait("document.querySelector('.settings-details [data-slot=accordion-trigger][aria-expanded=false]')");
            report.Add("DISCLOSURE native initial collapse and HeroUI expand/collapse synchronized");
            window.NavigateToSection("Plugins"); await Wait("document.querySelector('.plugin-card')");
            await Click("插件市场");
            await Wait("document.querySelector('[aria-label=\"锦囊袋插件市场\"]')");
            await Wait("[...document.querySelectorAll('button')].filter(b=>b.textContent.trim()==='应用并重载…').length===1");
            if (!(await Eval("!document.querySelector('[aria-label=\"搜索市场插件\"]') && ![...document.querySelectorAll('button')].some(b=>b.textContent.trim()==='检查插件更新') && ![...document.querySelectorAll('.market-list button')].some(b=>b.textContent.trim()==='应用并重载…')")).GetBoolean())
                throw new Exception("Market still contains duplicate reload/update controls or search");
            marketStore.UpdateCatalog("1.8.4", new Dictionary<string, MarketplaceCatalogEntry>
            { ["fixture-market"] = new("市场同步验证", "2.0.0", "隔离验证插件", false) });
            await Wait("document.querySelector('.market-entry')?.textContent.includes('市场同步验证')");
            await Eval("[...document.querySelectorAll('.market-entry button')].find(b=>b.textContent.trim()==='安装').click()");
            await Wait("document.querySelector('.market-entry')?.textContent.includes('已启用')");
            await Wait("[...document.querySelectorAll('.market-entry button')].filter(b=>b.textContent.trim()==='更新').length===1");
            if (!marketStore.Read().Plugins["fixture-market"].Installed) throw new Exception("Market installation was not persisted");
            await Eval("document.querySelector('.market-entry input[role=switch]').click()");
            await Wait("document.querySelector('.market-entry')?.textContent.includes('已停用')");
            if (!marketStore.Read().Plugins["fixture-market"].Installed || marketStore.Read().Plugins["fixture-market"].Enabled)
                throw new Exception("Market disable removed installation or lost its state");
            marketStore.SetEnabled("fixture-market", true);
            await Wait("document.querySelector('.market-entry input[role=switch]')?.checked===true");
            await Eval("[...document.querySelectorAll('.market-entry button')].find(b=>b.textContent.trim()==='卸载').click()");
            await Wait("document.querySelector('.market-entry')?.textContent.includes('未安装')");
            if (marketStore.Read().Plugins["fixture-market"].Installed) throw new Exception("Market uninstall was not persisted");
            if ((await Eval("Boolean(document.querySelector('[aria-label=\"启用插件市场\"]'))")).GetBoolean())
                throw new Exception("Market must be available without a feature toggle");
            await Capture("settings-plugins");
            marketStore.SetInstalled("fixture-market", true);
            marketStore.UpdateCatalog("1.8.5", new Dictionary<string, MarketplaceCatalogEntry>
            { ["fixture-next"] = new("新版市场插件", "1.0.0", "由新版锦囊袋新增", false) });
            await Wait("document.querySelectorAll('.market-entry').length===1 && document.querySelector('.market-entry')?.textContent.includes('新版市场插件')");
            marketStore.UpdateCatalog("1.8.4", new Dictionary<string, MarketplaceCatalogEntry>
            { ["fixture-market"] = new("市场同步验证", "2.0.0", "旧页面目录", true) });
            await Click("已安装");
            await Wait("document.querySelector('.market-entry')?.textContent.includes('市场同步验证') && document.querySelector('.market-entry')?.textContent.includes('当前目录未提供此插件')");
            if (!marketStore.Read().Plugins["fixture-market"].Installed)
                throw new Exception("Catalog removal erased the previous installation");
            await Wait("[...document.querySelectorAll('button')].filter(b=>b.textContent.trim()==='应用并重载…').length===1");
            await Click("插件市场");
            await Wait("document.querySelectorAll('.market-entry').length===1 && document.querySelector('.market-entry')?.textContent.includes('新版市场插件')");
            await Capture("settings-market-updated");
            await Click("已安装");
            report.Add("MARKET install/disable/enable/uninstall persisted; updated catalog adds/removes visible plugins; one shared reload control and no global update/search");
            // Put the bottom edge at the work-area boundary so external docking cannot fit.
            var display = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(window.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
            window.AppWindow.MoveAndResize(new(display.X + 40, display.Y, Math.Min(display.Width - 80, 1120), display.Height));
            await Click("运行终端"); await Wait("document.querySelector('.terminal')");
            if (typeof(SettingsWindow).GetField("_heroTerminalSurface", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window) != null)
                throw new Exception("Inline terminal created an unused docked WebView");
            window.AppWindow.MoveAndResize(new(display.X + 40, display.Y + 20, Math.Min(display.Width - 80, 1120), Math.Min(480, display.Height / 3)));
            await Wait("document.querySelector('.settings-frame')?.dataset.terminal==='docked'");
            // AppWindow.IsVisible also describes the offscreen 64x64 preheater;
            // join real readiness before measuring the final DWM placement.
            await window.PrepareHeroTerminalAsync().WaitAsync(TimeSpan.FromSeconds(25));
            await Task.Delay(200);
            var terminalDock = (SettingsTerminalDock)typeof(SettingsWindow).GetField("_statusDock", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var ownerBox = SettingsTerminalDock.VisibleBounds(window); var terminalBox = SettingsTerminalDock.VisibleBounds(terminalDock.Window);
            int terminalGap = terminalBox.Y - ownerBox.Y - ownerBox.Height;
            if (Math.Abs(terminalGap) > 1 || Math.Abs(terminalBox.X - ownerBox.X) > 1 || Math.Abs(terminalBox.Width - ownerBox.Width) > 1) throw new Exception("Terminal visible bounds not flush: " + terminalGap);
            report.Add("TERMINAL visible DWM seam=" + terminalGap + " physical pixels");
            window.AppWindow.MoveAndResize(new(display.X + 40, display.Y, Math.Min(display.Width - 80, 1120), display.Height));
            await Wait("document.querySelector('.terminal')");
            report.Add("TERMINAL inline -> external dock -> inline without closing");
            double ratio = (await Eval("document.querySelector('.terminal').getBoundingClientRect().height / document.querySelector('.settings-frame').getBoundingClientRect().height")).GetDouble();
            if (Math.Abs(ratio - .35) > .01) throw new Exception("Terminal ratio: " + ratio);
            report.Add("TERMINAL inline35%=" + ratio); await Capture("settings-terminal");
            for (int index = 0; index < 600; index++) Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("terminal-fixture", "terminal-batch-" + index, level: index % 10 == 0 ? Jinnangdai.Common.Diagnostics.DiagnosticLevel.Warning : Jinnangdai.Common.Diagnostics.DiagnosticLevel.Info);
            await Wait("document.querySelector('.terminal-output').innerText.includes('terminal-batch-599')");
            if ((await Eval("document.querySelectorAll('.terminal-output p').length>400")).GetBoolean()) throw new Exception("Terminal render history is unbounded");
            await Click("暂停");
            Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("terminal-fixture", "terminal-hold-marker", level: Jinnangdai.Common.Diagnostics.DiagnosticLevel.Warning);
            await Task.Delay(900);
            if ((await Eval("document.querySelector('.terminal-output').innerText.includes('terminal-hold-marker')")).GetBoolean()) throw new Exception("Paused terminal kept consuming output");
            await Click("继续"); await Wait("document.querySelector('.terminal-output').innerText.includes('terminal-hold-marker')");
            await Eval("(()=>{const level=document.querySelector('select[aria-label=按级别筛选]');level.value='WARN';level.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await Wait("[...document.querySelectorAll('.terminal-output p[data-level]')].every(p=>p.dataset.level==='WARN')");
            await Eval("document.querySelector('input[aria-label=\"筛选终端输出\"]').focus()");
            await surface.Core.CallDevToolsProtocolMethodAsync("Input.insertText", "{\"text\":\"terminal-hold-marker\"}");
            await Wait("document.querySelectorAll('.terminal-output p').length===1");
            await Click("清屏"); await Wait("!document.querySelector('.terminal-output').innerText.includes('terminal-hold-marker')");
            report.Add("TERMINAL 600 log burst bounded <=400; pause/resume/error filter/query/clear verified");
            foreach (int width in new[] { 480, 683, 1366 })
            {
                window.AppWindow.ResizeClient(new(width, Math.Min(display.Height - 80, 740))); await Task.Delay(300);
                if ((await Eval("document.querySelector('.settings-frame').scrollWidth>innerWidth+2")).GetBoolean()) throw new Exception("Frame overflow at " + width);
                report.Add("RESPONSIVE " + width);
            }
            main = new MainWindow(smokeOnly: true); main.SetSmokeTabs(3);
            main.AppWindow.MoveAndResize(new(100, 100, 1200, 800)); main.Activate();
            var mainSurface = (HeroWebSurface)typeof(MainWindow).GetField("_heroTabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main)!;
            async Task<JsonElement> TabEval(string code)
            {
                if (mainSurface.Core == null) return JsonSerializer.SerializeToElement(false);
                using var document = JsonDocument.Parse(await mainSurface.Core.ExecuteScriptAsync(code)); return document.RootElement.Clone();
            }
            var tabWait = System.Diagnostics.Stopwatch.StartNew();
            while ((await TabEval("document.querySelectorAll('[role=tab]').length===3")).ValueKind != JsonValueKind.True)
            { if (tabWait.Elapsed.TotalSeconds > 20) throw new Exception("Hero tabs not rendered"); await Task.Delay(100); }
            if (settingsOnly) { report.Add("SETTINGS_ONLY_PASSED"); return; }
            window.CloseFromOwner(); await Task.Delay(150); window = null;
            if (surface.Core != null) throw new Exception("Settings WebView not disposed on close");
            main.SetSmokeTabs(1); await Task.Delay(100);
            await HeroNativeSmoke.DragAsync(main, mainSurface,
                "(()=>{const view=document.querySelector('.tabs__list-container__scroller').getBoundingClientRect(),tab=document.querySelector('[role=tab]').getBoundingClientRect();if(view.right-tab.right<20)throw Error('No blank tab area');return {x:(tab.right+view.right)/2,y:view.top+view.height/2}})()", width: 1800);
            report.Add("DRAG main blank tabstrip: actual OS mouse moved HWND");
            await HeroNativeSmoke.DoubleClickAsync(main, mainSurface); await HeroNativeSmoke.DoubleClickAsync(main, mainSurface);
            report.Add("DRAG main caption: actual double click maximized and restored");
            await HeroNativeSmoke.DragAsync(main, mainSurface, "(()=>{const r=document.querySelector('.dock-brand').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            report.Add("DRAG main brand empty caption: actual OS mouse moved HWND");
            // The outer resize grip remains an OS resize target; available blank caption begins below it.
            await HeroNativeSmoke.DragAsync(main, mainSurface, "({x:innerWidth/2,y:3})", width: 1800, resizeTop: true);
            report.Add("RESIZE native top border: actual OS mouse resized while preserving bottom and width");
            await HeroNativeSmoke.DragAsync(main, mainSurface, "({x:innerWidth/2,y:10})", width: 1800);
            await HeroNativeSmoke.DragAsync(main, mainSurface, "({x:innerWidth/2,y:61})", width: 1800);
            report.Add("DRAG main upper/lower Dock padding: actual OS mouse moved HWND");
            main.AppWindow.Resize(new(1800, 900)); main.SetSmokeTabs(3); await Task.Delay(250);
            await HeroNativeSmoke.ClickAsync(main, mainSurface, "(()=>{const tab=document.querySelectorAll('[role=tab]')[1],r=tab.querySelector('.tab-slot').getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;if(document.elementFromPoint(x,y)?.closest('[role=tab]')!==tab)throw Error('Target tab is outside visible scroller');return {x,y}})()");
            if (!(await TabEval("document.querySelectorAll('[role=tab]')[1].getAttribute('aria-selected')==='true'")).GetBoolean()) throw new Exception("Native caption regions swallowed a real tab click");
            report.Add("DRAG exclusions: actual OS click selected tab without moving window");
            await mainSurface.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9,\"modifiers\":2}");
            await mainSurface.Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await Task.Delay(100);
            if (!(await TabEval("document.querySelectorAll('[role=tab]')[2].getAttribute('aria-selected')==='true'")).GetBoolean()) throw new Exception("Ctrl+Tab did not select next tab");
            settings.Update(s => s.TabActionLayout = "Inline"); await Task.Delay(150);
            if (!(await TabEval("document.querySelectorAll('.tab-inline-close').length===3")).GetBoolean()) throw new Exception("Inline tab actions not projected");
            await HeroNativeSmoke.ClickAsync(main, mainSurface, "(()=>{const r=document.querySelector('[role=tab][aria-selected=true] .tab-inline-close').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            await Task.Delay(150);
            if (!(await TabEval("document.querySelectorAll('[role=tab]').length===2")).GetBoolean()) throw new Exception("Inline close did not close selected tab");
            settings.Update(s => s.TabActionLayout = "Grouped"); main.SetSmokeTabs(3); await Task.Delay(150);
            if (!(await TabEval("!document.querySelector('.tab-inline-close') && Boolean(document.querySelector('.active-tab-actions'))")).GetBoolean()) throw new Exception("Grouped tab actions not restored");
            await TabEval("document.querySelectorAll('[role=tab]')[1].click()"); await Task.Delay(100);
            report.Add("TABS Ctrl+Tab keyboard; Inline actual OS close; Grouped default restored");
            await main.VerifyHeroMainStatesAsync(report, output);
            restorePointer = await HeroNativeSmoke.MovePointerAsync(main, mainSurface, "({x:innerWidth/2,y:160})");
            await TabEval("document.querySelectorAll('[role=tab]')[1].click()"); await Task.Delay(150);
            if (!(await TabEval("document.querySelectorAll('[role=tab]')[1].getAttribute('aria-selected')==='true'")).GetBoolean()) throw new Exception("Tab selection failed");
            async Task<HeroOverlayWindow> WaitOverlay(string role = "menu")
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.Elapsed.TotalSeconds < 20)
                {
                    var overlay = (HeroOverlayWindow?)typeof(MainWindow).GetField("_heroOverlay", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main);
                    if (overlay is { IsShown: true } && overlay.Surface.Core != null && await overlay.Surface.Core.ExecuteScriptAsync("Boolean(document.querySelector('[role=" + role + "]'))") == "true")
                    {
                        await Task.Delay(350);
                        if (overlay.IsShown && ReferenceEquals(overlay, typeof(MainWindow).GetField("_heroOverlay", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main))) return overlay;
                    }
                    await Task.Delay(100);
                }
                throw new Exception("Independent overlay did not render: " + role);
            }
            async Task<HeroOverlayWindow> OpenTimed(string kind, string expected, string expression)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                await TabEval(expression);
                while (watch.Elapsed.TotalSeconds < 10)
                {
                    var overlay = (HeroOverlayWindow?)typeof(MainWindow).GetField("_heroOverlay", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main);
                    if (overlay is { IsShown: true } && overlay.Surface.Core != null && await overlay.Surface.Core.ExecuteScriptAsync("document.body.innerText.includes(" + JsonSerializer.Serialize(expected) + ")") == "true")
                    { report.Add("LATENCY " + kind + "=" + watch.ElapsedMilliseconds + "ms"); return overlay; }
                    await Task.Delay(10);
                }
                throw new Exception("Timed menu did not open: " + kind);
            }
            async Task Choose(HeroOverlayWindow overlay, string text)
            {
                using var result = JsonDocument.Parse(await overlay.Surface.Core!.ExecuteScriptAsync("(()=>{const n=[...document.querySelectorAll('[role=menuitem]')].find(n=>n.textContent.includes(" + JsonSerializer.Serialize(text) + "));if(!n)return false;setTimeout(()=>n.click(),25);return true})()"));
                if (!result.RootElement.GetBoolean()) throw new Exception("Menu item missing: " + text + "; shown=" + overlay.IsShown + "; DOM=" + await overlay.Surface.Core.ExecuteScriptAsync("document.body.innerText"));
                await Task.Delay(250);
            }
            await TabEval("document.querySelector('[aria-label=\"当前标签操作\"]').click()");
            var menu = await WaitOverlay();
            if (mainSurface.Height != 64) throw new Exception("Menu expanded the Dock WebView");
            using (var metrics = JsonDocument.Parse(await menu.Surface.Core!.ExecuteScriptAsync("({height:innerHeight,panel:document.querySelector('.dock-menu-popover').offsetHeight,content:document.querySelector('[role=menu]').scrollHeight})")))
            {
                report.Add("MENU geometry=" + metrics.RootElement);
                if (metrics.RootElement.GetProperty("height").GetDouble() < 180 || metrics.RootElement.GetProperty("height").GetDouble() - metrics.RootElement.GetProperty("panel").GetDouble() > 14)
                    throw new Exception("Menu is clipped or has unused host space: " + metrics.RootElement);
            }
            using (var file = File.Create(Path.Combine(output, "tabs-menu.png")))
            using (var random = file.AsRandomAccessStream()) await menu.Surface.Core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, random);
            await Choose(menu, "向左移动");
            if (!(await TabEval("document.querySelector('[role=tab]').getAttribute('aria-selected')==='true'")).GetBoolean()) throw new Exception("Tab reorder failed");
            await TabEval("document.querySelector('[aria-label=\"当前标签操作\"]').click()");
            await Choose(await WaitOverlay(), "静音此标签");
            if (!(await TabEval("Boolean(document.querySelector('[aria-label=\"取消标签静音\"]'))")).GetBoolean()) throw new Exception("Tab mute failed");
            report.Add("TABS actual selection/reorder/mute; independent HeroUI menu; Dock stays 64 DIP");
            await TabEval("document.querySelector('.tab-channel').click()");
            var channels = await WaitOverlay();
            string channelText = await channels.Surface.Core!.ExecuteScriptAsync("document.body.innerText");
            if (!channelText.Contains("扫码登录") || !channelText.Contains("网页登录")) throw new Exception("Channel groups missing");
            using (var file = File.Create(Path.Combine(output, "channels-menu.png")))
            using (var random = file.AsRandomAccessStream()) await channels.Surface.Core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, random);
            using (var panel = JsonDocument.Parse(await channels.Surface.Core!.ExecuteScriptAsync("document.querySelector('.dock-menu-popover').getBoundingClientRect().toJSON()"))) HeroNativeSmoke.CheckRegion(channels, panel.RootElement);
            await HeroNativeSmoke.CaptureAsync(main, Path.Combine(output, "desktop-channels-dark.png"));
            if (await channels.Surface.Core!.ExecuteScriptAsync("document.documentElement.classList.contains('dark') && getComputedStyle(document.documentElement).backgroundColor==='rgba(0, 0, 0, 0)' && document.querySelectorAll('[role=menuitem]').length===7") != "true")
                throw new Exception("Channel root is not a compact themed category menu");
            await Choose(channels, "快捷扫码登录"); var qrChannels = await WaitOverlay();
            if (!ReferenceEquals(channels.Surface, qrChannels.Surface)) throw new Exception("Submenu recreated its WebView");
            if (await qrChannels.Surface.Core!.ExecuteScriptAsync("document.body.innerText.includes('WeGame - QQ') && document.body.innerText.includes('WeGame - 微信') && document.querySelectorAll('[role=menuitem]').length===10") != "true")
                throw new Exception("QR category is incomplete");
            using (var file = File.Create(Path.Combine(output, "channels-qr.png")))
            using (var random = file.AsRandomAccessStream()) await qrChannels.Surface.Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, random);
            await Choose(qrChannels, "返回渠道选择");
            await Choose(await WaitOverlay(), "官方网页登录"); var webChannels = await WaitOverlay();
            if (await webChannels.Surface.Core!.ExecuteScriptAsync("document.body.innerText.includes('Steam 网页登录') && document.querySelectorAll('[role=menuitem]').length===8") != "true")
                throw new Exception("Web category is incomplete");
            webChannels.Dispose();
            var fastChannel = await OpenTimed("warm-channel", "快捷扫码登录", "document.querySelector('.tab-channel').click()");
            string staleRevision = (string)typeof(HeroOverlayWindow).GetField("_revision", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(channels)!;
            await fastChannel.Surface.Core!.ExecuteScriptAsync("window.chrome.webview.postMessage(" + JsonSerializer.Serialize(new { action = "overlay.close", overlayId = staleRevision }) + ")");
            await Task.Delay(50);
            if (!fastChannel.IsShown) throw new Exception("Stale popup lease closed its replacement");
            report.Add("LIFETIME old popup close ignored after pooled host reuse");
            fastChannel.Dispose();
            await TabEval("document.querySelector('[aria-label=\"更多功能\"]').click()");
            await Choose(await WaitOverlay(), "脚本与插件管理");
            report.Add("DROPDOWNS compact WinUI-style channel categories -> QR/web submenus -> back; dark opaque surround; More command invoked");
            var pluginSettings = (SettingsWindow?)typeof(MainWindow).GetField("_settingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main);
            if (pluginSettings == null || !pluginSettings.AppWindow.IsVisible ||
                typeof(SettingsWindow).GetField("_currentSection", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(pluginSettings) as string != "Plugins")
                throw new Exception("Plugin settings command did not open the Plugins section");
            pluginSettings.CloseFromOwner();
            main.Activate();
            await Task.Delay(150);
            await HeroNativeSmoke.ClickAsync(main, mainSurface,
                "(()=>{const r=document.querySelector('[aria-label=\"所有标签页与最近关闭\"]').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            var history = await WaitOverlay();
            await history.Surface.Core!.ExecuteScriptAsync("(()=>{const input=document.querySelector('input[type=search]');input.focus();Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(input,'不存在的昵称');input.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await Task.Delay(200);
            if (await history.Surface.Core.ExecuteScriptAsync("document.body.innerText.includes('未找到匹配的账号')") != "true") throw new Exception("HeroUI tab search missing empty state");
            history.Dispose();
            report.Add("DROPDOWNS open tab list and nickname/channel search use independent HeroUI menu");
            main.Activate();
            await TabEval("(()=>{window.__tooltipProbe=[];const original=window.chrome.webview.postMessage.bind(window.chrome.webview);window.chrome.webview.postMessage=m=>{if(window.__tooltipProbe.length<100)window.__tooltipProbe.push(m);original(m)};for(const type of ['pointerover','pointerout','focusin','focusout'])document.addEventListener(type,e=>{if(window.__tooltipProbe.length<100)window.__tooltipProbe.push({event:type,label:e.target.getAttribute?.('aria-label')})},true)})()");
            await HeroNativeSmoke.ClickAsync(main, mainSurface, "(()=>{const r=document.querySelector('[role=tab][aria-selected=true] .tab-nick').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            await HeroNativeSmoke.MovePointerAsync(main, mainSurface, "(()=>{const r=document.querySelector('[aria-label=\"更多功能\"]').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
            HeroOverlayWindow tooltip;
            try { tooltip = await WaitOverlay("tooltip"); }
            catch { report.Add("TOOLTIP failure probe=" + await TabEval("({messages:window.__tooltipProbe,hover:[...document.querySelectorAll(':hover')].map(n=>n.getAttribute('aria-label')||n.tagName),focus:document.activeElement?.getAttribute('aria-label')})")); throw; }
            using (var geometry = JsonDocument.Parse(await tooltip.Surface.Core!.ExecuteScriptAsync("(()=>{const t=document.querySelector('[role=tooltip]'),r=document.createRange();r.selectNodeContents(t);const b=r.getBoundingClientRect(),p=t.getBoundingClientRect(),s=getComputedStyle(t);return {height:innerHeight,content:t.offsetHeight,scroll:t.scrollHeight,panelTop:p.top,panelBottom:p.bottom,maxHeight:s.maxHeight,lineHeight:s.lineHeight,padding:s.padding,inline:t.getAttribute('style'),text:document.body.innerText,textTop:b.top,textBottom:b.bottom}})()")))
            {
                report.Add("TOOLTIP geometry=" + geometry.RootElement);
                if (geometry.RootElement.GetProperty("height").GetDouble() > 80 || !geometry.RootElement.GetProperty("text").GetString()!.Contains("更多功能"))
                    throw new Exception("Tooltip has excess blank space: " + geometry.RootElement);
                if (geometry.RootElement.GetProperty("textTop").GetDouble() < 0 || geometry.RootElement.GetProperty("textBottom").GetDouble() > geometry.RootElement.GetProperty("height").GetDouble())
                    throw new Exception("Tooltip text is clipped: " + geometry.RootElement);
                if (geometry.RootElement.GetProperty("textTop").GetDouble() < geometry.RootElement.GetProperty("panelTop").GetDouble() || geometry.RootElement.GetProperty("textBottom").GetDouble() > geometry.RootElement.GetProperty("panelBottom").GetDouble())
                    throw new Exception("Tooltip text exceeds its surface: " + geometry.RootElement);
                if (geometry.RootElement.GetProperty("content").GetDouble() < 32)
                    throw new Exception("Tooltip lost its line height or vertical padding: " + geometry.RootElement);
            }
            using (var file = File.Create(Path.Combine(output, "dock-tooltip.png")))
            using (var random = file.AsRandomAccessStream()) await tooltip.Surface.Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, random);
            await HeroNativeSmoke.MovePointerAsync(main, mainSurface, "({x:innerWidth/2,y:160})");
            await Task.Delay(750);
            if (tooltip.IsShown) throw new Exception("Tooltip did not close after pointer left");
            report.Add("TOOLTIP real pointer hover -> tightly bounded independent HeroUI tooltip -> pointer leave disposed");
            for (int cycle = 2; cycle <= 3; cycle++)
            {
                await HeroNativeSmoke.MovePointerAsync(main, mainSurface, "(()=>{const r=document.querySelector('[aria-label=\"更多功能\"]').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
                var repeatedTooltip = await WaitOverlay("tooltip");
                await HeroNativeSmoke.MovePointerAsync(main, mainSurface, "({x:innerWidth/2,y:160})");
                await Task.Delay(750);
                if (repeatedTooltip.IsShown) throw new Exception("Repeated OS tooltip hover did not release its lease");
                report.Add("TOOLTIP real OS hover/leave cycle=" + cycle + " passed");
            }
            var showNotification = typeof(MainWindow).GetMethod("ShowHeroNotification", BindingFlags.Instance | BindingFlags.NonPublic)!;
            HeroOverlayWindow? Notifications() => (HeroOverlayWindow?)typeof(MainWindow).GetField("_heroNotifications", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main);
            showNotification.Invoke(main, new object[] { "通知验证 1", true });
            var notificationWait = System.Diagnostics.Stopwatch.StartNew();
            while (Notifications() is not { IsShown: true })
            { if (notificationWait.Elapsed.TotalSeconds > 20) throw new Exception("Notification host did not show"); await Task.Delay(100); }
            for (int notification = 2; notification <= 4; notification++)
            { showNotification.Invoke(main, new object[] { "通知验证 " + notification, true }); await Task.Delay(200); }
            await Task.Delay(600); // ToastQueue releases exiting slots after its exit animation.
            var notifications = Notifications() ?? throw new Exception("Notification replacement closed native host");
            if (await notifications.Surface.Core!.ExecuteScriptAsync("(()=>{const t=document.querySelector('.toast[data-frontmost=true]').getBoundingClientRect();return innerHeight>60 && t.top>=0 && t.bottom<=innerHeight})()") != "true")
                throw new Exception("Native notification host clips the toast");
            if (await notifications.Surface.Core!.ExecuteScriptAsync("document.querySelectorAll('.toast').length===3 && document.body.innerText.includes('通知验证 4')") != "true")
                throw new Exception("Notification limit/replacement failed: " + await notifications.Surface.Core.ExecuteScriptAsync("({count:document.querySelectorAll('.toast').length,text:document.body.innerText,markup:document.querySelector('.shell-notifications')?.outerHTML})"));
            using (var panel = JsonDocument.Parse(await notifications.Surface.Core.ExecuteScriptAsync("document.querySelector('.toast[data-frontmost=true]').getBoundingClientRect().toJSON()"))) HeroNativeSmoke.CheckRegion(notifications, panel.RootElement);
            await HeroNativeSmoke.CaptureAsync(main, Path.Combine(output, "desktop-notifications-dark.png"));
            var notificationWindow = (Window)typeof(HeroOverlayWindow).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(notifications)!;
            var notificationBounds = SettingsTerminalDock.VisibleBounds(notificationWindow);
            var mainBounds = SettingsTerminalDock.VisibleBounds(main);
            if (notificationBounds.X < mainBounds.X + mainBounds.Width / 2 || notificationBounds.Y < mainBounds.Y + mainBounds.Height / 2)
                throw new Exception("Main notification host is not at bottom end");
            using (var file = File.Create(Path.Combine(output, "dock-notifications.png")))
            using (var random = file.AsRandomAccessStream()) await notifications.Surface.Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, random);
            await notifications.Surface.Core.ExecuteScriptAsync("setTimeout(()=>document.querySelectorAll('.toast__close-button').forEach(n=>n.click()),25)");
            await Task.Delay(700);
            if (Notifications() != null) throw new Exception("Last notification did not dispose host");
            settings.Current.UiThemeMode = "Light"; settings.Save();
            typeof(MainWindow).GetMethod("PublishHeroTabs", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, null);
            await Task.Delay(150);
            var lightChannels = await OpenTimed("light-channel", "快捷扫码登录", "document.querySelector('.tab-channel').click()");
            await Task.Delay(150);
            using (var panel = JsonDocument.Parse(await lightChannels.Surface.Core!.ExecuteScriptAsync("document.querySelector('.dock-menu-popover').getBoundingClientRect().toJSON()"))) HeroNativeSmoke.CheckRegion(lightChannels, panel.RootElement);
            await HeroNativeSmoke.CaptureAsync(main, Path.Combine(output, "desktop-channels-light.png")); lightChannels.Dispose();
            showNotification.Invoke(main, new object[] { "浅色通知的原生画布必须不可见。", true });
            notificationWait.Restart();
            while (Notifications() is not { IsShown: true })
            { if (notificationWait.Elapsed.TotalSeconds > 10) throw new Exception("Light notification did not open"); await Task.Delay(20); }
            await Task.Delay(500);
            var lightNotice = Notifications()!;
            using (var panel = JsonDocument.Parse(await lightNotice.Surface.Core!.ExecuteScriptAsync("document.querySelector('.toast[data-frontmost=true]').getBoundingClientRect().toJSON()"))) HeroNativeSmoke.CheckRegion(lightNotice, panel.RootElement);
            await HeroNativeSmoke.CaptureAsync(main, Path.Combine(output, "desktop-notifications-light.png"));
            await lightNotice.Surface.Core!.ExecuteScriptAsync("setTimeout(()=>document.querySelector('.toast__close-button').click(),25)"); await Task.Delay(500);
            settings.Current.UiThemeMode = "Dark"; settings.Save();
            typeof(MainWindow).GetMethod("PublishHeroTabs", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, null);
            report.Add("NOTIFICATION main bottom end; four messages bounded to three; replacement retained host; last close disposed host");
            if (!mainSurface.Core!.Settings.IsNonClientRegionSupportEnabled)
                throw new Exception("Native non-client regions disabled");
            report.Add("REGION actual HWND excludes outer canvas; menu/notification desktop captures saved");
            await TabEval("(()=>{const s=document.querySelectorAll('.tab-content'),d=new DataTransfer();s[0].dispatchEvent(new DragEvent('dragstart',{bubbles:true,dataTransfer:d}));s[2].dispatchEvent(new DragEvent('dragover',{bubbles:true,cancelable:true,dataTransfer:d}));s[2].dispatchEvent(new DragEvent('drop',{bubbles:true,cancelable:true,dataTransfer:d}));s[0].dispatchEvent(new DragEvent('dragend',{bubbles:true,dataTransfer:d}));})()");
            await Task.Delay(200);
            if (!(await TabEval("document.querySelectorAll('[role=tab]')[2].getAttribute('aria-selected')==='true'")).GetBoolean()) throw new Exception("Tab drag reorder failed");
            report.Add("TABS drag event -> native reorder -> selected tab retained");
            await TabEval("document.querySelector('[aria-label=\"最大化窗口\"]').click()"); await Task.Delay(300);
            if (main.AppWindow.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Maximized }) throw new Exception("Dock maximize failed");
            showNotification.Invoke(main, new object[] { "窗口最小化通知验证", true });
            notificationWait.Restart();
            while (Notifications() is not { IsShown: true })
            { if (notificationWait.Elapsed.TotalSeconds > 10) throw new Exception("Minimize test notification did not open"); await Task.Delay(20); }
            var minimizeNoticeWindow = Notifications()!.ActivationSource;
            await TabEval("document.querySelector('[aria-label=\"还原窗口\"]').click()"); await Task.Delay(250);
            await TabEval("document.querySelector('[aria-label=\"最小化窗口\"]').click()"); await Task.Delay(200);
            if (main.AppWindow.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized }) throw new Exception("Dock minimize failed");
            if (minimizeNoticeWindow.AppWindow?.IsVisible == true) throw new Exception("Notification remains visible over minimized owner");
            ((Microsoft.UI.Windowing.OverlappedPresenter)main.AppWindow.Presenter).Restore(); main.Activate(); await Task.Delay(200);
            if (main.AppWindow.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Restored }) throw new Exception("Dock restore after minimize failed");
            report.Add("DOCK main: actual maximize/restore/minimize/restore with a live owned notification passed");
            foreach (int dockWidth in new[] { 480, 683, 1366, 960, 720, 1366, 480 })
            {
                main.AppWindow.ResizeClient(new(dockWidth, 700)); await Task.Delay(200);
                if ((await TabEval("document.querySelector('.window-dock').scrollWidth>document.querySelector('.window-dock').clientWidth+2")).GetBoolean()) throw new Exception("Dock overflow at " + dockWidth);
                if (!(await TabEval("(()=>{const list=document.querySelector('[role=tablist]').getBoundingClientRect();return [...document.querySelectorAll('[role=tab]')].every(n=>{const b=n.getBoundingClientRect(),i=n.querySelector('.tabs__indicator')?.getBoundingClientRect();return Math.abs(b.top-list.top)<1&&b.height>=35&&(!i||Math.abs(i.top-b.top)<1)})})()")).GetBoolean()) throw new Exception("Tabs lost alignment at " + dockWidth);
                if (mainSurface.Height != 64) throw new Exception("Resize changed Dock height");
                if (!(await TabEval("(()=>{const s=document.querySelector('.tabs__list-container__scroller').getBoundingClientRect(),c=document.querySelector('[role=tab][aria-selected=true] .tab-channel').getBoundingClientRect();return c.width>24&&c.left>=s.left-1&&c.right<=s.right+1})()")).GetBoolean())
                    throw new Exception("Selected channel is unreachable after resize at " + dockWidth + ": " + await TabEval("(()=>{const s=document.querySelector('.tabs__list-container__scroller'),t=document.querySelector('[role=tab][aria-selected=true]'),c=t.querySelector('.tab-channel');return {scroll:s.scrollLeft,view:s.getBoundingClientRect().toJSON(),tab:t.getBoundingClientRect().toJSON(),channel:c.getBoundingClientRect().toJSON()}})()"));
                if (dockWidth == 480)
                {
                    using var narrowFile = File.Create(Path.Combine(output, "dock-narrow.png"));
                    using var narrowRandom = narrowFile.AsRandomAccessStream(); await mainSurface.Core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, narrowRandom);
                }
                report.Add("DOCK responsive " + dockWidth);
            }
            main.AppWindow.ResizeClient(new(Math.Min(1800, monitor.Width - 80), 800)); await Task.Delay(200);
            using (var dockFile = File.Create(Path.Combine(output, "window-dock.png")))
            using (var dockRandom = dockFile.AsRandomAccessStream()) await mainSurface.Core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, dockRandom);
            await main.VerifyCredentialFormsForHeroSmokeAsync(report);
            // The More menu above opened settings. Close that window before
            // checking preparation of a fresh, never-shown settings window.
            var settingsField = typeof(MainWindow).GetField("_settingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((SettingsWindow?)settingsField.GetValue(main))?.CloseFromOwner();
            await Task.Delay(100);
            await TabEval("(()=>{const n=document.querySelector('[aria-label=\"客户端设置\"]');n.dispatchEvent(new MouseEvent('mouseover',{bubbles:true}));n.dispatchEvent(new MouseEvent('mouseenter',{bubbles:true}));})()");
            // Exercise the native prepare/show path independently of hover timing.
            typeof(MainWindow).GetMethod("OpenSettingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, [true]);
            var prepared = (SettingsWindow)typeof(MainWindow).GetField("_settingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main)!;
            var preparedSurface = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(prepared)!;
            var prepareWatch = System.Diagnostics.Stopwatch.StartNew();
            while (preparedSurface.Core == null || await preparedSurface.Core.ExecuteScriptAsync("Boolean(document.querySelector('.setting-card'))") != "true")
            { if (prepareWatch.Elapsed.TotalSeconds > 10) throw new Exception("Prepared settings did not load"); await Task.Delay(20); }
            if (prepared.AppWindow.Position.X > -10000) throw new Exception("Prepared settings became visible");
            var showWatch = System.Diagnostics.Stopwatch.StartNew();
            await TabEval("document.querySelector('[aria-label=\"客户端设置\"]').click()");
            while (prepared.AppWindow.Position.X < -10000) { if (showWatch.Elapsed.TotalSeconds > 5) throw new Exception("Settings click did not reveal prepared window"); await Task.Delay(10); }
            report.Add("LATENCY prepared-settings-show=" + showWatch.ElapsedMilliseconds + "ms; preparation=" + prepareWatch.ElapsedMilliseconds + "ms");
            await HeroNativeSmoke.DragAsync(prepared, preparedSurface); prepared.CloseFromOwner();
            report.Add("DRAG prepared settings: actual OS mouse moved HWND");
            typeof(MainWindow).GetMethod("OpenSettingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, [true]);
            var expiredSettings = (SettingsWindow)settingsField.GetValue(main)!;
            var expiredSurface = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(expiredSettings)!;
            var settingsExpiry = (DispatcherTimer)typeof(SettingsWindow).GetField("_heroPrepareExpiry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(expiredSettings)!;
            if (settingsExpiry.Interval != TimeSpan.FromSeconds(20)) throw new Exception("Settings preload lifetime is unbounded");
            settingsExpiry.Stop(); settingsExpiry.Interval = TimeSpan.FromMilliseconds(100); settingsExpiry.Start();
            await Task.Delay(300);
            if (settingsField.GetValue(main) != null || expiredSurface.Core != null) throw new Exception("Unused settings preload did not release its WebView");
            report.Add("LIFETIME unused prepared settings: 20s expiry configured; actual timer disposal passed");
            window = new SettingsWindow(vault, plugins, new MarketplaceInstallStore(Path.Combine(root, "market.json")));
            window.Activate();
            var reopened = (HeroWebSurface)typeof(SettingsWindow).GetField("_heroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var reopenWait = System.Diagnostics.Stopwatch.StartNew();
            while (reopened.Core == null || await reopened.Core.ExecuteScriptAsync("Boolean(document.querySelector('.setting-card'))") != "true")
            { if (reopenWait.Elapsed.TotalSeconds > 20) throw new Exception("Settings did not reopen"); await Task.Delay(100); }
            report.Add("LIFETIME close disposed WebView; fresh settings window reopened");
            var lifetimeMenu = await OpenTimed("lifetime-menu", "快捷扫码登录", "document.querySelector('.tab-channel').click()");
            var lifetimeSurface = lifetimeMenu.Surface;
            lifetimeMenu.Dispose();
            var popupHost = typeof(HeroOverlayWindow).GetField("_host", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lifetimeMenu)!;
            var menuExpiry = (DispatcherTimer)popupHost.GetType().GetField("_expiry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(popupHost)!;
            if (menuExpiry.IsEnabled || !(bool)popupHost.GetType().GetField("_keepPrepared", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(popupHost)!) throw new Exception("Used menu is not retained warm");
            // Simulate only a stale expiry callback, not elapsed long-idle time.
            popupHost.GetType().GetMethod("OnExpiry", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(popupHost, [null, new object()]);
            await Task.Delay(300);
            if (lifetimeSurface.Core?.IsSuspended != true) throw new Exception("Stale expiry discarded used menu or failed to suspend");
            var ownerMenu = await OpenTimed("owner-close-menu", "快捷扫码登录", "document.querySelector('.tab-channel').click()");
            var ownerMenuSurface = ownerMenu.Surface;
            ownerMenu.Dispose(); main.Close(); await Task.Delay(150);
            if (ownerMenuSurface.Core != null || mainSurface.Core != null) throw new Exception("Owner close retained a pooled WebView");
            report.Add("LIFETIME used popup retains one suspended host; stale expiry ignored; owner-close disposes core; elapsed long idle checked separately");
            report.Add("HERO_SETTINGS_PASSED");
        }
        catch (Exception ex) { report.Add("HERO_SETTINGS_FAILED " + ex); Environment.ExitCode = 1; }
        finally
        {
            restorePointer?.Invoke();
            await File.WriteAllLinesAsync(Path.Combine(output, "result.txt"), report);
            main?.Close(); window?.CloseFromOwner(); Application.Current.Exit();
        }
    }

    private static async Task VerifyBackgroundPixelsAsync(string root, List<string> report)
    {
        const int width = 720, height = 480;
        var original = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int offset = (y * width + x) * 4;
            original[offset] = (byte)(x % 256);
            original[offset + 1] = (byte)(y % 256);
            original[offset + 2] = (byte)((x + y) % 2 * 255);
            original[offset + 3] = 255;
        }
        var folder = await StorageFolder.GetFolderFromPathAsync(root);
        var source = await folder.CreateFileAsync("pixel-probe.png", CreationCollisionOption.ReplaceExisting);
        using (var stream = await source.OpenAsync(FileAccessMode.ReadWrite))
        {
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, width, height, 96, 96, original);
            await encoder.FlushAsync();
        }
        var media = new Jinnangdai.Core.Caching.BackgroundMediaStore(Path.Combine(root, "pixel-probe-media"));
        using var imported = await media.ImportAsync(source.Path, BackgroundMediaProbe.ProbeAsync);
        string displayPath = Path.Combine(Path.GetDirectoryName(media.PosterPath(imported.Asset.Id))!, imported.Asset.FileName);
        var display = await StorageFile.GetFileFromPathAsync(displayPath);
        using var decoded = await display.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(decoded);
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, new BitmapTransform(),
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        if (decoder.PixelWidth != width || decoder.PixelHeight != height || !original.AsSpan().SequenceEqual(pixels.DetachPixelData()))
            throw new InvalidDataException("The background display PNG changed the source dimensions or pixel values.");
        report.Add($"BACKGROUND_PIXELS production import preserved all {width * height:N0} BGRA pixels at {width}x{height}");
    }
}
#endif
