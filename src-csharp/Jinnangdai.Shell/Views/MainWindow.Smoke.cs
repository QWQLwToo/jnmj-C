#if DEBUG || UPDATE_WINDOW_SMOKE
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    internal async Task VerifyCredentialFormsForHeroSmokeAsync(List<string> report)
    {
        var view = new WebView2 { Width = 500, Height = 280 };
        WebViewContainer.Children.Add(view);
        await Helpers.WebViewEnvironmentManager.Shared.InitializeShellAsync(view);
        var core = view.CoreWebView2;
        core.AddWebResourceRequestedFilter("*", Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext.Document);
        var messages = new List<string>();
        core.WebMessageReceived += (_, args) => messages.Add(args.WebMessageAsJson);
        core.WebResourceRequested += (_, args) =>
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes("<html><body><form><input id='account' type='text' name='username'/><input id='password' type='password'/><button type='submit'>登录</button></form><script>window.submits=0;document.querySelector('form').onsubmit=e=>{e.preventDefault();window.submits++};</script></body></html>");
            var stream = new MemoryStream(bytes);
            args.Response = core.Environment.CreateWebResourceResponse(stream.AsRandomAccessStream(), 200, "OK", "Content-Type: text/html; charset=utf-8");
        };
        string registration = await core.AddScriptToExecuteOnDocumentCreatedAsync(Jinnangdai.Core.Scripting.CredentialFormBridge.Build("4399", 1));
        async Task Load(string url)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Windows.Foundation.TypedEventHandler<Microsoft.Web.WebView2.Core.CoreWebView2, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs> completed = (_, _) => ready.TrySetResult();
            core.NavigationCompleted += completed;
            try { core.Navigate(url); await ready.Task.WaitAsync(TimeSpan.FromSeconds(10)); await Task.Delay(150); }
            finally { core.NavigationCompleted -= completed; }
        }
        try
        {
            await Load("https://passport.4399.com/login");
            if (!messages.Any(m => m.Contains("credential-query"))) throw new Exception("Channel form did not query vault");
            core.PostWebMessageAsJson("{\"type\":\"credential-fill\",\"account\":\"fixture-account\",\"password\":\"fixture-password\",\"submit\":false}");
            await Task.Delay(100);
            if (await core.ExecuteScriptAsync("window.submits") != "0") throw new Exception("Ordinary autofill submitted form");
            core.PostWebMessageAsJson("{\"type\":\"credential-fill\",\"account\":\"fixture-account\",\"password\":\"fixture-password\",\"submit\":true}");
            await Task.Delay(100);
            if (await core.ExecuteScriptAsync("window.submits") != "1") throw new Exception("Explicit credential login did not submit once");
            messages.Clear(); await Load("https://passport.4399.com.attacker.invalid/login");
            if (messages.Any(m => m.Contains("credential-query"))) throw new Exception("Foreign origin requested vault");
            report.Add("FORMS actual WebView: 4399 query/fill/explicit submit; foreign origin denied");
        }
        finally { core.RemoveScriptToExecuteOnDocumentCreated(registration); WebViewContainer.Children.Remove(view); view.Close(); }
    }
    // Preview the actual native chrome and overlays with no environment, account
    // store, game navigation, network request or script initialization.
    internal MainWindow(bool smokeOnly) : this(null!, null, null, null, false)
    {
        SetSmokeTabs(1);
    }

    // Opt in only for the update lifecycle diagnostic. Other design previews
    // retain their original immediate-close behavior.
    internal void EnableUpdateCloseSmoke()
    {
        AppWindow.Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }
    internal Helpers.HeroWebSurface UpdateSmokeDock => _heroTabs!;
    internal Helpers.HeroOverlayWindow? UpdateSmokeMenu => _heroOverlay;
    internal bool UpdateSmokeClosed => _closed;
    internal bool UpdateSmokeClosePending => _windowCloseFinalization.RequestInFlight;
    internal void QueueUpdateSmokeRetirement(Task retirement) => _pendingTabCloses.Add(retirement);

    internal void SetSmokeTabs(int count)
    {
        MainTabView.TabItems.Clear(); _tabs.Clear();
        for (int i = 0; i < count; i++)
        {
            var tab = new TabModel { Id = i + 1, Slot = i + 1, DisplaySlot = i + 1, Loaded = true, EntryId = i % 2 == 0 ? "guanfu" : "4399", Nick = "示例账号的昵称较长以检查省略行为", WebView = new WebView2(), TabItem = new TabViewItem { IsClosable = true } };
            UpdateTabHeader(tab); tab.TabItem.Tag = tab; _tabs.Add(tab); MainTabView.TabItems.Add(tab.TabItem);
        }
        MainTabView.SelectedIndex = 0;
    }

    internal string VerifyToolbarForSmoke()
    {
        double Center(FrameworkElement e) => e.TransformToVisual(Toolbar).TransformPoint(new(0, e.ActualHeight / 2)).Y;
        IEnumerable<FrameworkElement> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is FrameworkElement element) yield return element;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
        var add = Descendants(MainTabView).First(e => e.Name == "AddButton");
        var selected = (TabViewItem)MainTabView.SelectedItem;
        var header = (FrameworkElement)selected.Header;
        var centers = new[] { Center(BtnRefresh), Center(BtnSettings), Center(add), Center(header) };
        if (centers.Max() - centers.Min() > 1.1) throw new InvalidOperationException("Toolbar centers differ: " + string.Join(",", centers));
        var point = add.TransformToVisual(Toolbar).TransformPoint(new(0,0));
        if (point.X < 0 || point.X + add.ActualWidth > Toolbar.ActualWidth + 1) throw new InvalidOperationException("Add tab button clipped");
        if (Toolbar.ActualHeight < 48 || add.ActualHeight != 32) throw new InvalidOperationException("Unexpected toolbar/add dimensions");
        return $"contentWidth={ShellRoot.ActualWidth:F1}; toolbar={Toolbar.ActualHeight:F1}; tab={selected.ActualHeight:F1}; centers={string.Join(",", centers.Select(c => c.ToString("F1")))}; rasterScale={ShellRoot.XamlRoot.RasterizationScale}";
    }

    internal void PreviewSurfaceForSmoke(string surface)
    {
        QrLoginOverlay.Visibility = surface == "Modal" ? Visibility.Visible : Visibility.Collapsed;
        WebSheetOverlay.Visibility = surface == "WebModal" ? Visibility.Visible : Visibility.Collapsed;
        SavePromptCard.Visibility = surface == "Popover" ? Visibility.Visible : Visibility.Collapsed;
        PersistenceWarning.IsOpen = surface == "Toast";
        PersistenceWarning.Message = "示例状态提示：账号数据已保留。";
        LoadingRing.IsActive = false;
        BtnBack.IsEnabled = false;
        WebSheetWebView.Visibility = Visibility.Collapsed;
        WebSheetLoadingPanel.Visibility = Visibility.Visible;
        TxtWebSheetLoadingMsg.Text = "登录页面加载失败，请重试";
        BtnWebSheetRetry.Visibility = Visibility.Visible;
        FitOverlayCards();
        if (surface == "Modal") BtnCancelQr.Focus(FocusState.Keyboard);
        if (surface == "WebModal") BtnCloseWebSheet.Focus(FocusState.Keyboard);
    }

    internal bool OverlayFitsForSmoke => SavePromptCard.Width <= BrowserSurface.ActualWidth &&
        QrDialogCard.Width <= BrowserSurface.ActualWidth && WebSheetContainer.Width <= BrowserSurface.ActualWidth &&
        WebSheetContainer.Height <= BrowserSurface.ActualHeight;

    internal Image LoadingLogoForSmoke => ImgLoadingLogo;

    internal async Task VerifyRecoverySearchForSmokeAsync()
    {
        if (!Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DesignShell) return;
        _settings.RememberClosedTab(new() { Slot = 901, EntryId = "guanfu", Provider = "vivo", Account = "vivo-fixture", HasConfirmedIdentity = false, ClosedAt = 1 });
        _settings.RememberClosedTab(new() { Slot = 902, EntryId = "guanfu", Provider = "qq", Account = "qq-fixture", Nick = "QQ fixture", HasConfirmedIdentity = true, ClosedAt = 2 });
        ShowRecoverySearch(BtnMore);
        await Task.Delay(150);
        var popup = VisualTreeHelper.GetOpenPopupsForXamlRoot(ShellRoot.XamlRoot).Single(p => p.Child is FlyoutPresenter);
        IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T item) yield return item;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Find<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
        }
        try
        {
            var search = Find<TextBox>(popup.Child).Single();
            search.Text = "vivo-fixture"; await Task.Delay(50);
            var labels = Find<TextBlock>(popup.Child).Select(t => t.Text).ToArray();
            if (!labels.Any(t => t.Contains("vivo-fixture") && t.Contains("待登录")) || labels.Any(t => t.Contains("qq-fixture") || t.Contains("QQ fixture")))
                throw new InvalidOperationException("Recovery search did not filter or display the saved account fallback.");
            search.Text = "does-not-exist"; await Task.Delay(50);
            if (!Find<TextBlock>(popup.Child).Any(t => t.Text == "未找到匹配的账号")) throw new InvalidOperationException("Recovery empty-search state missing.");
            var clear = Find<Button>(popup.Child).Single(b => b.Content as string == "清空恢复历史" || b.Content is TextBlock { Text: "清空恢复历史" });
            ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(clear)
                .GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke)).Invoke();
            if (_settings.GetClosedTabs().Count != 0) throw new InvalidOperationException("Recovery history was not cleared.");
        }
        finally { popup.IsOpen = false; _settings.ClearClosedTabs(); }
    }
}
#endif
