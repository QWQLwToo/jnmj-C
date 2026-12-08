#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Presentation;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Jinnangdai.Shell.Helpers;

// Development-only native UI probe. Uses disposable stores, never opens a game,
// sends input to another app, or changes the user's actual settings/accounts.
internal static class SettingsSmoke
{
    private static string? _failure;
    internal static void RecordFailure(string message) => _failure = message;
    internal static async Task RunAsync()
    {
        string root = Path.GetFullPath(Environment.GetCommandLineArgs().SkipWhile(a => a != "--settings-smoke").Skip(1).First());
        string work = Path.Combine(Path.GetTempPath(), "jnd-ui-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
        string output = Path.Combine(root, "artifacts", "v103-ui"); Directory.CreateDirectory(output);
        var report = new List<string>(); var windows = new List<SettingsWindow>();
        try
        {
            var probeRoot = new StackPanel();
            var probe = new Window { Content = probeRoot }; probe.AppWindow.MoveAndResize(new(-20000,-20000,900,700)); probe.Activate();
            await Task.Delay(80);
            if (_failure != null) throw new Exception("Base native window: " + _failure);
            probeRoot.Children.Add(new SettingsRow(new TextBlock { Text = "fixture" }, new ToggleSwitch()));
            await Task.Delay(80);
            if (_failure != null) throw new Exception("SettingsRow native layout: " + _failure);
            var probeActions = new SettingsActionPanel(); probeActions.Children.Add(new Button { Content = "fixture" }); probeRoot.Children.Add(probeActions);
            await Task.Delay(80);
            if (_failure != null) throw new Exception("SettingsActionPanel native layout: " + _failure);
            probeRoot.Children.Add(new ScrollViewer { Height = 100, Content = new TextBlock { Text = "scroll fixture" } });
            await Task.Delay(150);
            if (_failure != null) throw new Exception("Native ScrollViewer template: " + _failure);
            var nativeNav = new NavigationView { IsSettingsVisible = false };
            nativeNav.MenuItems.Add(new NavigationViewItem { Content = "Native item", Icon = new SymbolIcon(Symbol.Setting) });
            probeRoot.Children.Add(nativeNav);
            await Task.Delay(80);
            if (_failure != null) throw new Exception("Native NavigationView template: " + _failure);
            foreach (var symbol in new[] { Symbol.Highlight, Symbol.People, Symbol.View, Symbol.Library, Symbol.Repair, Symbol.Permissions, Symbol.Download })
            {
                nativeNav.MenuItems.Add(new NavigationViewItem { Content = symbol.ToString(), Icon = new SymbolIcon(symbol) });
                await Task.Delay(80);
                if (_failure != null) throw new Exception("Native NavigationView icon " + symbol + ": " + _failure);
            }
            var settings = new SettingsService(Path.Combine(work, "settings.json"));
            typeof(SettingsService).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, settings);
            string vaultPath = Path.Combine(work, "vault.json");
            await File.WriteAllTextAsync(vaultPath, "{\"Schema\":2,\"Entries\":{}} ".TrimEnd());
            var credentials = new CredentialStore(vaultPath);
            credentials.Set("guanfu", "example-account", "fixture-only", "示例账号昵称很长时也能完整换行展示", "fixture-user");
            credentials.Set("4399", "second-account", "fixture-only");
            var plugins = new PluginStore(Path.Combine(work, "plugins"));
            string script = Path.Combine(work, "fixture.js"); await File.WriteAllTextAsync(script, "window.fixture=true;"); await plugins.InstallAsync(script);
            var market = new MarketplaceInstallStore(Path.Combine(work, "market.json"));
            market.UpdateCatalog("1.7.3", new Dictionary<string, MarketplaceCatalogEntry> { ["fixture"] = new("示例市场插件", "1.0.0", "fixture") }); market.SetInstalled("fixture", true);
            for (int i = 0; i < 2; i++)
            {
                var window = new SettingsWindow(credentials, plugins, market); windows.Add(window);
                foreach (var item in Find<NavigationView>(window.Content).SelectMany(nav => nav.MenuItems.OfType<NavigationViewItem>())) report.Add("ICON " + item.Content + " " + item.Icon?.GetType().Name);
                window.AppWindow.MoveAndResize(new(-20000, -20000, 960, 720)); window.Activate();
                await Task.Delay(150);
                if (_failure != null) throw new Exception("SettingsWindow #" + i + ": " + _failure);
            }
            probe.Close();
            await Task.Delay(250);
            if (_failure != null) throw new Exception("Native UI event failed: " + _failure);
            foreach (string theme in new[] { "Light", "Dark", "System" })
            {
                settings.Update(s => { s.UiStyle = "HeroUI"; s.UiThemeMode = theme; s.UiAnimationsEnabled = theme != "System"; });
                await Task.Delay(400);
                if (_failure != null) throw new Exception("Theme switch native failure: " + _failure);
                foreach (var window in windows)
                {
                    var content = (FrameworkElement)window.Content;
                    if (theme != "System" && content.ActualTheme.ToString() != theme) throw new Exception("Theme not applied to every window");
                    window.NavigateToSection("Appearance"); content.UpdateLayout();
                    int expected = theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
                    if (Find<ComboBox>(content).First().SelectedIndex != expected) throw new Exception("Cached appearance controls did not synchronize");
                    if (Find<StackPanel>(content).Any(p => p.CornerRadius.TopLeft is >= 6 and <= 16 && p.CornerRadius.TopLeft != 14)) throw new Exception("HeroUI card style not applied");
                    Find<SettingsNotifications>(content).Single().Show("主题切换通知", false);
                    content.UpdateLayout();
                    VerifyNotificationBounds(content);
                }
                report.Add($"THEME_OK HeroUI {theme}");
            }
            var current = windows[0];
            current.NavigateToSection("General"); await Task.Delay(100);
            var generalScroll = Find<ScrollViewer>(current.Content).First(s => s.Content is StackPanel { MaxWidth: 900 });
            generalScroll.ChangeView(null, generalScroll.ScrollableHeight, null, true);
            await Task.Delay(100);
            int switchCount = 0, globalSwitchCount = 0;
            Action<string, bool> localSwitch = (_, _) => switchCount++;
            Action<string, bool> globalSwitch = (_, _) => globalSwitchCount++;
            current.RequestSwitchActiveTabChannel += localSwitch; settings.RequestSwitchActiveTab += globalSwitch;
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) current.NavigateToSection("Accounts");
            try
            {
                var general = (StackPanel)typeof(SettingsWindow).GetField("ContentPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(current)!;
                static bool IsSwitch(Button b) => b.Content is TextBlock { Text: "切换" } || b.Content as string == "切换";
                var panel = general.Children.OfType<StackPanel>().SelectMany(card => card.Children.OfType<SettingsActionPanel>()).Single(p => p.Children.OfType<Button>().Any(IsSwitch));
                var switchButton = panel.Children.OfType<Button>().Single(IsSwitch);
                var channel = panel.Children.OfType<ComboBox>().Single();
                channel.SelectedIndex = 1; channel.SelectedIndex = 2; await Task.Delay(30);
                if (switchCount != 0 || globalSwitchCount != 0) throw new Exception("Selecting a channel submitted a switch");
                var peer = new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(switchButton);
                ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)peer.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke)).Invoke();
                await Task.Delay(30);
                if (switchCount != 1 || globalSwitchCount != 0) throw new Exception("Quick switch submitted multiple notification routes");
                report.Add("CHANNEL_COMMIT_OK selection=0; one button click=1 local event; global duplicate=0");
            }
            finally { current.RequestSwitchActiveTabChannel -= localSwitch; settings.RequestSwitchActiveTab -= globalSwitch; }
            current.NavigateToSection("Accounts"); await Task.Delay(100);
            var savedList = Find<VirtualSettingsList>(current.Content).Single();
            int savedCount = savedList.Items.Count;
            current.NavigateToSection("General");
            credentials.Set("guanfu", "added-after-cache", "fixture-only");
            current.NavigateToSection("Accounts"); await Task.Delay(100);
            if (!ReferenceEquals(savedList, Find<VirtualSettingsList>(current.Content).Single()) || savedList.Items.Count != savedCount + 1)
                throw new Exception("Cached accounts did not refresh in place");
            credentials.Remove("guanfu", "added-after-cache");
            report.Add("CACHED_STATE_OK appearance synchronized; account list refreshed in place");
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell)
                await VerifyDesignSettingsAsync(current, settings, work, credentials, plugins, market, windows, report, output);
            if (Environment.GetCommandLineArgs().Contains("--terminal-only")) { report.Add("NATIVE_TERMINAL_OK"); return; }
            foreach (int width in new[] { 480, 683, 960, 1366, 2560 })
            {
                double scale = ((FrameworkElement)current.Content).XamlRoot.RasterizationScale;
                current.AppWindow.ResizeClient(new((int)Math.Round(width * scale), (int)Math.Round(768 * scale)));
                ((FrameworkElement)current.Content).Width = width;
                await Task.Delay(40);
                foreach (string section in new[] { "General", "Appearance", "Accounts", "Experimental", "Experiments", "Plugins", "Performance", "Permissions", "Updates" })
                {
                    current.NavigateToSection(section); ((FrameworkElement)current.Content).UpdateLayout(); await Task.Delay(20);
                    if (_failure != null) throw new Exception("Layout native failure " + section + ": " + _failure);
                    if (Find<TextBlock>(current.Content).Any(t => t.Text.Contains("加载失败："))) throw new Exception("Section render failed: " + section);
                    foreach (var card in Find<AccountCardPanel>(current.Content)) if (card.Children.Any(c => c.ActualSize.X > card.ActualWidth + 1)) throw new Exception("Account card overflow");
                    var notifications = Find<SettingsNotifications>(current.Content).Single();
                    notifications.Show("设置已保存 · 窗口通知", false);
                    ((FrameworkElement)current.Content).UpdateLayout();
                    VerifyNotificationBounds((FrameworkElement)current.Content);
                    if (section == "Experiments")
                    {
                        var panels = Find<BackgroundMediaLayout>(current.Content).ToArray();
                        if (panels.Length != 2) throw new Exception("Both battle and lobby panels must be present");
                        foreach (var media in panels)
                        {
                            if (media.Children.Any(c => c.ActualSize.X > media.ActualWidth + 1)) throw new Exception("Background media panel overflow");
                            if (!Find<Button>(media).Any(b => (b.Content as string == "应用背景" || b.Content is TextBlock { Text: "应用背景" }) && !b.IsEnabled)) throw new Exception("Background apply must be disabled until a file is selected");
                        }
                    }
                }
                report.Add("LAYOUT_OK width=" + width);
            }
            await VerifyBackgroundPreviewsAsync(current, settings, market, work, report);
            ((FrameworkElement)current.Content).Width = 960;
            current.AppWindow.Resize(new(1440, 1080)); await Task.Delay(100);
            await CaptureAsync((FrameworkElement)current.Content, Path.Combine(output, "background-settings.png"));
            current.NavigateToSection("Plugins");
            ((FrameworkElement)current.Content).UpdateLayout(); await Task.Delay(200);
            var installer = Find<Expander>(current.Content).Single(e => e.Header?.ToString() == "安装入口");
            if (!installer.IsExpanded) throw new Exception("Plugin installer must default to expanded");
            if (Find<TextBlock>(current.Content).Any(t => t.Text is "内置组件" or "市场已安装插件与目录")) throw new Exception("Removed plugin sections still rendered");
            installer.IsExpanded = false;
            current.NavigateToSection("Experiments");
            var nav = Find<NavigationView>(current.Content).First();
            if (!nav.FooterMenuItems.OfType<NavigationViewItem>().Any(i => i.Tag as string == "Experiments" && i.Icon is PathIcon)) throw new Exception("Experiments footer/flask missing");
            current.NavigateToSection("Plugins");
            ((FrameworkElement)current.Content).UpdateLayout(); await Task.Delay(60);
            if (installer.IsExpanded || !Find<Expander>(current.Content).Contains(installer)) throw new Exception("Manual collapse was not retained");
            installer.IsExpanded = true;
            ((FrameworkElement)current.Content).UpdateLayout(); await Task.Delay(200);
            var input = Find<TextBox>(current.Content).First(t => t.PlaceholderText.Contains("HTTPS")); input.Text = "unsaved fixture input";
            settings.Update(s => { s.UiStyle = "HeroUI"; s.UiThemeMode = "Dark"; s.UiAnimationsEnabled = true; });
            await Task.Delay(400);
            if (!Find<TextBox>(current.Content).Contains(input) || input.Text != "unsaved fixture input") throw new Exception("Theme replaced unsaved input");
            PluginWorkspace.Current.Register("fixture", "状态刷新测试", true); PluginWorkspace.Current.Report("fixture", new("fixture", "1", "正在运行"));
            await Task.Delay(100);
            if (!Find<TextBox>(current.Content).Contains(input) || input.Text != "unsaved fixture input") throw new Exception("Status refresh replaced page");
            current.NavigateToSection("Accounts"); ((FrameworkElement)current.Content).Width = 960; current.AppWindow.Resize(new(1440, 1080)); await Task.Delay(100);
            var accountScroll = Find<ScrollViewer>(current.Content).First(s => s.Content is StackPanel { MaxWidth: 900 });
            accountScroll.ChangeView(null, accountScroll.ScrollableHeight, null, true); await Task.Delay(100);
            var bitmap = new RenderTargetBitmap(); await bitmap.RenderAsync((FrameworkElement)current.Content);
            if (bitmap.PixelWidth > 0)
            {
                var file = await (await StorageFolder.GetFolderFromPathAsync(output)).CreateFileAsync("accounts.png", CreationCollisionOption.ReplaceExisting);
                using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                var pixels = await bitmap.GetPixelsAsync();
                using var reader = DataReader.FromBuffer(pixels); byte[] bytes = new byte[pixels.Length]; reader.ReadBytes(bytes);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, bytes); await encoder.FlushAsync();
            }
            report.Add("STATE_PRESERVED theme/status-refresh; accounts use summaries; no game created");
            await VerifyVirtualizationAsync(report);
            await VerifyMainSurfacesAsync(settings, report, output);
            var closingWindow = windows[1];
            typeof(SettingsWindow).GetMethod("ToggleStatusTerminal", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(closingWindow, null);
            var closingTerminal = (SettingsTerminalPanel)typeof(SettingsWindow).GetField("_statusTerminal", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(closingWindow)!;
            var closingNotifications = Find<SettingsNotifications>(closingWindow.Content).Single();
            closingNotifications.Show("闭窗时停止通知任务", false);
            settings.Update(s => { s.UiAnimationsEnabled = true; s.UiThemeMode = s.UiThemeMode == "Dark" ? "Light" : "Dark"; });
            await Task.Delay(40);
            closingWindow.Close();
            windows.Remove(closingWindow);
            if (!closingNotifications.IsDisposed || closingNotifications.TimerRunning || closingNotifications.ToastCount != 0)
                throw new Exception("Closed notifications retained timer or visual entries");
            if (!closingTerminal.IsDisposed) throw new Exception("Embedded terminal survived settings close");
            await Task.Delay(400);
            var handlers = (MulticastDelegate?)typeof(SettingsService).GetField("SettingsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(settings);
            if (handlers?.GetInvocationList().Any(h => ReferenceEquals(h.Target, closingWindow)) == true) throw new Exception("Closed settings window retained by settings events");
            var persistenceHandlers = (MulticastDelegate?)typeof(SettingsService).GetField("PersistenceChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(settings);
            if (persistenceHandlers?.GetInvocationList().Any(h => ReferenceEquals(h.Target, closingWindow)) == true) throw new Exception("Closed settings window retained by persistence events");
            settings.Update(s => s.UiAnimationsEnabled = !s.UiAnimationsEnabled);
            await Task.Delay(100);
            if (_failure != null) throw new Exception("Close lifecycle failure: " + _failure);
            report.Add("CLOSE_LIFECYCLE_OK settings events detached; closed during theme animation; post-close updates safe");
            report.Add("NATIVE_SETTINGS_OK");
        }
        catch (Exception ex) { report.Add("UI_FAILED " + ex); Environment.ExitCode = 1; }
        finally
        {
            File.WriteAllLines(Path.Combine(output, "result.txt"), report);
            foreach (var window in windows) window.Close();
            try { Directory.Delete(work, true); } catch { }
            Application.Current.Exit();
        }
    }
    private static void VerifyNotificationBounds(FrameworkElement root)
    {
        var host = Find<SettingsNotifications>(root).Single();
        if (host.Parent is not Grid || host.HorizontalAlignment != HorizontalAlignment.Right || host.VerticalAlignment != VerticalAlignment.Bottom)
            throw new Exception("Notification host must belong to the window root at bottom right");
        if (host.ToastCount == 0) throw new Exception("Notification was not displayed");
        var bounds = host.TransformToVisual(root).TransformBounds(new Windows.Foundation.Rect(0, 0, host.ActualWidth, host.ActualHeight));
        if (bounds.Left < -1 || bounds.Top < -1 || bounds.Right > root.ActualWidth + 1 || bounds.Bottom > root.ActualHeight + 1)
            throw new Exception("Settings notification left the viewport");
        var expand = Find<Button>(root).FirstOrDefault(b => b.Content as string is "展开终端" or "收起终端");
        if (expand != null)
        {
            var footer = expand.TransformToVisual(root).TransformBounds(new Windows.Foundation.Rect(0, 0, expand.ActualWidth, expand.ActualHeight));
            if (bounds.Bottom > footer.Top + 1) throw new Exception("Notification covered the live save status controls");
            if (footer.Top - bounds.Bottom > 50) throw new Exception("Notification retained stale terminal space above the footer");
        }
        var scroll = Find<ScrollViewer>(root).First(s => s.Content is StackPanel { MaxWidth: 900 });
        scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
        root.UpdateLayout();
        var after = host.TransformToVisual(root).TransformBounds(new Windows.Foundation.Rect(0, 0, host.ActualWidth, host.ActualHeight));
        if (Math.Abs(after.Bottom - bounds.Bottom) > 1) throw new Exception("Settings notification moved with scrolling content");
    }
    private static async Task VerifyMainSurfacesAsync(SettingsService settings, List<string> report, string output)
    {
        var window = new MainWindow(smokeOnly: true);
        try
        {
            window.AppWindow.MoveAndResize(new(-20000, -20000, 960, 768)); window.Activate();
            var loaded = System.Diagnostics.Stopwatch.StartNew();
            while (((FrameworkElement)window.Content).XamlRoot == null)
            {
                if (loaded.Elapsed.TotalSeconds > 10) throw new InvalidOperationException("Main surface XamlRoot did not load.");
                await Task.Delay(25);
            }
            while (window.LoadingLogoForSmoke.Source is not BitmapImage { PixelWidth: 512, PixelHeight: 512 })
            {
                if (loaded.Elapsed.TotalSeconds > 10) throw new InvalidOperationException("Original 512px loading logo did not decode from the static asset DLL.");
                await Task.Delay(25);
            }
            await CaptureAsync(window.LoadingLogoForSmoke, output, "loading-logo.png");
            report.Add("LOADING_LOGO_OK unencrypted Jinnangdai.Assets.dll; decoded PNG=512x512; layout=52x52");
            if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell)
            {
                await window.VerifyRecoverySearchForSmokeAsync();
                report.Add("RECOVERY_SEARCH_OK saved-account fallback; search/missing state; clear history");
            }
            foreach (string theme in new[] { "Light", "Dark", "System" })
            {
                settings.Update(s => { s.UiThemeMode = theme; s.UiAnimationsEnabled = false; });
                await Task.Delay(80);
                foreach (int width in new[] { 480, 683, 960, 1366, 2560 })
                {
                    double scale = ((FrameworkElement)window.Content).XamlRoot.RasterizationScale;
                    window.AppWindow.ResizeClient(new((int)Math.Round(width * scale), (int)Math.Round(768 * scale))); await Task.Delay(60);
                    // Explicit layout size also covers widths larger than this
                    // monitor's maximum native window tracking width.
                    ((FrameworkElement)window.Content).Width = width;
                    foreach (int tabs in new[] { 1, 4, 8 })
                    {
                        window.SetSmokeTabs(tabs); window.PreviewSurfaceForSmoke("Main"); await Task.Delay(350); ((FrameworkElement)window.Content).UpdateLayout();
                        report.Add($"TOOLBAR_OK {theme}/{width}/{tabs}: " + window.VerifyToolbarForSmoke());
                        if (tabs == 4) await CaptureAsync((FrameworkElement)window.Content, output, $"toolbar-{theme}-{width}.png");
                    }
                    foreach (string surface in new[] { "Main", "Modal", "WebModal", "Popover", "Toast" })
                    {
                        window.PreviewSurfaceForSmoke(surface); ((FrameworkElement)window.Content).UpdateLayout();
                        if (!window.OverlayFitsForSmoke) throw new Exception($"Overlay overflow {theme}/{width}/{surface}");
                        if (_failure != null) throw new Exception("Main window native failure: " + _failure);
                    }
                }
                ((FrameworkElement)window.Content).Width = 960;
                window.AppWindow.Resize(new(1440, 1152)); await Task.Delay(80);
                window.PreviewSurfaceForSmoke("Modal");
                await CaptureAsync((FrameworkElement)window.Content, output, "main-modal-" + theme + ".png");
                report.Add("MAIN_SURFACES_OK " + theme + " widths=480,683,960,1366,2560 main/modal/web-modal/popover/toast");
            }
        }
        finally { window.Close(); }
    }

    private static async Task CaptureAsync(FrameworkElement element, string output, string name)
    {
        var bitmap = new RenderTargetBitmap(); await bitmap.RenderAsync(element);
        if (bitmap.PixelWidth == 0) return;
        var file = await (await StorageFolder.GetFolderFromPathAsync(output)).CreateFileAsync(name, CreationCollisionOption.ReplaceExisting);
        using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        var pixels = await bitmap.GetPixelsAsync();
        using var reader = DataReader.FromBuffer(pixels); byte[] bytes = new byte[pixels.Length]; reader.ReadBytes(bytes);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, bytes);
        await encoder.FlushAsync();
    }
    private static async Task VerifyVirtualizationAsync(List<string> report)
    {
        int created = 0;
        var list = new VirtualSettingsList("虚拟化验证") { Height = 400 };
        list.Reconcile(Enumerable.Range(0, 1000).Select(i => new SettingsListItem(i.ToString(), "1", () =>
        {
            created++;
            return new Button { Content = "虚拟条目 " + i, Height = 60, HorizontalAlignment = HorizontalAlignment.Stretch };
        })));
        var window = new Window { Content = list };
        try
        {
            window.AppWindow.MoveAndResize(new(-20000, -20000, 700, 500)); window.Activate();
            await Task.Delay(250); list.UpdateLayout();
            if (created < 1 || created >= 100 || list.RealizedCount >= 100) throw new Exception("List did not virtualize 1000 rows: " + created);
            list.ScrollIntoView(list.Items[999], ScrollIntoViewAlignment.Leading);
            await Task.Delay(250); list.UpdateLayout();
            if (list.ContainerFromIndex(999) == null || list.RealizedCount >= 100) throw new Exception("Virtualized list scroll/recycle failed");
            if (list.ContainerFromIndex(999) is ListViewItem { Content: Button button })
            {
                if (!button.Focus(FocusState.Keyboard)) throw new Exception("Keyboard focus failed");
                button.IsEnabled = false;
                if (button.Focus(FocusState.Keyboard)) throw new Exception("Disabled button received keyboard focus");
            }
            report.Add($"VIRTUALIZATION_OK rows=1000 created={created} realized={list.RealizedCount}; keyboard/disabled checked");
        }
        finally { window.Close(); }
    }
    private static async Task VerifyDesignSettingsAsync(SettingsWindow window, SettingsService settings, string work,
        CredentialStore credentials, PluginStore plugins, MarketplaceInstallStore market, List<SettingsWindow> windows, List<string> report, string output)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(SettingsWindow);
        var index = (Array)type.GetField("SearchIndex", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var cards = (Dictionary<(string, string), StackPanel>)type.GetField("_searchCards", flags)!.GetValue(window)!;
        foreach (object entry in index)
        {
            string section = (string)entry.GetType().GetProperty("Section")!.GetValue(entry)!;
            string title = (string)entry.GetType().GetProperty("Title")!.GetValue(entry)!;
            window.NavigateToSection(section); await Task.Delay(20);
            if (!cards.ContainsKey((section, title))) throw new Exception("Search index has no native card: " + section + "/" + title);
        }
        foreach (var (query, section, title) in new[] { ("二维码", "Accounts", "新标签页默认扫码方式"), ("清晰", "Experimental", "游戏画面适配"), ("内置插件", "Updates", "内置插件自动更新") })
        {
            var submitted = (Task)type.GetMethod("NavigateSearchAsync", flags)!.Invoke(window, new object?[] { query, null })!;
            await Task.Delay(180);
            if ((string)type.GetField("_currentSection", flags)!.GetValue(window)! != section || cards[(section, title)].BorderThickness.Left != 2)
                throw new Exception("Search did not navigate/highlight: " + query);
            await submitted;
        }
        window.NavigateToSection("Experimental");
        var reopened = new SettingsWindow(credentials, plugins, market); windows.Add(reopened);
        reopened.AppWindow.MoveAndResize(new(-20000, -20000, 960, 720)); reopened.Activate(); await Task.Delay(80);
        if ((string)type.GetField("_currentSection", flags)!.GetValue(reopened)! != "Experimental") throw new Exception("Last settings section was not restored");
        string path = Path.Combine(work, "settings.json");
        File.Move(path, path + ".probe-backup", true); Directory.CreateDirectory(path);
        try
        {
            settings.SetMuteNew(!settings.Current.MuteNew);
            await Task.Delay(650);
            var status = (TextBlock)type.GetField("_saveStatus", flags)!.GetValue(window)!;
            if (!settings.HasPendingSave || !status.Text.Contains("尚未保存")) throw new Exception("Failed save was shown as saved");
            if (((SolidColorBrush)status.Foreground).Color != ((SolidColorBrush)HeroTheme.Brush("HeroDanger")).Color) throw new Exception("Failed save did not use danger color");
            Directory.Delete(path);
            var retry = Find<Button>(window.Content).Single(b => b.Content as string == "重试保存");
            ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(retry)
                .GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke)).Invoke();
            await Task.Delay(650);
            if (settings.HasPendingSave || !status.Text.Contains("已保存")) throw new Exception("Retry did not persist pending settings");
            if (((SolidColorBrush)status.Foreground).Color != ((SolidColorBrush)HeroTheme.Brush("HeroSuccess")).Color) throw new Exception("Saved status did not use success color");
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path); settings.Save(); }
        double terminalScale = ((FrameworkElement)window.Content).XamlRoot.RasterizationScale;
        window.AppWindow.ResizeClient(new((int)Math.Round(960 * terminalScale), (int)Math.Round(720 * terminalScale)));
        await Task.Delay(100);
        var originalSize = window.AppWindow.Size;
        var originalPosition = window.AppWindow.Position;
        var root = (FrameworkElement)window.Content;
        double originalContentHeight = root.ActualHeight;
        var terminal = (SettingsTerminalPanel)type.GetField("_statusTerminal", flags)!.GetValue(window)!;
        var dock = new SettingsTerminalDock(window, terminal, insufficient => type.GetMethod("OnTerminalDockChanged", flags)!.Invoke(window, new object[] { insufficient }));
        dock.WorkAreaOverride = new(-22000, -22000, 8000, 8000);
        type.GetField("_statusDock", flags)!.SetValue(window, dock);
        type.GetMethod("ToggleStatusTerminal", flags)!.Invoke(window, null); await Task.Delay(100);
        if (window.AppWindow.Size != originalSize || terminal.Visibility != Visibility.Visible || Find<SettingsTerminalPanel>(window.Content).Contains(terminal) ||
            !ReferenceEquals(dock.Window.Content, terminal) || !dock.HasCorrectOwner || dock.Window.AppWindow.IsShownInSwitchers || Math.Abs(root.ActualHeight - originalContentHeight) > 1)
            throw new Exception("Owned terminal changed settings content, owner, or switcher behavior");
        void VerifyDock()
        {
            var ownerPosition = window.AppWindow.Position; var ownerSize = window.AppWindow.Size;
            if (!dock.IsVisible || dock.Window.AppWindow.Position.X != ownerPosition.X || dock.Window.AppWindow.Position.Y != ownerPosition.Y + ownerSize.Height || dock.Window.AppWindow.Size.Width != ownerSize.Width)
                throw new Exception("Terminal did not follow below the owner");
        }
        VerifyDock();
        settings.SetGameViewportHandlesVisible(true); await Task.Delay(600);
        if (!terminal.TextSnapshot.Contains("配置已保存")) throw new Exception("Terminal did not follow real persistence output");
        var technical = Find<CheckBox>(terminal).Single(c => c.Content as string == "技术详情"); technical.IsChecked = true;
        if (!terminal.TextSnapshot.Contains("GameViewportHandlesVisible")) throw new Exception("Technical output lost original saved field");
        static void Invoke(Button button) => ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(button)
            .GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke)).Invoke();
        Invoke(Find<Button>(terminal).Single(b => b.Content as string == "暂停")); await Task.Delay(80);
        await Task.Run(() => DiagnosticLog.Write("worker-output", "后台工作步骤完成 token=fixture-secret", level: DiagnosticLevel.Success));
        await Task.Delay(650);
        if (!terminal.IsPaused || terminal.TextSnapshot.Contains("worker-output")) throw new Exception("Pause did not stop display");
        Invoke(Find<Button>(terminal).Single(b => b.Content as string == "继续")); await Task.Delay(650);
        if (!terminal.TextSnapshot.Contains("worker-output") || terminal.TextSnapshot.Contains("fixture-secret")) throw new Exception("Worker output was lost or credentials leaked");
        report.Add("TERMINAL_GEOMETRY " + terminal.OutputGeometry);
        if (!terminal.IsAtLatest) throw new Exception("Follow latest did not scroll to real output tail: " + terminal.OutputGeometry);
        await Task.Run(() => { Console.WriteLine("native-stdout-fixture"); Console.Error.WriteLine("native-stderr-fixture"); });
        await Task.Delay(650);
        if (!terminal.TextSnapshot.Contains("[stdout] native-stdout-fixture") || !terminal.TextSnapshot.Contains("[stderr] native-stderr-fixture"))
            throw new Exception("Actual stdout/stderr were not captured");
        DiagnosticLog.Write("worker-warning", "实际警告事件", level: DiagnosticLevel.Warning);
        void CapturePerformance() => DiagnosticLog.Write("performance", System.Text.Json.JsonSerializer.Serialize(
            new PerformanceSampler().Capture(new[] { Environment.ProcessId }, 0)));
        CapturePerformance();
        await Task.Delay(650);
        var performanceLine = Find<TextBlock>(terminal).Single(t => t.DataContext is RuntimeTerminalLine line && line.Category == "[performance] ");
        var parts = performanceLine.Inlines.OfType<Run>().ToArray();
        if (parts.Length != 4 || string.Concat(parts.Select(p => p.Text)) != ((RuntimeTerminalLine)performanceLine.DataContext).Text ||
            ((SolidColorBrush)parts[1].Foreground).Color != Windows.UI.Color.FromArgb(255, 0x83, 0xB9, 0xFF) ||
            ((SolidColorBrush)parts[2].Foreground).Color != Windows.UI.Color.FromArgb(255, 0xC4, 0xAB, 0xFF) ||
            parts[1].FontWeight != Microsoft.UI.Text.FontWeights.SemiBold || !performanceLine.IsTextSelectionEnabled)
            throw new Exception("Terminal level/category runs lost their text, emphasis, bindings, or selection");
        report.Add("TERMINAL_COLOR_OK native rendered Run bindings; INFO blue; performance purple; exact unmodified text; selectable; severity colors retained");
        var filter = Find<ComboBox>(terminal).Single(c => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(c) == "按日志级别筛选"); filter.SelectedIndex = 1; await Task.Delay(50);
        if (!terminal.TextSnapshot.Contains("worker-warning") || terminal.TextSnapshot.Contains("worker-output")) throw new Exception("Severity filter failed");
        filter.SelectedIndex = 0;
        var search = Find<TextBox>(terminal).Single(t => t.PlaceholderText == "筛选输出"); search.Text = "worker-output"; await Task.Delay(50);
        if (!terminal.TextSnapshot.Contains("worker-output") || terminal.TextSnapshot.Contains("settings-save")) throw new Exception("Output search failed");
        search.Text = "";
        Invoke(Find<Button>(terminal).Single(b => b.Content as string == "复制")); await Task.Delay(80);
        if (!(await Windows.ApplicationModel.DataTransfer.Clipboard.GetContent().GetTextAsync()).Contains("worker-output")) throw new Exception("Copy did not use displayed runtime output");
        await Task.Delay(150);
        if (!terminal.IsAtLatest) throw new Exception("Following output after filtering failed: " + terminal.OutputGeometry);
        var notifications = Find<SettingsNotifications>(root).Single(); notifications.Show("终端展开时通知位置测试", false);
        root.UpdateLayout(); VerifyNotificationBounds(root);
        double notificationInset = notifications.Margin.Bottom;
        technical.IsChecked = false;
        if (!terminal.TextSnapshot.Contains("资源采样")) throw new Exception("User resource summary was not formatted");
        var categories = Find<ComboBox>(terminal).Single(c => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(c) == "按运行分类筛选");
        categories.SelectedItem = "性能与窗口"; await Task.Delay(60);
        if (!terminal.TextSnapshot.Contains("performance") || terminal.TextSnapshot.Contains("worker-output")) throw new Exception("Category filter did not isolate performance");
        categories.SelectedIndex = 0;
        // A clean real persistence operation keeps the reference image readable; full history remains in the disk log.
        Invoke(Find<Button>(terminal).Single(b => b.Content as string == "清屏")); await Task.Delay(50);
        settings.SetGameViewportHandlesVisible(false); settings.SetGameViewportHandlesVisible(true);
        CapturePerformance();
        await Task.Delay(650);
        await CaptureAsync((FrameworkElement)window.Content, Path.Combine(output, "save-status.png"));
        await CaptureAsync(terminal, Path.Combine(output, "status-terminal.png"));
        double widthBefore = root.Width;
        window.AppWindow.Move(new(originalPosition.X + 80, originalPosition.Y + 60)); await Task.Delay(100); VerifyDock();
        window.AppWindow.ResizeClient(new((int)Math.Round(480 * terminalScale), (int)Math.Round(720 * terminalScale)));
        root.Width = 480; root.UpdateLayout(); await Task.Delay(100); VerifyDock();
        notifications.Show("窄窗口通知定位验证", false); root.UpdateLayout(); VerifyNotificationBounds(root);
        if (terminal.ActualWidth > 500) throw new Exception("Narrow terminal toolbar overflowed");
        await CaptureAsync(terminal, Path.Combine(output, "status-terminal-narrow.png"));
        root.Width = widthBefore;
        window.AppWindow.MoveAndResize(new(originalPosition.X, originalPosition.Y, originalSize.Width, originalSize.Height)); await Task.Delay(100);
        var presenter = (Microsoft.UI.Windowing.OverlappedPresenter)window.AppWindow.Presenter;
        presenter.Minimize(); await Task.Delay(100);
        if (dock.IsVisible || !dock.IsExpanded) throw new Exception("Owner minimize did not hide attached terminal");
        presenter.Restore(false); await Task.Delay(150); VerifyDock();
        notifications.Show("恢复后通知定位验证", false); root.UpdateLayout(); VerifyNotificationBounds(root);
        window.AppWindow.Hide(); await Task.Delay(80);
        if (dock.IsVisible || !dock.IsExpanded) throw new Exception("Owner hide did not hide attached terminal");
        window.AppWindow.Show(false); await Task.Delay(100); VerifyDock();
        for (int i = 0; i < 12; i++)
        {
            type.GetMethod("ToggleStatusTerminal", flags)!.Invoke(window, null);
            notifications.Show("连续展开收起定位验证", false); root.UpdateLayout(); await Task.Delay(15);
            VerifyNotificationBounds(root);
            if (Math.Abs(root.ActualHeight - originalContentHeight) > 1 || Math.Abs(notifications.Margin.Bottom - notificationInset) > 1)
                throw new Exception("Repeated terminal toggles shifted settings or notification layout");
        }
        await Task.Run(() => { for (int i = 0; i < 1200; i++) DiagnosticLog.Write("output-burst", "工作输出 " + i); });
        await Task.Delay(3100);
        if (terminal.LineCount > 500 || !terminal.TextSnapshot.Contains("工作输出 1199")) throw new Exception("Burst output did not remain bounded or catch up");
        long cursor = DiagnosticLog.OutputSequence;
        Invoke(Find<Button>(terminal).Single(b => b.Content as string == "清屏")); await Task.Delay(80);
        if (terminal.LineCount != 0 || DiagnosticLog.ReadOutput(cursor - 1).Entries.Length == 0) throw new Exception("Clear affected actual application output");
        type.GetMethod("ToggleStatusTerminal", flags)!.Invoke(window, null); await Task.Delay(60);
        if (terminal.Visibility != Visibility.Collapsed || terminal.IsDisposed || window.AppWindow.Size != originalSize) throw new Exception("Collapse changed window dimensions or disposed reusable output view");
        notifications.Show("收起后通知定位验证", false); root.UpdateLayout(); VerifyNotificationBounds(root);
        if (Math.Abs(notifications.Margin.Bottom - notificationInset) > 1) throw new Exception("Collapse retained a terminal notification offset");
        DiagnosticLog.Write("collapsed-output", "收起期间的真实输出");
        type.GetMethod("ToggleStatusTerminal", flags)!.Invoke(window, null); await Task.Delay(80);
        if (!terminal.TextSnapshot.Contains("collapsed-output")) throw new Exception("Collapsed output was lost");
        type.GetMethod("ToggleStatusTerminal", flags)!.Invoke(window, null);
        dock.WorkAreaOverride = new(originalPosition.X, originalPosition.Y, originalSize.Width, originalSize.Height + 10);
        type.GetMethod("ToggleStatusTerminal", flags)!.Invoke(window, null); await Task.Delay(100);
        if (dock.IsExpanded || dock.IsVisible || window.AppWindow.Size != originalSize || window.AppWindow.Position != originalPosition) throw new Exception("Insufficient space resized owner or left terminal off-screen");
        notifications.Show("空间不足后通知定位验证", false); root.UpdateLayout(); VerifyNotificationBounds(root);
        var reopenedTerminal = (SettingsTerminalPanel)type.GetField("_statusTerminal", flags)!.GetValue(reopened)!;
        var closingDock = new SettingsTerminalDock(reopened, reopenedTerminal, _ => { });
        closingDock.WorkAreaOverride = new(-22000, -22000, 8000, 8000);
        type.GetField("_statusDock", flags)!.SetValue(reopened, closingDock);
        closingDock.Toggle(); reopened.Close(); windows.Remove(reopened); await Task.Delay(80);
        if (!reopenedTerminal.IsDisposed || closingDock.IsExpanded || closingDock.IsVisible) throw new Exception("Owner close retained terminal resources");
        report.Add("STATUS_TERMINAL_OK owned dock; no independent switcher entry; owner unchanged; follows move/resize/minimize/restore; insufficient space keeps owner size; closes with owner; actual stdout/stderr and persistence; pause/resume; redaction; category/severity/search; technical details; clipboard; 1200-line burst bounded to 500; clear preserves logs; collapse catches up");
        report.Add("TERMINAL_NOTIFICATION_OK notifications anchored above footer through 12 rapid expand/collapse cycles, move/resize/hide/restore/insufficient space; no terminal height reserved");
        report.Add("DESIGN_SETTINGS_OK all search targets exist; keyword navigation/highlight; last section restored; failed save/retry status verified");
    }

    private static async Task VerifyBackgroundPreviewsAsync(SettingsWindow window, SettingsService settings, MarketplaceInstallStore market, string work, List<string> report)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(SettingsWindow);
        window.NavigateToSection("Experiments"); await Task.Delay(60);
        market.SetInstalled("background", true);
        var store = (Jinnangdai.Core.Caching.BackgroundMediaStore)type.GetField("_backgrounds", flags)!.GetValue(window)!;
        string source = Path.Combine(work, "background.png");
        await File.WriteAllBytesAsync(source, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/c9sAAAAASUVORK5CYII="));
        foreach (bool lobby in new[] { false, true })
        {
            var imported = await store.ImportAsync(source, BackgroundMediaProbe.ProbeAsync);
            type.GetField(lobby ? "_lobbyDraft" : "_backgroundDraft", flags)!.SetValue(window, imported.Asset);
            type.GetField(lobby ? "_lobbyDraftPin" : "_backgroundDraftPin", flags)!.SetValue(window, imported);
            type.GetMethod(lobby ? "RefreshLobbyBackground" : "RefreshBattleBackground", flags)!.Invoke(window, null);
            var apply = (Button)type.GetField(lobby ? "_lobbyApply" : "_backgroundApply", flags)!.GetValue(window)!;
            if (!(apply.Content as string == "应用背景" || apply.Content is TextBlock { Text: "应用背景" }) || !apply.IsEnabled) throw new Exception("Background apply button is unavailable or mislabeled: lobby=" + lobby);
            type.GetMethod(lobby ? "ApplyLobbyBackground" : "ApplyBattleBackground", flags)!.Invoke(window, null);
            await Task.Delay(600);
            var preview = (Image)type.GetField(lobby ? "_lobbyPreview" : "_backgroundPreview", flags)!.GetValue(window)!;
            if (preview.Visibility != Visibility.Visible || preview.Source is not BitmapImage { PixelWidth: > 0 }) throw new Exception("Saved preview did not decode before game launch: lobby=" + lobby);
            if (lobby ? !settings.Current.LobbyBackground.Enabled : !settings.Current.BattleBackground.Enabled) throw new Exception("Background save did not commit");
            if (!lobby && settings.Current.BattleBackground.Choice?.Kind != "custom") throw new Exception("Battle apply did not select custom background");
            if (lobby) settings.SetLobbyBackground(false, settings.Current.LobbyBackground.AssetId);
            else settings.SetBattleBackgroundChoice(new("official", 11), settings.Current.BattleBackground.Revision);
            preview.Tag = null;
            type.GetMethod(lobby ? "RefreshLobbyBackground" : "RefreshBattleBackground", flags)!.Invoke(window, null);
            if (!apply.IsEnabled) throw new Exception("Saved background cannot be reapplied: lobby=" + lobby);
            type.GetMethod(lobby ? "ApplyLobbyBackground" : "ApplyBattleBackground", flags)!.Invoke(window, null);
            await Task.Delay(300);
            if (preview.Visibility != Visibility.Visible || preview.Source is not BitmapImage { PixelWidth: > 0 }) throw new Exception("Saved preview failed on reread");
            if (lobby ? !settings.Current.LobbyBackground.Enabled : settings.Current.BattleBackground.Choice?.Kind != "custom") throw new Exception("Saved background did not reapply: lobby=" + lobby);
        }
        report.Add("BACKGROUND_PREVIEW_OK battle/lobby native decode immediately after save and reread; no game or plugin runtime required");
        report.Add("BACKGROUND_APPLY_OK both buttons labeled 应用背景; battle auto-selects custom and reapplies an existing asset; lobby re-enables its saved asset");
    }

    private static async Task CaptureAsync(FrameworkElement content, string path)
    {
        var bitmap = new RenderTargetBitmap(); await bitmap.RenderAsync(content);
        if (bitmap.PixelWidth <= 0) throw new Exception("Native screenshot did not render");
        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(path)!);
        var file = await folder.CreateFileAsync(Path.GetFileName(path), CreationCollisionOption.ReplaceExisting);
        using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        var pixels = await bitmap.GetPixelsAsync();
        using var reader = DataReader.FromBuffer(pixels); byte[] bytes = new byte[pixels.Length]; reader.ReadBytes(bytes);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, bytes); await encoder.FlushAsync();
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++) foreach (var child in Find<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
#endif
