#if DEBUG
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

// A real WinUI host using production environment/popup ownership. All browser
// requests are fulfilled locally or denied, including requests from user code.
// This deliberately does not emulate an authenticated game session.
internal static class NativeBrowserSmoke
{
    internal static async Task RunAsync()
    {
        var args = Environment.GetCommandLineArgs();
        string? Option(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
        int Number(string name, int fallback) => int.TryParse(Option(name), out int n) ? n : fallback;
        string output = Path.GetFullPath(Option("--output") ?? Path.Combine("artifacts", "native-stability", Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(output);
        string work = Path.Combine(Path.GetTempPath(), "jnd-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var views = new List<WebView2>(); var failures = new List<string>();
        var fixtureStreams = new Dictionary<CoreWebView2, ResponseStreamRegistry>(ReferenceEqualityComparer.Instance);
        var root = new Grid(); var window = new Window { Content = root, Title = "锦囊妙计 · 原生隔离验证" };
        window.AppWindow.MoveAndResize(new(-20000, -20000, 960, 720)); window.Activate();
        var manager = new WebViewEnvironmentManager(work, Option("--runtime"), !args.Contains("--gpu-off"));
        var popupHost = new Grid(); root.Children.Add(popupHost); Canvas.SetZIndex(popupHost, 100);
        object? visibleOwner = null;
        var popups = new BrowserPopupManager(window.DispatcherQueue, popupHost, owner => ReferenceEquals(owner, visibleOwner));
        var storage = new GmStorageHost(Path.Combine(work, "gm"));
        var sampler = new PerformanceSampler();
        var expectedFailure = false; int popupCreated = 0, popupClosed = 0;
        var popupViews = new List<BrowserPopupManager.Popup>();
        var watch = Stopwatch.StartNew();
        void Record(string stage, object? detail = null)
        {
            var entry = new { stage, elapsedMs = watch.ElapsedMilliseconds, detail };
            File.AppendAllText(Path.Combine(output, "events.jsonl"), JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        void ReleaseFixtureStreams(CoreWebView2 core)
        { if (fixtureStreams.Remove(core, out var streams)) streams.Dispose(); }
        PerformanceSample CaptureSample(CoreWebView2Environment environment, int tabCount)
        {
            var processes = environment.GetProcessInfos().GroupBy(process => process.ProcessId)
                .ToDictionary(group => (int)group.Key, group => group.First().Kind.ToString());
            processes[Environment.ProcessId] = "Client";
            return sampler.Capture(processes, tabCount);
        }
        var plugins = new List<PluginMeta>();
        try
        {
            string scripts = Option("--scripts") ?? "both";
            string source = Option("--script-dir") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "jinnangdai-micro", "plugins");
            foreach (var file in scripts == "none" ? Array.Empty<string>() : scripts == "login" ? new[] { "1-4-8.user.js" } : scripts == "chess" ? new[] { "v2-0-4-1.user.js" } : new[] { "1-4-8.user.js", "v2-0-4-1.user.js" })
            {
                string original = Path.Combine(source, file); byte[] bytes = await File.ReadAllBytesAsync(original);
                string copy = Path.Combine(work, file); await File.WriteAllBytesAsync(copy, bytes);
                var plugin = PluginStore.ParseHeader(await File.ReadAllTextAsync(copy)); plugin.Id = PluginStore.SlugOf(file); plugins.Add(plugin);
                Record("script-copy", new { plugin.Name, plugin.Version, sha256 = Convert.ToHexString(SHA256.HashData(bytes)), bytes = bytes.Length });
            }
            string code = CustomPluginScript.BuildCode(plugins);
            async Task ConfigureAsync(CoreWebView2 core, object owner, int slot)
            {
                var responseStreams = new ResponseStreamRegistry();
                fixtureStreams.Add(core, responseStreams);
                if (owner is BrowserPopupManager.Popup popup) popup.ClosedCallbacks.Add(() => ReleaseFixtureStreams(core));
                core.NavigationStarting += (_, e) => { responseStreams.Clear(); Record("navigation", new { slot, uri = e.Uri }); };
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested += (_, e) =>
                {
                    var uri = new Uri(e.Request.Uri);
                    bool local = uri.Host == "web.sanguosha.com";
                    string body = local ? uri.AbsolutePath.EndsWith("frame.html", StringComparison.Ordinal) ? FrameHtml : Html : "Blocked by isolated native fixture";
                    var stream = responseStreams.TryTrack(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body)), 128);
                    if (stream == null)
                    {
                        e.Response = core.Environment.CreateWebResourceResponse(null, 503, "Fixture response limit", "Cache-Control: no-store");
                        return;
                    }
                    try { e.Response = core.Environment.CreateWebResourceResponse(stream.AsRandomAccessStream(), local ? 200 : 403, local ? "OK" : "Blocked", "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store"); }
                    catch { stream.Dispose(); throw; }
                };
                core.ProcessFailed += (_, e) =>
                {
                    string failure = e.ProcessFailedKind + ":" + e.ExitCode;
                    Record("process-failed", new { failure, expected = expectedFailure }); if (!expectedFailure) failures.Add(failure);
                };
                core.NewWindowRequested += (_, e) => popups.Request(e, owner, core, async popup =>
                {
                    popupCreated++; popup.ClosedCallbacks.Add(() => popupClosed++);
                    popupViews.Add(popup); popup.ClosedCallbacks.Add(() => popupViews.Remove(popup));
                    await ConfigureAsync(popup.View.CoreWebView2, popup, slot);
                }, CancellationToken.None);
                core.FrameCreated += (_, e) => e.Frame.WebMessageReceived += (_, m) => Record("iframe-message", m.WebMessageAsJson);
                core.WebMessageReceived += async (_, e) =>
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(e.WebMessageAsJson); var m = doc.RootElement;
                        if (m.TryGetProperty("action", out var action) && action.GetString() == "state")
                            Record("plugin-state", new { id = m.GetProperty("id").GetString(), state = m.GetProperty("state").GetString(), error = m.GetProperty("error").GetString() });
                        else if (m.TryGetProperty("requestId", out var request))
                        {
                            string? error = null;
                            if (action.GetString() == "set") await storage.SetValueAsync(slot, "custom-" + m.GetProperty("id").GetString(), m.GetProperty("key").GetString()!, m.GetProperty("value").Clone(), m.GetProperty("token").GetString());
                            else if (action.GetString() == "delete") await storage.DeleteValueAsync(slot, "custom-" + m.GetProperty("id").GetString(), m.GetProperty("key").GetString()!, m.GetProperty("token").GetString());
                            else error = "Network is disabled in the native fixture";
                            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-custom-result", token = m.GetProperty("token").GetString(), requestId = request.GetInt32(), value = true, error }));
                        }
                    }
                    catch (Exception ex) when (ex is JsonException or System.Runtime.InteropServices.COMException or InvalidOperationException) { Record("message-ended", ex.GetType().Name); }
                };
                await core.AddScriptToExecuteOnDocumentCreatedAsync(CustomPluginScript.BuildStorageInitialization(plugins, slot, storage));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(string.IsNullOrWhiteSpace(code) ? "void 0;" : code);
            }
            async Task<WebView2> OpenAsync(int slot)
            {
                var view = new WebView2 { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
                root.Children.Add(view); views.Add(view);
                visibleOwner = view; popups.RefreshPresentation();
                await manager.InitializeAsync(view, slot);
                await ConfigureAsync(view.CoreWebView2, view, slot);
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2DOMContentLoadedEventArgs> loaded = (_, _) => ready.TrySetResult();
                view.CoreWebView2.DOMContentLoaded += loaded;
                view.CoreWebView2.Navigate("https://web.sanguosha.com/x/pc/index.html");
                try { await ready.Task.WaitAsync(TimeSpan.FromSeconds(20)); }
                finally { view.CoreWebView2.DOMContentLoaded -= loaded; }
                await view.CoreWebView2.ExecuteScriptAsync($"if(localStorage.slot&&localStorage.slot!=='{slot}')throw Error('profile leak');localStorage.slot='{slot}';document.cookie='slot={slot};path=/;secure';");
                Record("opened", new { slot, profile = view.CoreWebView2.Profile.ProfileName, runtime = view.CoreWebView2.Environment.BrowserVersionString });
                return view;
            }
            async Task CloseAsync(WebView2 view)
            {
                await popups.CloseOwnedAsync(view); await Task.Yield();
                var core = view.CoreWebView2;
                view.Close();
                if (core != null) ReleaseFixtureStreams(core);
                root.Children.Remove(view); views.Remove(view);
                if (ReferenceEquals(visibleOwner, view)) visibleOwner = null;
            }
            async Task UntilAsync(Func<bool> predicate, string label)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (!predicate()) await Task.Delay(25, timeout.Token);
                Record(label);
            }
            int cycles = Math.Clamp(Number("--cycles", 0), 0, 200);
            if (args.Contains("--edges"))
            {
                var owner = await OpenAsync(1);
                int nativeWindowCount = NativeWindowCount();
                await owner.CoreWebView2.ExecuteScriptAsync("window.openerMarker='account-1';window.fixturePopup=window.open('','fixture-blank');");
                await UntilAsync(() => popupViews.Count == 1 && popupViews[0].Ready.Task.IsCompleted, "edge-blank-ready");
                var blank = popupViews[0];
                if (popups.Presented != null || NativeWindowCount() != nativeWindowCount) throw new Exception("Empty helper opened a visible/native window");
                await owner.CoreWebView2.ExecuteScriptAsync("fixturePopup.document.write('<!doctype html><html><body><form><input placeholder=authorization></form></body></html>');fixturePopup.document.close();");
                await UntilAsync(() => ReferenceEquals(popups.Presented, blank), "edge-written-content-presented");
                if (await blank.View.CoreWebView2.ExecuteScriptAsync("opener.openerMarker") != "\"account-1\"" ||
                    blank.View.CoreWebView2.Profile.ProfileName != owner.CoreWebView2.Profile.ProfileName) throw new Exception("Opener/profile was not preserved");
                visibleOwner = new object(); popups.RefreshPresentation();
                if (popups.Presented != null || blank.Surface.Visibility != Visibility.Collapsed) throw new Exception("Popup leaked into another account");
                visibleOwner = owner; popups.RefreshPresentation();
                if (!ReferenceEquals(popups.Presented, blank)) throw new Exception("Account popup did not restore");
                foreach (int width in new[] { 480, 683, 960 })
                {
                    blank.Surface.Width = width; blank.Surface.HorizontalAlignment = HorizontalAlignment.Left;
                    blank.Surface.UpdateLayout();
                    await CaptureChromeAsync(blank.Surface, output, $"inline-page-{width}.png");
                }
                blank.Surface.Width = double.NaN; blank.Surface.HorizontalAlignment = HorizontalAlignment.Stretch;
                blank.Surface.CompleteLoad(false, "隔离测试：网络暂时不可用");
                await CaptureChromeAsync(blank.Surface, output, "inline-page-error.png");
                blank.Surface.CompleteLoad(true, "");
                blank.Surface.CloseRequested?.Invoke();
                await UntilAsync(() => popups.Count == 0, "edge-inline-return-closed");
                if (await owner.CoreWebView2.ExecuteScriptAsync("fixturePopup.closed") != "true") throw new Exception("Popup close did not reach the opener handle");

                var background = await popups.OpenAsync(owner, owner.CoreWebView2, "fixture-background", false, _ => Task.CompletedTask, CancellationToken.None);
                background.View.CoreWebView2.Navigate("https://web.sanguosha.com/auth");
                await UntilAsync(() => background.HasContent, "edge-background-ready");
                if (popups.Presented != null) throw new Exception("Background script page stole the foreground");
                popups.Show(background);
                if (!ReferenceEquals(popups.Presented, background)) throw new Exception("Background page could not be shown");
                await popups.CloseOwnedAsync(owner);

                await owner.CoreWebView2.ExecuteScriptAsync("window.fixturePopup=window.open('https://web.sanguosha.com/auth','fixture-parent');");
                await UntilAsync(() => popups.Count == 1 && popupViews.Count == 1 && popupViews[0].Ready.Task.IsCompletedSuccessfully, "edge-parent-ready");
                var parentPopup = popupViews[0];
                await UntilAsync(() => ReferenceEquals(popups.Presented, parentPopup), "edge-url-presented-inline");
                if (NativeWindowCount() != nativeWindowCount) throw new Exception("Channel page opened a separate native window");
                await parentPopup.View.CoreWebView2.ExecuteScriptAsync("window.open('https://web.sanguosha.com/auth','fixture-nested');");
                await UntilAsync(() => popups.Count == 2, "edge-nested-created");
                await CloseAsync(owner);
                await UntilAsync(() => popups.Count == 0 && popupClosed == popupCreated, "edge-descendants-closed");
                if (popupHost.Children.Count != 0 || popups.Presented != null) throw new Exception("Inline page visual was retained after closing");

                owner = await OpenAsync(1);
                var configuring = new TaskCompletionSource<BrowserPopupManager.Popup>(TaskCreationOptions.RunContinuationsAsynchronously);
                var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var opening = popups.OpenAsync(owner, owner.CoreWebView2, "fixture-initializing", false, async popup =>
                {
                    configuring.TrySetResult(popup);
                    await resume.Task;
                }, CancellationToken.None);
                var initializing = await configuring.Task.WaitAsync(TimeSpan.FromSeconds(20));
                int closedOnce = 0; initializing.ClosedCallbacks.Add(() => closedOnce++);
                popups.QueueClose(initializing); popups.QueueClose(initializing);
                try
                {
                    try { await opening.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Closing initialization succeeded unexpectedly"); }
                    catch (InvalidOperationException ex) when (ex.InnerException is OperationCanceledException) { }
                    await initializing.ClosedCompletion.Task.WaitAsync(TimeSpan.FromSeconds(5));
                }
                finally { resume.TrySetResult(); }
                if (closedOnce != 1) throw new Exception("Initializing popup was released more than once");
                Record("edge-initialization-close-passed");

                opening = popups.OpenAsync(owner, owner.CoreWebView2, "fixture-native-initializing", false, _ => Task.CompletedTask, CancellationToken.None);
                var closing = popups.CloseOwnedAsync(owner);
                try { await opening; throw new Exception("Closing native initialization succeeded unexpectedly"); }
                catch (InvalidOperationException ex) when (ex.InnerException is OperationCanceledException) { }
                await closing.WaitAsync(TimeSpan.FromSeconds(20));
                await CloseAsync(owner);
                Record("edge-native-initialization-close-passed");

                owner = await OpenAsync(1);
                var nestedParent = await popups.OpenAsync(owner, owner.CoreWebView2, "fixture-nested-owner", false,
                    popup => { popup.ChildOwner = new object(); return Task.CompletedTask; }, CancellationToken.None);
                var childConfigured = new TaskCompletionSource<BrowserPopupManager.Popup>(TaskCreationOptions.RunContinuationsAsynchronously);
                var childResume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var nestedOpening = popups.OpenAsync(nestedParent.ChildOwner!, nestedParent.View.CoreWebView2, "fixture-nested-initializing", false, async popup =>
                {
                    childConfigured.TrySetResult(popup);
                    await childResume.Task;
                }, CancellationToken.None);
                var nestedInitializing = await childConfigured.Task.WaitAsync(TimeSpan.FromSeconds(20));
                var parentClosing = popups.CloseOwnedAsync(owner);
                try
                {
                    await parentClosing.WaitAsync(TimeSpan.FromSeconds(5));
                    if (!nestedParent.Closed || !nestedInitializing.Closed || popups.Count != 0)
                        throw new Exception("Closing an owner did not retire its pending descendant");
                }
                finally { childResume.TrySetResult(); }
                try { await nestedOpening.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Closing nested initialization succeeded unexpectedly"); }
                catch (InvalidOperationException ex) when (ex.InnerException is OperationCanceledException) { }
                await CloseAsync(owner);
                Record("edge-nested-initialization-close-passed");

                owner = await OpenAsync(1);
                object popupOwner = owner;
                var popupParent = owner.CoreWebView2;
                var chain = new List<BrowserPopupManager.Popup>();
                for (int depth = 0; depth < 8; depth++)
                {
                    var popup = await popups.OpenAsync(popupOwner, popupParent, "fixture-deep", false, _ => Task.CompletedTask, CancellationToken.None);
                    chain.Add(popup);
                    popupOwner = popup;
                    popupParent = popup.View.CoreWebView2;
                }
                try { await popups.OpenAsync(popupOwner, popupParent, "fixture-over-limit", false, _ => Task.CompletedTask, CancellationToken.None); throw new Exception("Popup budget did not cover descendants"); }
                catch (InvalidOperationException ex) when (ex.Message == "Popup controller limit reached") { }
                var closeOrder = new List<BrowserPopupManager.Popup>();
                foreach (var popup in chain) popup.ClosedCallbacks.Add(() => closeOrder.Add(popup));
                await CloseAsync(owner);
                if (!closeOrder.SequenceEqual(chain.AsEnumerable().Reverse()) || popups.Count != 0 || popupHost.Children.Count != 0)
                    throw new Exception("Nested controllers were not released in child-first order");
                Record("edge-popup-budget-and-close-order-passed");

                var failed = await manager.GetEnvironmentAsync(); int generation = manager.Generation;
                Func<CoreWebView2Environment, Task> rejectOnce = _ => Task.FromException(new IOException("Injected transient recovery preparation failure"));
                manager.PreparingRecovery += rejectOnce;
                try { await manager.RecoverAsync(failed); throw new Exception("Recovery fault was not surfaced"); }
                catch (IOException) { }
                finally { manager.PreparingRecovery -= rejectOnce; }
                var recovered = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => manager.RecoverAsync(failed)));
                if (manager.Generation != generation + 1 || recovered.Any(r => !ReferenceEquals(r, recovered[0]))) throw new Exception("Retry did not coalesce a failed recovery");
                Record("edge-failed-recovery-retry-passed");
            }
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                var view = await OpenAsync(1); int before = popupCreated;
                await view.CoreWebView2.ExecuteScriptAsync("window.fixturePopup=window.open('', 'fixture-auth');");
                await UntilAsync(() => popupCreated > before && popups.Count == 1, "popup-created");
                await Task.Delay(40);
                if (popups.Presented != null) throw new Exception("Empty channel helper covered the game");
                await view.CoreWebView2.ExecuteScriptAsync("window.secondPopup=window.open('', 'fixture-auth');");
                await Task.Delay(60);
                if (popupCreated != before + 1) throw new Exception("Named popup was duplicated");
                if (cycle % 2 == 0)
                {
                    await view.CoreWebView2.ExecuteScriptAsync("fixturePopup.location='https://web.sanguosha.com/auth';setTimeout(()=>fixturePopup.close(),50)");
                    await UntilAsync(() => popups.Count == 0 && popupClosed == popupCreated, "popup-self-closed");
                }
                await CloseAsync(view);
                await UntilAsync(() => popups.Count == 0 && popupClosed == popupCreated, "parent-closed");
                if (fixtureStreams.Count != 0) throw new Exception("A closed tab retained fixture response streams");
                if (cycle % 10 == 9)
                {
                    var cycleSample = CaptureSample(await manager.GetEnvironmentAsync(), 0);
                    Record("cycle-memory", new { cycle = cycle + 1, sample = cycleSample,
                        activeResponseStreams = fixtureStreams.Values.Sum(registry => registry.Count) });
                }
            }
            int count = Math.Clamp(Number("--tabs", 1), 1, 8);
            if (args.Contains("--concurrent")) await Task.WhenAll(Enumerable.Range(1, count).Select(OpenAsync));
            else for (int i = 1; i <= count; i++) { await OpenAsync(i); await Task.Delay(100); }
            long startupMs = watch.ElapsedMilliseconds;
            var env = await manager.GetEnvironmentAsync();
            if (args.Contains("--faults"))
            {
                expectedFailure = true;
                int previousGeneration = manager.Generation;
                manager.PreparingRecovery += async failed => { foreach (var view in views.ToArray()) await CloseAsync(view); };
                using (var browser = Process.GetProcessById((int)views[0].CoreWebView2.BrowserProcessId)) browser.Kill();
                await Task.Delay(500);
                var replacements = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => manager.RecoverAsync(env)));
                if (manager.Generation != previousGeneration + 1 || replacements.Any(r => !ReferenceEquals(r, replacements[0]))) throw new Exception("Shared recovery recreated environment more than once");
                env = replacements[0]; for (int i = 1; i <= count; i++) await OpenAsync(i);
                expectedFailure = false; Record("shared-recovery-passed", manager.Generation);
                expectedFailure = true;
                try { await views[0].CoreWebView2.CallDevToolsProtocolMethodAsync("Page.crash", "{}").AsTask().WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.COMException) { }
                await Task.Delay(250); await CloseAsync(views[0]); var restored = await OpenAsync(1); views.Remove(restored); views.Insert(0, restored); expectedFailure = false;
                Record("renderer-reopen-passed");
            }
            int duration = Math.Clamp(Number("--seconds", 5), 1, 7200); var running = Stopwatch.StartNew();
            var pulses = new int[count]; int samples = 0;
            while (running.Elapsed.TotalSeconds < duration)
            {
                await Task.Delay(1000);
                int active = samples++ / 10 % count;
                for (int i = 0; i < views.Count; i++)
                {
                    views[i].Visibility = i == active ? Visibility.Visible : Visibility.Collapsed;
                    views[i].CoreWebView2.MemoryUsageTargetLevel = i == active || running.Elapsed.TotalSeconds < 5 ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
                    if (samples % 5 != 0) continue;
                    int pulse = int.Parse(await views[i].CoreWebView2.ExecuteScriptAsync("window.fixturePulses"));
                    Record("heartbeat", new { i, previous = pulses[i], pulse, source = views[i].CoreWebView2.Source });
                    if (pulse <= pulses[i]) throw new Exception("Background heartbeat stopped: " + i);
                    pulses[i] = pulse;
                    string saved = await views[i].CoreWebView2.ExecuteScriptAsync("localStorage.slot");
                    var cookies = await views[i].CoreWebView2.CookieManager.GetCookiesAsync("https://web.sanguosha.com/");
                    if (saved != JsonSerializer.Serialize((i + 1).ToString()) || cookies.Single(c => c.Name == "slot").Value != (i + 1).ToString()) throw new Exception("Profile isolation failed");
                }
                if (samples % 10 == 0)
                {
                    Record("sample", CaptureSample(env, count));
                    if (args.Contains("--reopen") && samples % 30 == 0) { var last = views[^1]; await CloseAsync(last); await OpenAsync(count); pulses[^1] = 0; Record("reopened", count); }
                }
                if (failures.Count != 0) throw new Exception(string.Join(",", failures));
            }
            foreach (var view in views.ToArray()) await CloseAsync(view);
            Record("post-close-sample", new { sample = CaptureSample(env, 0),
                activeResponseStreams = fixtureStreams.Values.Sum(registry => registry.Count) });
            if (fixtureStreams.Count != 0 || popups.Count != 0 || popupHost.Children.Count != 0)
                throw new Exception("The fixture retained browser resources after close");
            await Task.Delay(2000);
            Record("settled-close-sample", CaptureSample(env, 0));
            Record("passed", new { cycles, count, duration, popupCreated, popupClosed, manager.Generation, startupMs, failures });
            await File.WriteAllTextAsync(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { passed = true, cycles, count, duration, popupCreated, popupClosed, startupMs, runtime = env.BrowserVersionString }));
        }
        catch (Exception ex)
        {
            Record("failed", ex.ToString()); Environment.ExitCode = 1;
            await File.WriteAllTextAsync(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new { passed = false, error = ex.ToString() }));
        }
        finally
        {
            foreach (var view in views.ToArray())
            {
                try { await popups.CloseOwnedAsync(view); if (view.CoreWebView2 is { } core) ReleaseFixtureStreams(core); view.Close(); } catch (Exception ex) { Record("cleanup", ex.GetType().Name); }
            }
            foreach (var stream in fixtureStreams.Values) stream.Dispose();
            fixtureStreams.Clear();
            window.Close(); Application.Current.Exit();
            // Profiles may remain locked briefly after normal browser exit. Keep
            // the uniquely named temporary directory for diagnosis if necessary.
            try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
    private const string Html = """
    <!doctype html><html><head><meta charset="utf-8"><title>Isolated native browser fixture</title></head>
    <body><h1>Native fixture</h1><script>window.fixturePulses=0;setInterval(()=>fixturePulses++,250);</script>
    <iframe src="https://web.sanguosha.com/x/pc/frame.html"></iframe></body></html>
    """;
    private const string FrameHtml = "<!doctype html><html><body>Fixture frame<script>chrome.webview.postMessage({fixture:'iframe-ready'});</script></body></html>";

    private static async Task CaptureChromeAsync(FrameworkElement surface, string output, string name)
    {
        var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
        await bitmap.RenderAsync(surface);
        if (bitmap.PixelWidth == 0) throw new Exception("Inline page screenshot was empty");
        var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(output);
        var file = await folder.CreateFileAsync(name, Windows.Storage.CreationCollisionOption.ReplaceExisting);
        using var stream = await file.OpenAsync(Windows.Storage.FileAccessMode.ReadWrite);
        var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
        var pixels = await bitmap.GetPixelsAsync();
        using var reader = Windows.Storage.Streams.DataReader.FromBuffer(pixels);
        byte[] bytes = new byte[pixels.Length]; reader.ReadBytes(bytes);
        encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
            (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, bytes);
        await encoder.FlushAsync();
    }

    private delegate bool EnumWindow(nint handle, nint parameter);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindow callback, nint parameter);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);
    private static int NativeWindowCount()
    {
        int count = 0;
        EnumWindows((handle, _) => { GetWindowThreadProcessId(handle, out uint pid); if (pid == Environment.ProcessId && IsWindowVisible(handle)) count++; return true; }, 0);
        return count;
    }
}
#endif
