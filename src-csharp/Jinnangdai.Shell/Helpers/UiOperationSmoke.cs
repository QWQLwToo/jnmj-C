#if DEBUG
using System.Reflection;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

// Actual WinUI + production HeroUI bridge, with sandbox stores and CDP input.
// This is deliberately separate from physical-keyboard and multi-DPI acceptance.
internal static class UiOperationSmoke
{
    internal static async Task RunAsync(string root, SettingsService settings, IList<string> report)
    {
        var vault = new CredentialStore(Path.Combine(root, "operation-vault.json"));
        vault.Set("guanfu", "synthetic-account", "synthetic-password", "隔离账号", "fixture", verified: true);
        var plugins = new PluginStore(Path.Combine(root, "operation-plugins"));
        var window = new SettingsWindow(vault, plugins, new MarketplaceInstallStore(Path.Combine(root, "operation-market.json")));
        Window? componentWindow = null;
        var evidence = new List<object>();
        var messages = new List<JsonElement>();
        HeroWebSurface? failureSurface = null;
        CoreWebView2? componentFailureCore = null;
        try
        {
            window.AppWindow.MoveAndResize(new(60, 60, 1600, 1000)); window.ShowHeroSettings();
            var surface = (HeroWebSurface)Field("_heroSettings")!;
            failureSurface = surface;
            surface.Message += message => messages.Add(message.Clone());
            async Task<JsonElement> Eval(string code)
            {
                using var json = JsonDocument.Parse(surface.Core == null ? "false" : await surface.Core.ExecuteScriptAsync(code));
                return json.RootElement.Clone();
            }
            await Until(async () => surface.Core != null && (await Eval("Boolean(document.querySelector('.setting-card'))")).GetBoolean());
            await window.WaitForHeroPaintAsync().WaitAsync(TimeSpan.FromSeconds(20));
            surface.Children.OfType<WebView2>().First().Focus(FocusState.Programmatic);
            var core = surface.Core!;
            // DOM activation isolates event semantics from WinUI CDP pointer
            // scaling. Escape below is still dispatched through browser input.
            async Task Click(string selector) => await core.ExecuteScriptAsync("document.querySelector(" + JsonSerializer.Serialize(selector) + ")?.click()");
            async Task Pair(long cursor, string action, string expected)
            {
                try { await Until(() => Task.FromResult(DiagnosticLog.ReadEvents(cursor, 2000).Any(e => e.Action == action && e.Phase == "completed"))); }
                catch { throw new Exception("Missing operation terminal: " + action + "; events=" + JsonSerializer.Serialize(DiagnosticLog.ReadEvents(cursor, 2000)) + "; messages=" + JsonSerializer.Serialize(messages.TakeLast(8))); }
                var events = DiagnosticLog.ReadEvents(cursor, 2000).Where(e => e.Action == action).ToArray();
                if (events.Length != 2 || events[0].Result != "accepted" || events[1].Result != expected || events[0].OperationId != events[1].OperationId)
                    throw new Exception("Bad operation pair: " + action + "=" + JsonSerializer.Serialize(events));
                evidence.Add(new { action, expected, events });
            }
            // Actual control -> native projection -> persistence -> terminal sink.
            long cursor = DiagnosticLog.OutputSequence;
            await Click("[role=switch]"); await Pair(cursor, "control", "success");
            report.Add("EVENT native settings switch: Web operationId preserved, accepted -> success after persistence");

            foreach (int width in new[] { 390, 1120 })
            foreach (bool motion in new[] { false, true })
            {
                window.AppWindow.ResizeClient(new(width, 844));
                settings.Update(s => s.UiAnimationsEnabled = motion);
                window.NavigateToSection("Appearance");
                await Until(async () => (await Eval("Boolean(document.querySelector('.select__trigger'))")).GetBoolean());
                await Until(async () => (await Eval("document.documentElement.dataset.motion === " + JsonSerializer.Serialize(motion ? "on" : "off"))).GetBoolean());
                for (int repeat = 0; repeat < 5; repeat++)
                {
                    await core.ExecuteScriptAsync("document.querySelector('.select__trigger').focus()");
                    await Key(core, "Enter", 13);
                    await Until(async () => (await Eval("Boolean(document.querySelector('[role=listbox]'))")).GetBoolean(), TimeSpan.FromMilliseconds(500));
                    var escapeWatch = System.Diagnostics.Stopwatch.StartNew();
                    await Key(core, "Escape", 27);
                    await Until(async () => (await Eval("!document.querySelector('.select__popover') && document.activeElement?.matches('.select__trigger')")).GetBoolean(), TimeSpan.FromMilliseconds(500));
                    evidence.Add(new { action = "select.escape", width, motion, repeat, closed = true, focused = true, closeMs = escapeWatch.Elapsed.TotalMilliseconds, timeoutMs = 500 });
                }
            }
            report.Add("ESCAPE native WebView2: widths 390/1120, verified dataset.motion on/off; 5 cycles per cell close Select and return trigger focus within fixed 500ms; records close latency; CDP keys, not physical keyboard");

            window.NavigateToSection("Plugins");
            await Until(async () => (await Eval("Boolean(document.querySelector('h1'))")).GetBoolean());
            async Task Send(object message) => await core.ExecuteScriptAsync("chrome.webview.postMessage(" + JsonSerializer.Serialize(message) + ")");
            cursor = DiagnosticLog.OutputSequence;
            await Send(new { action = "plugin.install-url", operationId = Guid.NewGuid().ToString("N"), url = "http://invalid.test/plugin.js" });
            await Pair(cursor, "plugin.install-url", "failure");

            var backing = (StackPanel)Field("ContentPanel")!;
            var card = new StackPanel { Tag = "hero-card" };
            card.Children.Add(new TextBlock { Text = "操作生命周期隔离验证" }); card.Children.Add(new TextBlock { Text = "仅操作本轮 sandbox" });
            string valid = Path.Combine(root, "operation-fixture.js");
            await File.WriteAllTextAsync(valid, "// ==UserScript==\n// @name UI operation fixture\n// @version 1.0.0\n// ==/UserScript==\nwindow.operationFixture=true;");
            var install = typeof(SettingsWindow).GetMethod("InstallCustomAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (var (name, path, expected) in new[] { ("Install success", valid, "success"), ("Install failure", Path.Combine(root, "missing-fixture.js"), "failure") })
            {
                var button = new Button { Content = name };
                button.Click += async (_, _) => await (Task)install.Invoke(window, new object?[] { path, null })!;
                card.Children.Add(button);
                backing.Children.Add(card); Publish();
                await Until(async () => (await Eval("[...document.querySelectorAll('button')].some(b=>b.textContent.trim()===" + JsonSerializer.Serialize(name) + ")")).GetBoolean());
                await MarkFixtureButton(name);
                cursor = DiagnosticLog.OutputSequence;
                await Click("[data-operation-fixture]");
                await Pair(cursor, "control", expected);
                backing.Children.Remove(card); card.Children.Remove(button);
            }
            report.Add("EVENT real PluginStore sandbox install success + missing-file failure remain paired with original Web control ID; swallowed toast errors do not become success");

            var delayed = new Button { Content = "Delayed failure" };
            delayed.Click += async (_, _) => { using var pending = UiOperationRecord.Current?.Hold(); await Task.Delay(400); UiOperationRecord.Current?.Fail(); };
            card.Children.Add(delayed); backing.Children.Add(card); Publish();
            await Until(async () => (await Eval("[...document.querySelectorAll('button')].some(b=>b.textContent.trim()==='Delayed failure')")).GetBoolean());
            await MarkFixtureButton("Delayed failure");
            cursor = DiagnosticLog.OutputSequence;
            await Click("[data-operation-fixture]");
            var early = DiagnosticLog.ReadEvents(cursor, 2000).Where(e => e.Action == "control").ToArray();
            if (early.Length != 1 || early[0].Result != "accepted") throw new Exception("Async control was completed before its task");
            await Pair(cursor, "control", "failure"); backing.Children.Remove(card);
            report.Add("EVENT async native control has only accepted while pending, then exactly one failure after completion");

            window.NavigateToSection("Accounts");
            await Until(async () => (await Eval("Boolean(document.querySelector('.account-card'))")).GetBoolean());
            cursor = DiagnosticLog.OutputSequence;
            await Click(".account-card button:last-child");
            await Until(async () => (await Eval("Boolean(document.querySelector('[role=dialog]'))")).GetBoolean());
            await Send(new { action = "dialog", id = Field("_heroDialogId"), result = "close", operationId = Guid.NewGuid().ToString("N") });
            await Pair(cursor, "account.remove", "cancelled");
            report.Add("EVENT credential deletion cancellation has same ID; synthetic vault preserved");

            using (var capture = File.Create(Path.Combine(root, "report", "settings-events.png")))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, capture.AsRandomAccessStream());

            // Exercise the actual injected JS on a real browser engine and native HWND.
            var view = new WebView2(); componentWindow = new Window { Title = "组件事件隔离复测", Content = view };
            componentWindow.AppWindow.MoveAndResize(new(80, 80, 800, 600)); componentWindow.Activate();
            var environment = await CoreWebView2Environment.CreateWithOptionsAsync(null, Path.Combine(root, "component-webview"), new CoreWebView2EnvironmentOptions());
            await view.EnsureCoreWebView2Async(environment); var componentCore = view.CoreWebView2;
            componentFailureCore = componentCore;
            view.Focus(FocusState.Programmatic);
            componentCore.NavigateToString("<html><body><div id='jnd-panel'><button id='ok'>Sync success</button><button id='bad'>Sync failure</button><button id='asyncok'>Async success</button><button id='asyncbad'>Async failure</button></div><div id='bgDiv'><button id='dxc'>Small sheet success</button><button id='dxcbad'>Small sheet failure</button></div></body></html>");
            await Until(async () => await componentCore.ExecuteScriptAsync("Boolean(document.querySelector('#ok'))") == "true");
            string token = Guid.NewGuid().ToString("N");
            await componentCore.ExecuteScriptAsync("window.__JND_REPORT_TOKEN=" + JsonSerializer.Serialize(token) + ";window.__JND_INJECTED_COMPONENTS={runtime:true,daxiaochao:true};");
            await componentCore.ExecuteScriptAsync(ComponentOperationBridge.Install);
            await componentCore.ExecuteScriptAsync("window.fixtureInputs=[];for(const type of ['keydown','keypress','click'])document.addEventListener(type,e=>window.fixtureInputs.push({type,trusted:e.isTrusted,target:e.target.id}),true)");
            await componentCore.ExecuteScriptAsync("document.querySelector('#ok').addEventListener('click',()=>{document.body.dataset.ok='true'});document.querySelector('#bad').onclick=()=>{throw new Error('synthetic failure')};document.querySelector('#asyncok').onclick=()=>new Promise(resolve=>setTimeout(resolve,150));document.querySelector('#asyncbad').onclick=()=>Promise.reject(new Error('synthetic rejection'));document.querySelector('#dxc').onclick=()=>{};document.querySelector('#dxcbad').onclick=()=>{throw new Error('synthetic failure')};");
            var ledger = new ComponentOperationLedger();
            componentCore.WebMessageReceived += (_, args) => { using var doc = JsonDocument.Parse(args.WebMessageAsJson); ledger.Accept(doc.RootElement, token, 1); };
            foreach (var (id, expected) in new[] { ("ok", "success"), ("bad", "failure"), ("asyncok", "success"), ("asyncbad", "failure"), ("dxc", "success"), ("dxcbad", "failure") })
            {
                cursor = DiagnosticLog.OutputSequence;
                await componentCore.ExecuteScriptAsync("document.querySelector('#" + id + "').focus()");
                await Key(componentCore, "Enter", 13);
                await Pair(cursor, "activate-control", expected);
            }
            report.Add("EVENT real WebView2 injected component callbacks: sync success/throw, Promise resolve/reject, both pouch and small-sheet sources; CDP Enter keys, no physical keyboard/account/network");
            await File.WriteAllTextAsync(Path.Combine(root, "report", "operation-events.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
            report.Add("UI_OPERATIONS_PASSED");

            object? Field(string name) => typeof(SettingsWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
            void Publish()
            {
                typeof(SettingsWindow).GetMethod("PublishHeroSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            }
            async Task MarkFixtureButton(string name) => await core.ExecuteScriptAsync("document.querySelectorAll('[data-operation-fixture]').forEach(b=>b.removeAttribute('data-operation-fixture'));[...document.querySelectorAll('button')].find(b=>b.textContent.trim()===" + JsonSerializer.Serialize(name) + ")?.setAttribute('data-operation-fixture','')");
        }
        catch
        {
            if (componentFailureCore is { } diagnosticCore)
                await File.WriteAllTextAsync(Path.Combine(root, "report", "component-diagnostics.json"), await diagnosticCore.ExecuteScriptAsync("({inputs:window.fixtureInputs,hooks:Boolean(window.__JND_COMPONENT_OPERATION_HOOKS?.invoke),active:document.activeElement?.id,focused:document.hasFocus(),completed:document.body.dataset.ok})"));
            await File.WriteAllTextAsync(Path.Combine(root, "report", "partial-events.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
            if (failureSurface?.Core is { } failedCore)
            {
                using var capture = File.Create(Path.Combine(root, "report", "failure.png"));
                await failedCore.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, capture.AsRandomAccessStream());
            }
            throw;
        }
        finally { componentWindow?.Close(); window.Close(); }
    }

    private static async Task Until(Func<Task<bool>> test, TimeSpan? timeout = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan limit = timeout ?? TimeSpan.FromSeconds(20);
        while (true)
        {
            bool passed = await test();
            if (watch.Elapsed > limit) throw new TimeoutException($"UI operation fixture timed out after {limit.TotalMilliseconds}ms");
            if (passed) return;
            await Task.Delay((int)Math.Clamp((limit - watch.Elapsed).TotalMilliseconds, 1, 25));
        }
    }
    private static async Task Key(CoreWebView2 core, string key, int virtualKey)
    {
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(new { type = "keyDown", key, code = key, windowsVirtualKeyCode = virtualKey, text = key == "Enter" ? "\r" : "" }));
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(new { type = "keyUp", key, code = key, windowsVirtualKeyCode = virtualKey }));
    }
}
#endif
