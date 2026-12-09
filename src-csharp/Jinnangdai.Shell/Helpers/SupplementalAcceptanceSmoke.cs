#if DEBUG
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Jinnangdai.Shell.Views;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

// Acceptance-only: no accelerated timer, forced collection, real account or network.
internal static class SupplementalAcceptanceSmoke
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T? Field<T>(object owner, string name) where T : class => (T?)owner.GetType().GetField(name, Private)!.GetValue(owner);
    internal static async Task RunAsync(string root, List<string> report)
    {
        var output = Path.Combine(root, "report");
        var records = new List<object>();
        void Record(string phase, object data)
        {
            records.Add(new { at = DateTimeOffset.Now, phase, data });
            File.WriteAllText(Path.Combine(output, "supplemental.json"), JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "phase.json"), JsonSerializer.Serialize(new { phase, at = DateTimeOffset.Now }));
        }
        async Task Until(Func<Task<bool>> predicate, string stage)
        {
            var watch = Stopwatch.StartNew();
            while (!await predicate()) { if (watch.Elapsed.TotalSeconds > 25) throw new TimeoutException(stage); await Task.Delay(30); }
        }
        async Task Ready(HeroWebSurface surface) => await Until(async () => surface.Core != null && await surface.Core.ExecuteScriptAsync("Boolean(document.querySelector('button'))") == "true", "surface ready");
        async Task Key(CoreWebView2 core, string key, int code)
        {
            foreach (string type in new[] { "keyDown", "keyUp" })
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(new { type, key, code = key, windowsVirtualKeyCode = code }));
        }
        var main = new MainWindow(smokeOnly: true); main.SetSmokeTabs(2);
        bool mainClosed = false;
        var work = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(main.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
        main.AppWindow.MoveAndResize(new(work.X + 40, work.Y + 40, Math.Min(1500, work.Width - 80), Math.Min(900, work.Height - 80)));
        main.Activate(); var dock = Field<HeroWebSurface>(main, "_heroTabs")!;
        try
        {
            await Ready(dock);
            if (Environment.GetEnvironmentVariable("JND_SETTINGS_INTENT_ONLY") == "1")
            {
                if (Field<SettingsWindow>(main, "_settingsWindow") != null) throw new Exception("Settings existed without intent");
                Record("intent-initial", new { settingsAbsent = true, input = "CDP pointer and keys through production React/bridge; not OS input" });
                string point = await dock.Core!.ExecuteScriptAsync("(()=>{const r=document.querySelector('[aria-label=\"客户端设置\"]').getBoundingClientRect();return {type:'mouseMoved',x:r.left+r.width/2,y:r.top+r.height/2}})()");
                await dock.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", point);
                await Until(() => Task.FromResult(Field<SettingsWindow>(main, "_settingsWindow") != null), "pointer intent creates settings");
                var settings = Field<SettingsWindow>(main, "_settingsWindow")!;
                var surface = Field<HeroWebSurface>(settings, "_heroSettings")!;
                await surface.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
                if (Field<HeroWebSurface>(settings, "_heroTerminalSurface") != null) throw new Exception("Intent also allocated terminal");
                Record("intent-pointer-prepared", new { settingsPainted = true, terminalAbsent = true, configuredSeconds = Field<Microsoft.UI.Xaml.DispatcherTimer>(settings, "_heroPrepareExpiry")!.Interval.TotalSeconds });
                await dock.Core.ExecuteScriptAsync("document.querySelector('[aria-label=\"客户端设置\"]').focus()");
                await Key(dock.Core, "Enter", 13);
                await Until(() => Task.FromResult(settings.AppWindow.IsVisible && settings.AppWindow.IsShownInSwitchers), "keyboard opens prepared settings");
                if (!ReferenceEquals(settings, Field<SettingsWindow>(main, "_settingsWindow"))) throw new Exception("Keyboard created duplicate settings");
                await Until(async () => await surface.Core!.ExecuteScriptAsync("Boolean([...document.querySelectorAll('button')].find(b=>b.textContent.trim()==='运行终端'))") == "true", "terminal toggle ready");
                await surface.Core!.ExecuteScriptAsync("[...document.querySelectorAll('button')].find(b=>b.textContent.trim()==='运行终端').click()");
                await Until(() => Task.FromResult((bool)settings.GetType().GetField("_heroTerminalOpen", Private)!.GetValue(settings)!), "terminal expanded");
                bool inline = (bool)settings.GetType().GetField("_heroTerminalInline", Private)!.GetValue(settings)!;
                var terminal = Field<HeroWebSurface>(settings, "_heroTerminalSurface");
                var terminalSurface = inline ? surface : terminal ?? throw new Exception("Docked terminal not constructed on expand");
                await Until(async () => terminalSurface.Core != null && await terminalSurface.Core.ExecuteScriptAsync("Boolean(document.querySelector('.terminal [role=log]'))") == "true", "lazy terminal rendered");
                Record("intent-expanded", new { sameSettingsOwner = true, inline, terminalConstructed = terminal != null, terminalRendered = true });
                await surface.Core.ExecuteScriptAsync("document.querySelector('.caption-close').click()");
                await Until(() => Task.FromResult(!settings.AppWindow.IsVisible), "intent settings hides");
                Record("intent-warm-retention", new { waitSeconds = 25, policy = "opened-settings-remain-warm-hidden-suspended", forcedGc = false, trim = false });
                await Task.Delay(25000);
                bool retained = ReferenceEquals(settings, Field<SettingsWindow>(main, "_settingsWindow")) && surface.Core?.IsSuspended == true && (terminal == null || terminal.Core?.IsSuspended == true);
                Record("intent-retained", new { sameOwner = ReferenceEquals(settings, Field<SettingsWindow>(main, "_settingsWindow")), settingsSuspended = surface.Core?.IsSuspended, terminalSuspended = terminal?.Core?.IsSuspended });
                if (!retained) throw new Exception("Explicitly opened settings failed warm/suspended retention");
                settings.ShowHeroSettings();
                if (surface.Core!.IsSuspended) throw new Exception("Warm settings failed to resume");
                settings.CloseFromOwner();
                if (surface.Core != null || terminal?.Core != null) throw new Exception("Owner close retained settings or terminal core");
                report.Add("INTENT pointer prepares settings without terminal; Enter reuses owner; terminal renders; hidden25s retains suspended cores; reopen resumes; owner close releases without GC/trim");
                return;
            }
            Record("baseline-idle", new { seconds = 30, mainHwnd = WinRT.Interop.WindowNative.GetWindowHandle(main).ToInt64() });
            await Task.Delay(30000);
            typeof(MainWindow).GetMethod("OpenSettingsWindow", Private)!.Invoke(main, [true]);
            var warm = Field<SettingsWindow>(main, "_settingsWindow")!;
            var warmSurface = Field<HeroWebSurface>(warm, "_heroSettings")!; await Ready(warmSurface);
            object PreparationState()
            {
                bool ownerPresent = Field<SettingsWindow>(main, "_settingsWindow") != null;
                var appWindow = ownerPresent ? warm.AppWindow : null;
                double? rasterizationScale = ownerPresent ? (warm.Content as Microsoft.UI.Xaml.FrameworkElement)?.XamlRoot?.RasterizationScale : null;
                return new
                {
                    settingsOwnerPresent = ownerPresent,
                    settingsCorePresent = warmSurface.Core != null,
                    preparedBoundsPresent = warm.GetType().GetField("_heroPreparedBounds", Private)!.GetValue(warm) != null,
                    timerEnabled = Field<Microsoft.UI.Xaml.DispatcherTimer>(warm, "_heroPrepareExpiry")?.IsEnabled,
                    keepPrepared = (bool)warm.GetType().GetField("_keepPrepared", Private)!.GetValue(warm)!,
                    visible = appWindow?.IsVisible,
                    shownInSwitchers = appWindow?.IsShownInSwitchers,
                    physicalWidth = appWindow == null ? (int?)null : appWindow.Size.Width,
                    physicalHeight = appWindow == null ? (int?)null : appWindow.Size.Height,
                    rasterizationScale,
                    logicalTarget = new { width = SettingsWindow.DefaultLogicalWidth, height = SettingsWindow.DefaultLogicalHeight }
                };
            }
            Record("natural-prepare-expiry", new { seconds = 25, configuredSeconds = Field<Microsoft.UI.Xaml.DispatcherTimer>(warm, "_heroPrepareExpiry")!.Interval.TotalSeconds, before = PreparationState() });
            await Task.Delay(25000);
            var preparationAfter = PreparationState();
            Record("natural-prepare-expiry-result", preparationAfter);
            if (Field<SettingsWindow>(main, "_settingsWindow") != null || warmSurface.Core != null) throw new Exception("Natural 20s prepared cache failed to release: " + JsonSerializer.Serialize(preparationAfter));
            report.Add("NATURAL prepared settings expires without timer acceleration");
            if (Environment.GetEnvironmentVariable("JND_PREPARE_EXPIRY_ONLY") == "1") return;
            var sections = new[] { "常规与启动", "界面与主题", "账号与登录", "游戏显示", "脚本与插件", "性能与诊断", "隐私与权限", "更新与关于", "实验性功能" };
            HeroWebSurface? lastMenuSurface = null, lastSettingsSurface = null;
            for (int series = 1; series <= 2; series++)
            {
            Record("cycles-" + series, new { count = 50, series });
            for (int cycle = 1; cycle <= 50; cycle++)
            {
                var clock = Stopwatch.StartNew();
                await dock.Core!.ExecuteScriptAsync("document.querySelector('[aria-label=\"更多功能\"]').click()");
                await Until(async () => Field<HeroOverlayWindow>(main, "_heroOverlay") is { IsShown: true } menu && menu.Surface.Core != null && await menu.Surface.Core.ExecuteScriptAsync("document.body.innerText.includes('脚本与插件管理')") == "true", "More menu");
                var overlay = Field<HeroOverlayWindow>(main, "_heroOverlay")!; lastMenuSurface = overlay.Surface;
                overlay.Dispose();
                await dock.Core.ExecuteScriptAsync("document.querySelector('[aria-label=\"客户端设置\"]').click()");
                await Until(() => Task.FromResult(Field<SettingsWindow>(main, "_settingsWindow") is { } s && s.AppWindow.IsVisible && s.AppWindow.IsShownInSwitchers), "settings visible and in switcher");
                var settings = Field<SettingsWindow>(main, "_settingsWindow")!;
                var surface = Field<HeroWebSurface>(settings, "_heroSettings")!; lastSettingsSurface = surface; await Ready(surface);
                for (int repeat = 0; repeat < 5; repeat++)
                {
                    await dock.Core.ExecuteScriptAsync("document.querySelector('[aria-label=\"客户端设置\"]').click()");
                    if (!ReferenceEquals(settings, Field<SettingsWindow>(main, "_settingsWindow"))) throw new Exception("Repeated settings open created duplicate owner");
                    await Task.Delay(50);
                }
                string section = sections[(cycle - 1) % sections.Length];
                await surface.Core!.ExecuteScriptAsync("(()=>{const b=[...document.querySelectorAll('[role=row]')].find(n=>n.textContent.trim()===" + JsonSerializer.Serialize(section) + ");if(!b)throw Error('section row missing');b.focus()})()");
                await Key(surface.Core, "Enter", 13);
                try { await Until(async () => await surface.Core.ExecuteScriptAsync("document.querySelector('h1')?.textContent===" + JsonSerializer.Serialize(section)) == "true", "keyboard section " + section); }
                catch { File.WriteAllText(Path.Combine(output, "keyboard-failure.json"), await surface.Core.ExecuteScriptAsync("({heading:document.querySelector('h1')?.textContent,active:document.activeElement?.outerHTML,hasFocus:document.hasFocus(),rows:[...document.querySelectorAll('[role=row]')].map(n=>n.outerHTML)})")); throw; }
                for (int tab = 0; tab < 3; tab++) await Key(surface.Core, "Tab", 9);
                string controls = await surface.Core.ExecuteScriptAsync("({focus:document.activeElement?.tagName,focusLabel:document.activeElement?.getAttribute('aria-label'),controls:[...document.querySelectorAll('button,input,select,[role=switch],[role=slider],[role=combobox]')].filter(n=>n.getBoundingClientRect().width>0).map(n=>({role:n.getAttribute('role')||n.tagName,label:n.getAttribute('aria-label')||n.textContent.trim().slice(0,80),disabled:n.disabled===true,tabIndex:n.tabIndex}))})");
                if (await surface.Core.ExecuteScriptAsync("document.activeElement!==document.body && document.contains(document.activeElement)") != "true") throw new Exception("Keyboard focus escaped settings");
                long hwnd = WinRT.Interop.WindowNative.GetWindowHandle(settings).ToInt64();
                await surface.Core.ExecuteScriptAsync("document.querySelector('.caption-close').click()");
                await Until(() => Task.FromResult(!settings.AppWindow.IsVisible && !settings.AppWindow.IsShownInSwitchers && ReferenceEquals(settings, Field<SettingsWindow>(main, "_settingsWindow")) && surface.Core != null), "settings hidden in warm cache");
                records.Add(new { at = DateTimeOffset.Now, phase = "cycle", data = new { series, cycle, section, hwnd, elapsedMs = clock.Elapsed.TotalMilliseconds, hidden = true, sameCachedOwner = true, surfaceRetainedUntilExpiry = surface.Core != null, input = "CDP key Enter/Tab; DOM click through production bridge; not physical OS keys", inventory = JsonSerializer.Deserialize<JsonElement>(controls) } });
                File.WriteAllText(Path.Combine(output, "supplemental.json"), JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
                report.Add("LIFECYCLE " + series + "/" + cycle + ": More show/dispose + settings open/repeat5/section Enter/Tab3/hide same warm owner");
                await Task.Delay(150);
            }
            Record("recovery-idle-" + series, new { seconds = 60, series, forcedGc = false, memoryTrim = false });
            await Task.Delay(60000);
            var retainedSettings = Field<SettingsWindow>(main, "_settingsWindow");
            object recoveryState = new
            {
                series,
                menuCorePresent = lastMenuSurface?.Core != null,
                menuIdleHost = HeroOverlayWindow.DescribeIdleHost(main, lastMenuSurface),
                settingsOwnerPresent = retainedSettings != null,
                settingsCorePresent = lastSettingsSurface?.Core != null,
                settingsVisible = retainedSettings?.AppWindow.IsVisible,
                settingsShownInSwitchers = retainedSettings?.AppWindow.IsShownInSwitchers,
                settingsExpiryEnabled = retainedSettings == null ? null : Field<Microsoft.UI.Xaml.DispatcherTimer>(retainedSettings, "_heroPrepareExpiry")?.IsEnabled,
                settingsKeepPrepared = retainedSettings == null ? null : (bool?)retainedSettings.GetType().GetField("_keepPrepared", Private)!.GetValue(retainedSettings)
            };
            Record("recovery-state-" + series, recoveryState);
            if (lastMenuSurface?.Core?.IsSuspended != true || retainedSettings == null || lastSettingsSurface?.Core?.IsSuspended != true || retainedSettings.AppWindow.IsVisible)
                throw new Exception("Natural 60s recovery failed warm/suspended settings policy: " + JsonSerializer.Serialize(recoveryState));
            Record("recovered-" + series, new { series, settingsSuspended = true, popupSuspended = true });
            report.Add("NATURAL series " + series + " 50 cycles +60s: same hidden settings/menu suspended; one warm menu host per owner; no GC/trim");
            }
            var finalSettings = Field<SettingsWindow>(main, "_settingsWindow");
            finalSettings?.CloseFromOwner();
            if (lastSettingsSurface?.Core != null) throw new Exception("Final owner close retained settings core");
            main.Close(); mainClosed = true;
            if (lastMenuSurface?.Core != null) throw new Exception("Final owner close retained menu core");
            report.Add("EXIT owner close releases retained settings and menu cores");
        }
        finally { if (!mainClosed) main.Close(); }
    }
}
#endif
