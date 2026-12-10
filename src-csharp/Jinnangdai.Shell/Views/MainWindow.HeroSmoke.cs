#if DEBUG
using System.Text.Json;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    internal async Task VerifyHeroLongIdleAsync(List<string> report, string output, int seconds)
    {
        if (seconds < 31 || seconds > 900) throw new ArgumentOutOfRangeException(nameof(seconds));
        var dock = _heroTabs!;
        await dock.FirstPaint.WaitAsync(TimeSpan.FromSeconds(25));
        var samples = new List<object>();
        HeroWebSurface? firstSurface = null;
        long firstHandle = 0;
        async Task MeasureAsync(string phase)
        {
            for (int sample = 0; sample < 20; sample++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await dock.Core!.ExecuteScriptAsync("document.querySelector('[aria-label=\"更多功能\"]').click()");
                while (_heroOverlay is not { IsShown: true } ||
                    await _heroOverlay.Surface.Core!.ExecuteScriptAsync("Boolean(document.querySelector('[role=menuitem]'))") != "true")
                { if (clock.Elapsed.TotalSeconds > 10) throw new TimeoutException("Long idle menu readiness"); await Task.Delay(5); }
                var menu = _heroOverlay!;
                double elapsed = clock.Elapsed.TotalMilliseconds;
                firstSurface ??= menu.Surface;
                if (firstHandle == 0) firstHandle = menu.Handle.ToInt64();
                samples.Add(new { phase, sample, elapsedMs = elapsed,
                    sameSurface = ReferenceEquals(firstSurface, menu.Surface), sameHwnd = firstHandle == menu.Handle.ToInt64() });
                File.WriteAllText(Path.Combine(output, "long-idle-samples.json"), JsonSerializer.Serialize(samples, new JsonSerializerOptions { WriteIndented = true }));
                menu.Dispose(); await Task.Delay(50);
            }
            report.Add("LONG_IDLE " + phase + ": 20 production React->bridge menu commands; native visible/DOM-ready latency (not OS input-to-presented-frame)");
        }
        await MeasureAsync("before-idle");
        var started = DateTimeOffset.Now;
        File.WriteAllText(Path.Combine(output, "long-idle-phase.json"), JsonSerializer.Serialize(new { phase = "waiting", started, seconds, acceleratedTimer = false }));
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        bool retained = firstSurface!.Core != null;
        bool suspended = firstSurface.Core?.IsSuspended == true;
        await MeasureAsync("after-idle");
        bool reused = samples.Skip(20).All(sample => JsonSerializer.SerializeToElement(sample).GetProperty("sameSurface").GetBoolean());
        File.WriteAllText(Path.Combine(output, "long-idle-result.json"), JsonSerializer.Serialize(new {
            started, completed = DateTimeOffset.Now, seconds, retained, suspended, reused,
            timerAccelerated = false, forcedGc = false, memoryTrim = false,
            classification = "Actual WinUI/WebView2/production React, isolated two-tab smoke; no real game/network. DOM click through production bridge to HWND-visible/DOM-ready, NOT OS input-to-visible-frame or all-control performance certification."
        }, new JsonSerializerOptions { WriteIndented = true }));
        report.Add($"LONG_IDLE seconds={seconds}; retained={retained}; suspended={suspended}; reused={reused}");
        // The control run deliberately records the old cold-cache behavior.
        if (Environment.GetEnvironmentVariable("JND_HERO_LONG_IDLE_EXPECT_WARM") == "1" && (!retained || !suspended || !reused))
            throw new InvalidOperationException("Long-idle menu lost its prepared/suspended host");
        await dock.Core!.ExecuteScriptAsync("document.querySelector('[aria-label=\"全局静音\"]').click()");
        var muteWait = System.Diagnostics.Stopwatch.StartNew();
        while (await dock.Core.ExecuteScriptAsync("Boolean(document.querySelector('[aria-label=\"取消全局静音\"]'))") != "true")
        { if (muteWait.Elapsed.TotalSeconds > 5) throw new TimeoutException("Long idle top button"); await Task.Delay(5); }
        report.Add("LONG_IDLE global mute still routes after wait; DOM-ready=" + muteWait.Elapsed.TotalMilliseconds + "ms (not physical latency)");
    }

    internal async Task VerifyHeroMotionAsync(List<string> report, string output)
    {
        var dock = _heroTabs!;
        await dock.FirstPaint.WaitAsync(TimeSpan.FromSeconds(15));
        async Task WaitAsync(Func<Task<bool>> predicate, string stage)
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (!await predicate())
            {
                if (limit.Elapsed > TimeSpan.FromSeconds(10)) throw new InvalidOperationException(stage);
                await Task.Delay(25);
            }
        }
        async Task<string> Evaluate(string code) => await dock.Core!.ExecuteScriptAsync(code);
        async Task<HeroOverlayWindow> WaitForMenuAsync(string label)
        {
            string text = JsonSerializer.Serialize(label);
            await WaitAsync(async () => _heroOverlay is { IsShown: true } menu
                && await menu.Surface.Core!.ExecuteScriptAsync("document.body.innerText.includes(" + text + ")") == "true", label);
            return _heroOverlay!;
        }
        async Task ChooseAsync(HeroOverlayWindow menu, string label)
        {
            string text = JsonSerializer.Serialize(label);
            await menu.Surface.Core!.ExecuteScriptAsync("[...document.querySelectorAll('[role=menuitem]')].find(item => item.textContent.includes(" + text + ")).click()");
        }
        Activate();
        var activationChanges = new List<bool>();
        void OnActivation(bool active) => activationChanges.Add(active);
        _mainDock!.ActiveChanged += OnActivation;
        await Evaluate("window.dockBeforeMenu=document.querySelector('.dock-frame')");
        await WaitAsync(async () => await Evaluate("(()=>{const buttons=document.querySelectorAll('.tab-channel');return buttons.length>1&&buttons[1].getBoundingClientRect().width>0&&buttons[1].getBoundingClientRect().height>0})()") == "true",
            "Channel controls were not visible after first paint");
        await HeroNativeSmoke.ClickAsync(this, dock,
            "(()=>{const button=document.querySelectorAll('.tab-channel')[1];if(!button)throw Error('Second tab channel trigger is missing');const r=button.getBoundingClientRect();if(r.width<=0||r.height<=0)throw Error('Second tab channel trigger is not visible');return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
        await WaitAsync(async () => await Evaluate("document.querySelectorAll('.tab-channel')[1]?.getAttribute('aria-expanded')==='true'") == "true", "Native channel trigger was not activated");
        var menu = await WaitForMenuAsync("快捷扫码登录");
        async Task VerifySiteIcons(int expected, string name)
        {
            await WaitAsync(async () => await menu.Surface.Core!.ExecuteScriptAsync("(()=>{const icons=[...document.querySelectorAll('.menu-item-site-icon')];return icons.length===" + expected + " && icons.every(icon=>icon.complete&&icon.naturalWidth>0&&new URL(icon.src).origin===location.origin)})()") == "true", "Embedded site icons: " + name);
            using var file = File.Create(Path.Combine(output, "site-icons-" + name + ".png"));
            using var stream = file.AsRandomAccessStream();
            await menu.Surface.Core!.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
        }
        await VerifySiteIcons(5, "channels");
        if (await Evaluate("window.dockBeforeMenu===document.querySelector('.dock-frame') && document.querySelector('[role=tab]').getAttribute('aria-selected')==='true'") != "true")
            throw new InvalidOperationException("Opening a channel menu replaced the title bar or changed the selected tab.");
        await ChooseAsync(menu, "快捷扫码登录");
        if (!ReferenceEquals(menu, await WaitForMenuAsync("返回渠道选择"))) throw new InvalidOperationException("QR menu navigation replaced the popup.");
        await VerifySiteIcons(9, "qr");
        await ChooseAsync(menu, "返回渠道选择");
        await WaitForMenuAsync("官方网页登录");
        await ChooseAsync(menu, "官方网页登录");
        await WaitForMenuAsync("Steam 网页登录");
        await VerifySiteIcons(7, "web");
        await menu.Surface.Core!.ExecuteScriptAsync("(()=>{const i=document.querySelector('.menu-item-site-icon');i.closest('[role=menuitem]').setAttribute('data-fallback-probe','');i.src='/site-icons/missing-regression-icon'})()");
        await WaitAsync(async () => await menu.Surface.Core.ExecuteScriptAsync("document.querySelectorAll('.menu-item-site-icon').length===6 && document.querySelector('[data-fallback-probe] svg.menu-item-icon')!==null") == "true", "Missing site icon fallback");
        report.Add("SITE_ICONS actual local DLL resource route: 5 channel + 9 QR + 7 web rows decoded, same-origin; missing icon falls back to neutral SVG; native menu screenshots captured");
        await WaitAsync(async () => await menu.Surface.Core!.ExecuteScriptAsync("(()=>{const r=document.querySelector('.dock-menu-popover').getBoundingClientRect();return r.width<=innerWidth && r.bottom<=innerHeight+1})()") == "true", "Menu bounds");
        var region = JsonDocument.Parse(await menu.Surface.Core!.ExecuteScriptAsync("document.querySelector('.dock-menu-popover').getBoundingClientRect().toJSON()"));
        using (region) HeroNativeSmoke.CheckRegion(menu, region.RootElement);
        _mainDock.ActiveChanged -= OnActivation;
        if (!_mainDock.Active || activationChanges.Contains(false))
            throw new InvalidOperationException("Owned channel menu deactivated the title bar: " + JsonSerializer.Serialize(activationChanges));
        report.Add("CAPTION owned channel/QR/official-web forwards/back: no inactive native transition; count=" + activationChanges.Count);
        menu.Dispose();
        Activate();
        await Evaluate("document.querySelectorAll('[role=tab]')[1].click()");
        await WaitAsync(async () => await Evaluate("document.querySelectorAll('[role=tab]')[1].getAttribute('aria-selected')==='true'") == "true", "Tab selection");
        await Evaluate("document.querySelector('[role=tab]').click()");
        await WaitAsync(async () => await Evaluate("document.querySelector('[role=tab]').getAttribute('aria-selected')==='true'") == "true", "Tab return");
        report.Add("CHANNEL title bar stable, selected tab preserved, same HWND forwards/back, content fits the native popup");
        AppWindow.Resize(new(1800, 900));
        await VerifyHeroMainStatesAsync(report, output, useDesktopPointer: false);
    }

    internal async Task VerifyHeroMainStatesAsync(List<string> report, string output, bool useDesktopPointer = true)
    {
        var surface = _heroTabs!;
        async Task Wait(string script)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (await surface.Core!.ExecuteScriptAsync("Boolean(" + script + ")") != "true")
            { if (watch.Elapsed.TotalSeconds > 10) throw new Exception("Main HeroUI state timeout: " + script); await Task.Delay(25); }
        }
        async Task Click(string text)
        {
            await surface.Core!.ExecuteScriptAsync("[...document.querySelectorAll('button')].find(b=>b.textContent.trim()===" + JsonSerializer.Serialize(text) + ").click()");
            await Task.Delay(100);
        }
        async Task Capture(string name)
        {
            await Task.Delay(250);
            if (surface.ActualHeight < 300 || Math.Abs(surface.ActualHeight - ShellRoot.ActualHeight) > 1)
                throw new Exception($"Expanded HeroUI has invalid native layout: {surface.ActualHeight}/{ShellRoot.ActualHeight}");
            await HeroNativeSmoke.CaptureAsync(this, Path.Combine(output, name + ".png"));
        }
        async Task VerifyModalBounds()
        {
            await Wait("(()=>{const d=document.querySelector('[role=dialog]'),r=d.getBoundingClientRect(),f=d.querySelector('.modal__footer').getBoundingClientRect();return r.left>=0&&r.right<=innerWidth+1&&r.top>=64&&r.bottom<=innerHeight+1&&f.bottom<=r.bottom&&f.top>=r.top})()");
        }
        var tab = _activeTab!;
        ShowLoadingOverlay("隔离渠道夹具", "正在载入隔离测试页面…");
        await Wait("document.querySelector('.main-loading .spinner')");
        BtnLoadingRetry.Visibility = BtnSafeRetry.Visibility = BtnFailureDiagnostics.Visibility = Visibility.Visible;
        TxtLoadingStage.Text = "隔离连接失败，可重试或导出诊断";
        await Wait("document.querySelector('.main-loading .alert--danger') && document.body.innerText.includes('不加载外部脚本重试')");
        await Capture("main-loading-error");
        LoadingOverlay.Visibility = Visibility.Collapsed;
        await Wait("!document.querySelector('.main-loading')");
        if (surface.Height != 64) throw new Exception("Main renderer did not return to compact Dock after loading");
        report.Add("MAIN HeroUI Spinner -> Alert error with retry/safe retry/diagnostics -> compact 64 DIP");

        OpenQrLoginModal(tab, "qq");
        await Wait("document.querySelector('.qr-image-frame .spinner')");
        const string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='200' height='200'><rect width='200' height='200' fill='white'/><path d='M20 20h60v60H20zm100 0h60v60h-60zM20 120h60v60H20zm80-20h20v20h-20zm40 20h40v60h-40z' fill='black'/></svg>";
        UpdateQrLoginState(tab, JsonSerializer.SerializeToElement(new { stage = "waiting_scan", provider = "qq", qr = "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg)), text = "隔离二维码图片夹具，不可用于登录" }));
        await Wait("document.querySelector('.qr-image')?.complete && document.querySelector('.qr-image').naturalWidth===200");
        await Capture("main-qr-image");
        AppWindow.ResizeClient(new(480, 680)); await Task.Delay(300);
        await VerifyModalBounds();
        await Wait("(()=>{const b=document.querySelector('.modal__body'),r=b.getBoundingClientRect(),s=document.querySelector('.qr-state-content').getBoundingClientRect();return b.scrollHeight<=b.clientHeight+1&&s.bottom<=r.bottom+1&&document.querySelector('.qr-image').getBoundingClientRect().width>=100})()");
        await Capture("main-qr-small"); AppWindow.Resize(new(1800, 900)); await Task.Delay(200);
        string stale = _heroMainState!.id;
        UpdateQrLoginState(tab, JsonSerializer.SerializeToElement(new { stage = "waiting_confirmation", provider = "qq" }));
        await Wait("document.querySelector('.qr-confirmed')");
        HandleHeroMainMessage("main.cancel", JsonSerializer.SerializeToElement(new { mainId = stale }));
        if (!Shown(QrLoginOverlay)) throw new Exception("Stale QR callback cancelled a newer stage");
        UpdateQrLoginState(tab, JsonSerializer.SerializeToElement(new { stage = "exchanging", provider = "qq" }));
        await Wait("document.querySelector('.qr-image-frame .spinner') && document.body.innerText.includes('正在交换授权结果')");
        ShowQrError(tab, "NETWORK_ERROR");
        await Wait("document.querySelector('.qr-image-frame .alert--danger')");
        await Capture("main-qr-error");
        await Click("取消");
        await Wait("!document.querySelector('[role=dialog]')");
        if (tab.LastQrState != null || surface.Height != 64) throw new Exception("QR cancellation retained state or expanded renderer");
        report.Add("QR HeroUI loading/image/confirmation/exchange/error/cancel; stale callback rejected; no real authorization");

        foreach (var provider in Jinnangdai.Core.Entries.EntriesManager.Providers)
        {
            OpenQrLoginModal(tab, provider.Id);
            await Wait("document.querySelector('.qr-image-frame .spinner') && !document.querySelector('.auth-session-summary') && !document.body.innerText.includes('正在登录')");
            UpdateQrLoginState(tab, JsonSerializer.SerializeToElement(new { stage = "waiting_scan", provider = provider.Id, qr = "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg)), text = "扫码界面夹具，不可用于登录" }));
            await Wait("document.querySelector('.qr-image')?.complete && document.querySelector('.qr-image').naturalWidth===200 && !document.body.innerText.includes('正在登录')");
            if (provider.Id == "wx") await Capture("main-wechat-qr-shared-dialog");
            await Click("取消");
            await Wait("!document.querySelector('[role=dialog]')");
            report.Add($"QR {provider.Id} -> shared HeroUI dialog -> creation/waiting scan omit generic login message");
        }

        ShowWebSheetLoading(tab, "qq");
        await Wait("document.querySelector('.authorization-loading .spinner')");
        WebSheetProgressBar.Visibility = Visibility.Collapsed; BtnWebSheetRetry.Visibility = Visibility.Visible;
        TxtWebSheetLoadingMsg.Text = "隔离官方授权链接请求失败";
        await Wait("document.querySelector('.authorization-viewport .alert--danger')");
        await Capture("main-web-error");
        await WebViewEnvironmentManager.Shared.InitializeShellAsync(WebSheetWebView);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WebSheetWebView.CoreWebView2.NavigationCompleted += (_, _) => ready.TrySetResult();
        WebSheetWebView.CoreWebView2.NavigateToString("<html><body style='margin:0;background:#20362c;color:white'><button style='margin:32px 24px;width:160px;height:40px' onclick='window.clicked=(window.clicked||0)+1'>本地授权夹具</button><p>Local fixture. No account or remote authorization.</p></body></html>");
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
        BtnWebSheetRetry.Visibility = WebSheetLoadingPanel.Visibility = Visibility.Collapsed; WebSheetWebView.Visibility = Visibility.Visible;
        await Wait("document.querySelector('.authorization-viewport') && !document.querySelector('.authorization-loading') && !document.querySelector('.authorization-viewport .alert')");
        var geometryWait = System.Diagnostics.Stopwatch.StartNew();
        while (WebSheetHost.Visibility != Visibility.Visible || WebSheetHost.ActualWidth < 100 || WebSheetHost.ActualHeight < 100)
        { if (geometryWait.Elapsed.TotalSeconds > 10) throw new Exception("Native authorization viewport not positioned"); await Task.Delay(25); }
        await Task.Delay(50);
        using (var viewBounds = JsonDocument.Parse(await surface.Core!.ExecuteScriptAsync("document.querySelector('.authorization-viewport').getBoundingClientRect().toJSON()")))
        {
            var rect = viewBounds.RootElement;
            var nativePosition = WebSheetHost.TransformToVisual(ShellRoot).TransformPoint(new Windows.Foundation.Point());
            if (Math.Abs(nativePosition.X - rect.GetProperty("left").GetDouble()) > 1 ||
                Math.Abs(nativePosition.Y - rect.GetProperty("top").GetDouble()) > 1 ||
                Math.Abs(WebSheetHost.ActualWidth - rect.GetProperty("width").GetDouble()) > 1 ||
                Math.Abs(WebSheetHost.ActualHeight - rect.GetProperty("height").GetDouble()) > 1)
                throw new InvalidOperationException("Measured authorization viewport differs from the native WebView bounds.");
        }
        if (useDesktopPointer)
            await HeroNativeSmoke.ClickAsync(this, surface, "(()=>{const r=document.querySelector('.authorization-viewport').getBoundingClientRect();return {x:r.left+104,y:r.top+52}})()");
        else
        {
            foreach (string type in new[] { "mousePressed", "mouseReleased" })
                await WebSheetWebView.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                    JsonSerializer.Serialize(new { type, x = 104, y = 52, button = "left", clickCount = 1 }));
        }
        if (await WebSheetWebView.CoreWebView2.ExecuteScriptAsync("window.clicked===1") != "true")
        {
            await Capture("main-web-input-failure");
            throw new Exception($"HeroUI official-web frame does not align with native browser mouse input: window={AppWindow.Position}; native={WebSheetHost.Margin},{WebSheetHost.ActualWidth},{WebSheetHost.ActualHeight}");
        }
        await Capture("main-web-fixture");
        AppWindow.ResizeClient(new(480, 680)); await Task.Delay(300);
        await VerifyModalBounds();
        if (WebSheetHost.Margin.Left + WebSheetHost.Width > ShellRoot.ActualWidth + 1) throw new Exception("Responsive native authorization viewport overflows");
        report.Add("WEB responsive geometry=" + await surface.Core!.ExecuteScriptAsync("({viewport:document.querySelector('.authorization-viewport').getBoundingClientRect().toJSON(),body:document.querySelector('.modal__body').getBoundingClientRect().toJSON(),footer:document.querySelector('.modal__footer').getBoundingClientRect().toJSON(),dialog:document.querySelector('[role=dialog]').getBoundingClientRect().toJSON(),height:innerHeight})") +
            $"; native={WebSheetHost.Margin.Left},{WebSheetHost.Margin.Top},{WebSheetHost.Width},{WebSheetHost.Height}; actual={WebSheetHost.ActualWidth},{WebSheetHost.ActualHeight}; root={ShellRoot.ActualWidth},{ShellRoot.ActualHeight}");
        await Capture("main-web-small");
        if (useDesktopPointer)
            await HeroNativeSmoke.ClickAsync(this, surface, "(()=>{const r=document.querySelector('.modal__footer button').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})()");
        else await Click("取消");
        await Wait("!document.querySelector('[role=dialog]')");
        if (Shown(WebSheetHost) || surface.Height != 64) throw new Exception("Web cancel did not release presentation");
        AppWindow.Resize(new(1800, 900)); await Task.Delay(200);
        report.Add(useDesktopPointer
            ? "WEB HeroUI loading/error -> isolated native viewport actual OS click aligned -> narrow footer actual OS cancel disposed controller"
            : "WEB HeroUI loading/error -> native viewport matches DOM geometry and embedded WebView receives input -> narrow footer cancellation releases controller");

        var popup = await _popups.OpenAsync(tab, surface.Core!, "hero-local-fixture", true, p =>
        { p.HasContent = true; p.Surface.BeginLoad(); return Task.CompletedTask; }, CancellationToken.None);
        await Wait("document.querySelector('.main-loading .spinner') && document.body.innerText.includes('正在打开渠道网页')");
        popup.Surface.CompleteLoad(false, "隔离子页面连接错误");
        await Wait("document.querySelector('.main-loading .alert--danger') && document.body.innerText.includes('返回游戏')");
        await Capture("main-popup-error");
        int retries = 0; popup.Surface.RetryRequested = () => retries++;
        await Click("重新连接"); if (retries != 1) throw new Exception("Popup retry command lost");
        popup.Surface.CompleteLoad(true, "");
        await Wait("!document.querySelector('.main-loading')");
        popup.Surface.CompleteLoad(false, "隔离子页面再次失败"); await Wait("document.querySelector('.main-loading .alert--danger')");
        await Click("返回游戏"); await popup.ClosedCompletion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Wait("!document.querySelector('.main-loading')");
        report.Add("POPUP actual controller HeroUI loading/failure/retry/success/return; native fallback retained; close releases controller");

        Task<bool> close = ConfirmHeroCloseAsync();
        await Wait("document.querySelector('[role=dialog]') && document.body.innerText.includes('关闭此窗口？')");
        await Capture("main-close-confirmation");
        await Click("取消");
        if (await close) throw new Exception("Close cancellation accepted");
        await Wait("!document.querySelector('[role=dialog]')");
        close = ConfirmHeroCloseAsync(); await Wait("document.querySelector('[role=dialog]')");
        await Click("关闭窗口");
        if (!await close || _tabs.Count < 1) throw new Exception("Close confirmation result incorrect");
        await Wait("!document.querySelector('[role=dialog]')");
        report.Add("CLOSE HeroUI Modal cancellation preserves tabs; explicit confirm routed; renderer returns to 64 DIP");
    }
}
#endif
