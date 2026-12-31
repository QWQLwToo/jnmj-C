using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    private static readonly List<object> Results = new();
    private static string Output = "", Root = "", Work = "";

    [STAThread]
    private static int Main(string[] args)
    {
        Root = Path.GetFullPath(args[0]);
        Output = Path.Combine(Root, "artifacts", "logic-audit");
        Work = Path.Combine(Output, "fixtures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Work);
        try
        {
            if (args.Contains("--slot-worker"))
            {
                var settings = new SettingsService(args[Array.IndexOf(args, "--slot-worker") + 1]);
                Console.WriteLine("ready");
                while (Console.ReadLine() is { } command && command != "exit")
                    if (command == "next") Console.WriteLine(settings.GetNextSlot());
                return 0;
            }
            if (args.Contains("--browser"))
            {
                ApplicationConfiguration.Initialize();
                using var window = new Form { Text = "Isolated logic audit", Width = 800, Height = 600, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-20000, -20000) };
                window.Shown += async (_, _) =>
                {
                    try { await BrowserAsync(window, args.FirstOrDefault(a => a.StartsWith("--runtime="))?[10..]); }
                    catch (Exception ex) { Record("browser-harness-error", false, new { error = ex.ToString() }); Environment.ExitCode = 1; }
                    finally { Write("browser-probes.json"); window.Close(); }
                };
                Application.Run(window);
            }
            else
            {
                CoreAsync().GetAwaiter().GetResult();
                Write("core-probes.json");
            }
            return Environment.ExitCode;
        }
        catch (Exception ex) { Record("harness-error", false, new { error = ex.ToString() }); Write("harness-error.json"); return 1; }
    }

    private static void Record(string id, bool reproduced, object evidence)
    {
        var item = new { id, reproduced, evidence };
        Results.Add(item);
        Console.WriteLine(JsonSerializer.Serialize(item));
    }

    private static void Write(string name) => File.WriteAllText(Path.Combine(Output, name), JsonSerializer.Serialize(new { capturedAt = DateTimeOffset.Now, fixtureDirectory = Work, results = Results }, new JsonSerializerOptions { WriteIndented = true }));

    private static string Source(string path) => File.ReadAllText(Path.Combine(Root, "src-csharp", path));

    private static async Task CoreAsync()
    {
        string multiPath = Path.Combine(Work, "multi-settings.json");
        var a = new SettingsService(multiPath);
        int firstA = a.GetNextSlot();
        var b = new SettingsService(multiPath);
        int firstB = b.GetNextSlot();
        int secondA = a.GetNextSlot();
        Record("F01-process-slot-collision", firstB == secondA, new { firstA, firstB, secondA, sameProfile = BrowserProfilePolicy.ProfileName(firstB) == BrowserProfilePolicy.ProfileName(secondA), scope = "Two real SettingsService instances model independent client processes" });

        string crossProcessPath = Path.Combine(Work, "cross-process-settings.json");
        Process StartWorker()
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string value in new[] { typeof(Program).Assembly.Location, Root, "--slot-worker", crossProcessPath }) info.ArgumentList.Add(value);
            return Process.Start(info)!;
        }
        async Task<int> Allocate(Process process)
        {
            await process.StandardInput.WriteLineAsync("next"); await process.StandardInput.FlushAsync();
            return int.Parse((await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)))!);
        }
        using (var processA = StartWorker())
        {
            if (await processA.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) != "ready") throw new IOException("Worker A failed");
            int slotA1 = await Allocate(processA);
            using var processB = StartWorker();
            if (await processB.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) != "ready") throw new IOException("Worker B failed");
            int slotB1 = await Allocate(processB), slotA2 = await Allocate(processA);
            await processA.StandardInput.WriteLineAsync("exit"); await processB.StandardInput.WriteLineAsync("exit");
            await Task.WhenAll(processA.WaitForExitAsync(), processB.WaitForExitAsync()).WaitAsync(TimeSpan.FromSeconds(10));
            Record("F01-two-process-confirmation", slotB1 == slotA2, new { slotA1, slotB1, slotA2, workersExited = processA.ExitCode == 0 && processB.ExitCode == 0, scope = "Two separate dotnet subprocesses executing production SettingsService; no production client/account opened" });
        }

        string corruptPath = Path.Combine(Work, "corrupt-settings.json");
        string corrupt = "{\"NextSlot\":73,\"LastEntry\":\"4399\",\"DisabledPlugins\":[\"daxiaochao\"],\"Restore\":";
        await File.WriteAllTextAsync(corruptPath, corrupt);
        var fallback = new SettingsService(corruptPath);
        int next = fallback.GetNextSlot(); // Same write performed while creating the first tab.
        Record("F06-corrupt-settings-overwrite", next == 1 && File.ReadAllText(corruptPath) != corrupt && fallback.LastPersistenceError == null, new { allocatedSlot = next, fallback.Current.LastEntry, disabledPlugins = fallback.Current.DisabledPlugins, originalPreserved = File.ReadAllText(corruptPath) == corrupt, backupExists = File.Exists(corruptPath + ".bak"), fallback.LastPersistenceError });

        string gmRoot = Path.Combine(Work, "gm-corrupt");
        string gmFile = Path.Combine(gmRoot, "slot-1", "custom-one.json");
        Directory.CreateDirectory(Path.GetDirectoryName(gmFile)!);
        const string corruptGm = "{\"existing-setting\":42,";
        await File.WriteAllTextAsync(gmFile, corruptGm);
        var gm = new GmStorageHost(gmRoot);
        object? initial = gm.GetValue(1, "custom-one", "existing-setting", null);
        string? readError = gm.LastPersistenceError;
        await gm.SetValueAsync(1, "custom-one", "new-setting", 1);
        Record("F09-corrupt-gm-overwrite", initial == null && readError == null && File.ReadAllText(gmFile) != corruptGm, new { readError, oldValueMissing = initial == null, keysAfterWrite = gm.ListValues(1, "custom-one"), originalPreserved = File.ReadAllText(gmFile) == corruptGm, gm.LastPersistenceError });

        int hangs = 0;
        for (int i = 0; i < 10; i++)
        {
            var scheduler = new TabWorkScheduler();
            using var lease = await scheduler.EnterAsync(() => false, default);
            using var cancel = new CancellationTokenSource();
            Task<IDisposable> waiting = scheduler.EnterAsync(() => false, cancel.Token);
            object gate = typeof(TabWorkScheduler).GetField("_gate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scheduler)!;
            Task cancellation;
            lock (gate)
            {
                // Hold the same production lock to force the valid interleaving:
                // token marked canceled, cancellation callback waiting for gate,
                // SetEnabled skips the token and clears the queue, callback runs.
                cancellation = Task.Run(() => cancel.Cancel());
                if (!SpinWait.SpinUntil(() => cancel.IsCancellationRequested, TimeSpan.FromSeconds(2))) throw new TimeoutException("Cancellation did not start");
                scheduler.SetEnabled(false);
            }
            await cancellation.WaitAsync(TimeSpan.FromSeconds(2));
            lease.Dispose();
            scheduler.SetEnabled(true);
            await Task.Delay(25);
            if (!waiting.IsCompleted) hangs++;
        }
        Record("F05-cancellation-disable-hang", hangs == 10, new { repetitions = 10, strandedTasks = hangs, cancellationCallbackFinished = true, originalLeaseReleased = true, schedulerReenabled = true, scope = "Actual production scheduler; reflection controls interleaving only" });

        var vault = new CredentialStore(Path.Combine(Work, "vault.json"));
        if (!vault.Set("guanfu", "selected-old-account", "fixture-only")) throw new IOException(vault.LastPersistenceError);
        await Task.Delay(5);
        if (!vault.Set("guanfu", "recent-other-account", "fixture-only")) throw new IOException(vault.LastPersistenceError);
        string selectedAccount = "selected-old-account";
        string? actualQueryAccount = vault.Get("guanfu")?.Account;
        string shell = Source("Jinnangdai.Shell/Views/MainWindow.xaml.cs");
        string query = shell.Split("else if (type == \"credential-query\")")[1].Split("else if (type == \"jnd-login-web-url-result\")")[0];
        Record("F03-selected-account-not-used", actualQueryAccount != selectedAccount && query.Contains("Credentials.Get(tab.EntryId)") && !query.Contains("SavedAccount"), new { selectedAccount, actualQueryAccount, selectedAccountUsedByQuery = query.Contains("SavedAccount"), scope = "Real credential store plus current source call chain; no real login" });

        string pluginRoot = Path.Combine(Work, "plugins");
        string pluginSource = Path.Combine(Work, "audit.user.js");
        await File.WriteAllTextAsync(pluginSource, "// ==UserScript==\n// @name Audit fixture\n// @version 1.0.0\n// @match https://fixture.test/*\n// @grant GM_setValue\n// ==/UserScript==\nGM_setValue('key',1);");
        var plugins = new PluginStore(pluginRoot);
        var installed = await plugins.InstallAsync(pluginSource);
        string key = installed.meta.Id + "@" + installed.meta.Version + "@" + installed.meta.UpdatedAt;
        bool authorizedBefore = plugins.GetStartupRecords().Values.Any(p => p.Id + "@" + p.Version + "@" + p.UpdatedAt == key);
        plugins.SetEnabled(installed.meta.Id, false);
        bool authorizedAfter = plugins.GetStartupRecords().Values.Any(p => p.Id + "@" + p.Version + "@" + p.UpdatedAt == key);
        bool clearsRegistry = shell.Contains("tab.CustomVersions.Clear();") && shell.Contains("await RunViewOperationAsync(tab, () => RegisterBootstrapAsync(tab))");
        Record("F04-running-plugin-revoked", authorizedBefore && !authorizedAfter && clearsRegistry, new { authorizedBefore, authorizedAfter, registryReplacedBeforeReload = clearsRegistry, scope = "Production PluginStore and matching authorization key; shell source confirms immediate replacement and silent return" });

        string closeFlow = shell.Split("private void OnWindowClosing(")[1].Split("private void CleanupWindow()")[0];
        string settings = Source("Jinnangdai.Shell/Views/SettingsWindow.xaml.cs");
        Record("F07-close-confirm-unused", settings.Contains("s.ConfirmClose = swConfirm.IsOn") && !closeFlow.Contains("ConfirmClose"), new { savedByUi = true, readByCloseFlow = closeFlow.Contains("ConfirmClose"), scope = "Direct source control-flow inspection; native window confirmation not driven" });

        string muteFlow = shell.Split("private void OnAudioMuteDefaultChanged(bool mute)")[1].Split("private void OnRequestLogoutAll()")[0];
        Record("F10-mute-default-changes-running-tabs", settings.Contains("新标签页默认静音") && muteFlow.Contains("foreach (var tab in _tabs.ToArray())") && muteFlow.Contains("tab.Muted = mute"), new { uiScope = "new tabs", implementationScope = "all existing tabs", scope = "Direct source control-flow inspection; audio playback not exercised" });

        string unrelatedFolder = Path.Combine(Work, "wpf-install-target");
        Directory.CreateDirectory(unrelatedFolder);
        string unrelatedFile = Path.Combine(unrelatedFolder, "unrelated-document.docx");
        await File.WriteAllTextAsync(unrelatedFile, "audit fixture only");
        Jinnangdai.Common.Installation.ReleasePackage.PreflightTarget(unrelatedFolder);
        string installer = Source("Jinnangdai.Installer/Services/InstallEngine.cs");
        Record("R01-wpf-uninstall-ownership", installer.Contains("rd /s /q") && File.Exists(unrelatedFile), new { unrelatedDocumentAcceptedByPreflight = true, uninstallUsesWholeDirectoryRemoval = installer.Contains("rd /s /q"), actualUninstallExecuted = false, registryModified = false, scope = "Supplementary WPF installer only; current release build packages Inno Setup" });

        string lifecycle = Source("Jinnangdai.Shell/Views/MainWindow.BrowserLifecycle.cs");
        string environment = Source("Jinnangdai.Shell/Helpers/WebViewEnvironmentManager.cs");
        Record("F08-login-view-excluded-from-recovery", !lifecycle.Split("private Task RunViewOperationAsync")[0].Contains("WebSheet") && !shell.Contains("_webSheetInitialized = false"), new { gameRecoveryParticipants = "_tabs only", loginInitializationFlagResetExists = shell.Contains("_webSheetInitialized = false"), loginUsesSharedEnvironment = environment.Contains("InitializeProfileAsync(view, BrowserProfilePolicy.LoginProfileName)"), scope = "Control-flow evidence; process exit effect separately checked with temporary browser profile" });

        // Additional green controls ensure probes distinguish isolation and persistence behavior.
        var single = new SettingsService(Path.Combine(Work, "single-settings.json"));
        int one = single.GetNextSlot(), two = single.GetNextSlot();
        single.ReleaseSlot(one);
        int three = single.GetNextSlot();
        Record("PASS-single-process-slots", one != two && two != three && one != three, new { one, two, three });
        var good = new GmStorageHost(Path.Combine(Work, "gm-good"));
        await good.SetValueAsync(1, "custom-one", "value", 7);
        Record("PASS-gm-slot-plugin-isolation", good.GetAll(2, "custom-one").Count == 0 && good.GetAll(1, "custom-two").Count == 0, new { otherSlotCount = good.GetAll(2, "custom-one").Count, otherPluginCount = good.GetAll(1, "custom-two").Count });
        var policy = new TabRecoveryPolicy();
        var now = DateTimeOffset.UtcNow;
        bool attempt1 = policy.TryBegin(now, out _); policy.Complete();
        bool attempt2 = policy.TryBegin(now, out _); policy.Complete();
        bool attempt3 = policy.TryBegin(now, out _);
        Record("PASS-recovery-budget", attempt1 && attempt2 && !attempt3, new { attempt1, attempt2, attempt3 });

        string[] sourceFiles = ["Jinnangdai.Core/Services/SettingsService.cs", "Jinnangdai.Core/Services/TabWorkScheduler.cs", "Jinnangdai.Core/Scripting/GmStorageHost.cs", "Jinnangdai.Core/Plugins/PluginStore.cs", "Jinnangdai.Shell/Views/MainWindow.xaml.cs", "Jinnangdai.Shell/Views/MainWindow.BrowserLifecycle.cs", "Jinnangdai.Shell/Views/MainWindow.Plugins.cs", "Jinnangdai.Shell/Views/SettingsWindow.xaml.cs", "Jinnangdai.Shell/Helpers/WebViewEnvironmentManager.cs"];
        File.WriteAllText(Path.Combine(Output, "source-fingerprints.json"), JsonSerializer.Serialize(sourceFiles.ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Root, "src-csharp", p))))), new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task BrowserAsync(Form window, string? runtime)
    {
        var views = new List<WebView2>();
        var env = await CoreWebView2Environment.CreateAsync(runtime, Path.Combine(Work, "browser"));
        async Task<WebView2> Open(string profile)
        {
            var view = new WebView2 { Dock = DockStyle.Fill };
            window.Controls.Add(view); views.Add(view);
            var options = env.CreateCoreWebView2ControllerOptions(); options.ProfileName = profile; options.IsInPrivateModeEnabled = false;
            await view.EnsureCoreWebView2Async(env, options);
            view.CoreWebView2.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            view.CoreWebView2.WebResourceRequested += (_, e) => e.Response = env.CreateWebResourceResponse(new MemoryStream(), 403, "Isolated audit", "Content-Type: text/plain");
            return view;
        }
        try
        {
            var slot1 = await Open(BrowserProfilePolicy.ProfileName(1));
            var slot2 = await Open(BrowserProfilePolicy.ProfileName(2));
            var cookie = slot1.CoreWebView2.CookieManager.CreateCookie("audit-account", "fixture-A", ".vivo.com.cn", "/");
            cookie.IsSecure = true; slot1.CoreWebView2.CookieManager.AddOrUpdateCookie(cookie);
            var other = await slot2.CoreWebView2.CookieManager.GetCookiesAsync("https://joint.vivo.com.cn");
            Record("PASS-browser-slot-isolation", other.All(c => c.Name != "audit-account"), new { slot1Profile = slot1.CoreWebView2.Profile.ProfileName, slot2Profile = slot2.CoreWebView2.Profile.ProfileName, cookieVisibleToOtherSlot = other.Any(c => c.Name == "audit-account"), runtime = env.BrowserVersionString });

            var login1 = await Open(BrowserProfilePolicy.LoginProfileName);
            foreach (var (name, value) in new[] { ("vvf_subopenid", "fixture-account-A"), ("vvf_opentoken", "fixture-token-A") })
            {
                var c = login1.CoreWebView2.CookieManager.CreateCookie(name, value, "joint.vivo.com.cn", "/");
                c.IsSecure = true; login1.CoreWebView2.CookieManager.AddOrUpdateCookie(c);
            }
            var login2 = await Open(BrowserProfilePolicy.LoginProfileName);
            var sharedCookies = await login2.CoreWebView2.CookieManager.GetCookiesAsync("https://joint.vivo.com.cn");
            bool oldPairVisible = sharedCookies.Any(c => c.Name == "vvf_subopenid" && c.Value == "fixture-account-A") && sharedCookies.Any(c => c.Name == "vvf_opentoken" && c.Value == "fixture-token-A");
            Record("F02-login-sheet-old-cookie-pair", oldPairVisible, new { login1Profile = login1.CoreWebView2.Profile.ProfileName, login2Profile = login2.CoreWebView2.Profile.ProfileName, previousCookiePairVisibleWithoutNewLogin = oldPairVisible, runtime = env.BrowserVersionString, scope = "Real WebView2 temporary profiles using production profile names; actual Vivo service not contacted" });

            var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            env.BrowserProcessExited += (_, _) => exited.TrySetResult();
            using (var process = Process.GetProcessById((int)login2.CoreWebView2.BrowserProcessId)) process.Kill();
            await exited.Task.WaitAsync(TimeSpan.FromSeconds(15));
            bool fails = false; string failureType = "";
            try { login2.CoreWebView2.Navigate("about:blank"); }
            catch (Exception ex) { fails = true; failureType = ex.GetType().FullName ?? ""; }
            Record("F08-old-login-controller-after-exit", fails, new { navigationOnOldControllerFails = fails, failureType, runtime = env.BrowserVersionString, scope = "Forced exit only for fixture-owned browser process; production login view recovery omission is source-confirmed" });
        }
        finally { foreach (var view in views) { window.Controls.Remove(view); view.Dispose(); } }
    }
}
