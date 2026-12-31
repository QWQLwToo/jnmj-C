using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Views;

public sealed partial class MainWindow
{
    private bool IsPopupOwnerVisible(object owner) => !_closed && (owner switch
    {
        TabModel tab => !tab.Closed && ReferenceEquals(tab, _activeTab) && WebSheetOverlay.Visibility != Visibility.Visible,
        AuthorizationAttempt attempt => ReferenceEquals(attempt, _authorizationAttempt) && !attempt.Cancelled &&
            ReferenceEquals(RootTab(_webSheetTab), _activeTab) && WebSheetOverlay.Visibility == Visibility.Visible,
        _ => false
    });

    private static TabModel? RootTab(TabModel? tab)
    {
        var fast = tab;
        while (tab?.Parent is { } parent)
        {
            tab = parent;
            fast = fast?.Parent?.Parent;
            if (ReferenceEquals(tab, fast)) return null;
        }
        return tab;
    }

    private async Task CloseTabPagesAsync(TabModel tab)
    {
        if (ReferenceEquals(RootTab(_webSheetTab), tab)) { CloseWebSheet(); await _webSheetRetirement; }
        await _popups.CloseOwnedAsync(tab);
    }

    private void SyncTabMute(TabModel tab)
    {
        if (tab.Closed) return;
        try
        {
            if (tab.WebView.CoreWebView2 is not { } core || core.IsMuted == tab.Muted) return;
            tab.Muted = core.IsMuted;
            UpdateTabHeader(tab);
        }
        catch (Exception ex) { DiagnosticLog.Write("page-audio", ex.GetType().Name); }
    }

    private void ToggleTabMute(TabModel tab)
    {
        SyncTabMute(tab);
        SetTabMuted(tab, !tab.Muted);
    }

    private void SetTabMuted(TabModel tab, bool muted)
    {
        tab = RootTab(tab) ?? tab;
        if (tab.Closed) return;
        tab.Muted = muted;
        ApplyPageMute(tab.WebView, muted);
        SyncTabMute(tab);
        SyncChildMute(tab);
        UpdateTabHeader(tab);
        RefreshGlobalMute();
    }

    private void SyncChildMute(TabModel tab)
    {
        bool muted = tab.Muted;
        foreach (var page in _popupTabs.Values.Where(t => ReferenceEquals(RootTab(t), tab) && !t.Closed))
        {
            page.Muted = muted;
            ApplyPageMute(page.WebView, muted);
        }
        if (ReferenceEquals(RootTab(_webSheetTab), tab))
        {
            ApplyPageMute(WebSheetWebView, muted);
            if (_authorizationAttempt is { } attempt)
                foreach (var page in _popups.PagesFor(attempt)) ApplyPageMute(page.View, muted);
        }
    }

    private static void ApplyPageMute(WebView2 view, bool muted)
    {
        try { if (view.CoreWebView2 is { } core) core.IsMuted = muted; }
        catch (Exception ex) { DiagnosticLog.Write("page-audio", ex.GetType().Name); }
    }

    private bool TryRunPopupOperation(Action<BrowserPopupManager.Popup> operation)
    {
        if (_popups.Presented is not { } popup) return false;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed || popup.Closing || !ReferenceEquals(_popups.Presented, popup)) return;
            try { operation(popup); }
            catch (Exception ex) { DiagnosticLog.Write("popup-operation", ex.GetType().Name); }
        });
        return true;
    }

    private async Task PrepareEnvironmentRecoveryAsync(CoreWebView2Environment environment)
    {
        if (ReferenceEquals(_webSheetEnvironment, environment) || ReferenceEquals(_pendingWebSheetRetirement?.Environment, environment))
        {
            if (_pendingWebSheetRetirement == null) CloseWebSheet();
            await EnsureWebSheetRetirementAsync();
            if (!_closed) ShowStorageWarning("浏览器环境已重建，请重新发起网页登录。");
        }
        await Task.WhenAll(
        _tabs.Where(t => !t.Closed && ReferenceEquals(t.BrowserEnvironment, environment)).ToArray().Select(tab => RunViewOperationAsync(tab, async () =>
        {
            if (!ReferenceEquals(tab.BrowserEnvironment, environment)) return;
            tab.BrowserExitDetected = true;
            tab.NeedsWebViewRecreation = true;
            tab.Context.ReplaceView();
            tab.Document.Cancel();
            await _popups.CloseOwnedAsync(tab);
            tab.Subscriptions.Dispose();
            ForgetRuntimeDocuments(tab);
            tab.CustomTokens.Clear();
            foreach (var host in tab.CustomRequests.Values) host.AbortAll();
            tab.GmRequests.AbortAll();
            try { if (!tab.ControllerClosed) { tab.ControllerClosed = true; tab.WebView.Close(); } }
            finally { tab.AssetStreams.Clear(); }
            tab.Initialized = false;
        })));
    }

    private Task RunViewOperationAsync(TabModel tab, Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, async () =>
        {
            try
            {
                await tab.Context.Operations.WaitAsync(tab.Lifetime.Token);
                try { if (!tab.Closed && !_closed) await action(); }
                finally { tab.Context.Operations.Release(); }
                completion.TrySetResult();
            }
            catch (OperationCanceledException) { completion.TrySetResult(); }
            catch (Exception ex) { ShowTabFailure(tab, "浏览器操作未完成", ex.GetBaseException().Message); completion.TrySetResult(); }
        })) completion.TrySetResult();
        return completion.Task;
    }

    private Task RefreshStorageRegistrationAsync(TabModel tab)
    {
        tab.StorageRefreshVersion++;
        if (!tab.StorageRegistration.IsCompleted) return tab.StorageRegistration;
        var view = tab.WebView;
        var stamp = tab.Context.Capture();
        async Task UpdateAsync()
        {
            try
            {
                int revision;
                do
                {
                    await Task.Delay(40, tab.Lifetime.Token);
                    if (!tab.Context.IsCurrent(stamp, document: false) || view.CoreWebView2 == null) return;
                    revision = tab.StorageRefreshVersion;
                    var core = view.CoreWebView2;
                    string code = BuildScriptDiagnosticsPolicy() + "\n" +
                        CustomPluginScript.BuildStorageInitialization(tab.ScriptPlugins, tab.Slot, CoreApp.Current!.GmStorage);
                    string next = await core.AddScriptToExecuteOnDocumentCreatedAsync(code);
                    if (!tab.Context.IsCurrent(stamp, document: false)) return;
                    if (tab.StorageScriptId is { } old) core.RemoveScriptToExecuteOnDocumentCreated(old);
                    tab.StorageScriptId = next;
                } while (revision != tab.StorageRefreshVersion);
            }
            catch (OperationCanceledException) { }
        }
        return tab.StorageRegistration = UpdateAsync();
    }

    private void OnGmStorageChanged(GmStorageChange change)
    {
        // Serialize only the small state snapshot. Immutable plugin source and
        // resource bundles remain registered for the lifetime of the controller.
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (_closed || !change.ScriptId.StartsWith("custom-", StringComparison.Ordinal)) return;
            string id = change.ScriptId[7..];
            foreach (var tab in _tabs.Concat(_popupTabs.Values).Where(t => !t.Closed && t.Slot == change.Slot).ToArray())
            {
                try
                {
                    foreach (var target in tab.CustomTokens.Where(t => t.Key.Item2 == id).ToArray())
                    {
                        string json = JsonSerializer.Serialize(new { type = "jnd-custom-result", token = target.Value, id, change = true, key = change.Key, value = change.NewValue, removed = change.Removed, source = change.Source });
                        if (target.Key.Item1 is { } frame) { if (tab.Frames.IsCurrent(frame)) frame.PostWebMessageAsJson(json); }
                        else tab.WebView.CoreWebView2?.PostWebMessageAsJson(json);
                    }
                    await RefreshStorageRegistrationAsync(tab);
                }
                catch (Exception ex) { if (!tab.Closed) DiagnosticLog.Write("gm-storage-sync", ex.GetType().Name); }
            }
        });
    }

    private async Task ConfigurePopupAsync(TabModel parent, BrowserPopupManager.Popup popup)
    {
        var child = new TabModel { Id = _nextTabId++, Slot = parent.Slot, EntryId = parent.EntryId, WebView = popup.View, Parent = parent, TabItem = new TabViewItem() };
        child.Context.SuppressExternalScripts(parent.Context.ExternalScriptsSuppressed);
        _popupTabs[popup] = child;
        popup.ChildOwner = child;
        popup.StopRequests = () => child.Lifetime.Cancel();
        popup.Cleanup = () => { try { DisposeTab(child); } finally { _popupTabs.Remove(popup); } };
        popup.ReleaseResources = child.AssetStreams.Dispose;
        var core = popup.View.CoreWebView2;
        child.Muted = parent.Muted;
        core.IsMuted = child.Muted;
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
        {
            var fixture = ReleaseStartupFixture.Attach(core);
            child.Subscriptions.Add(fixture.Dispose);
        }
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = CoreApp.Current?.DebugMode == true;
        await RegisterBootstrapAsync(child);
        if (popup.Closing || child.Closed || parent.Closed) return;
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2WebMessageReceivedEventArgs> message = (_, e) => { if (!child.Closed) HandleWebMessage(child, e.WebMessageAsJson, e.Source); };
        core.WebMessageReceived += message;
        child.Subscriptions.Add(() => core.WebMessageReceived -= message);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationStartingEventArgs> navigation = (_, e) =>
        {
            child.Context.BeginDocument(); child.NavigationId = e.NavigationId; child.CustomTokens.Clear(); child.CustomMenus.Clear();
            child.GmRequests.AbortAll();
            child.AssetStreams.Clear();
            ForgetRuntimeDocuments(child);
            child.FrameUrls.Clear(); child.FrameNavigationIds.Clear();
            child.Document.Cancel(); child.Document.Dispose(); child.Document = new();
            foreach (var host in child.CustomRequests.Values) host.AbortAll();
        };
        core.NavigationStarting += navigation; child.Subscriptions.Add(() => core.NavigationStarting -= navigation);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2DOMContentLoadedEventArgs> loaded = async (_, e) =>
        {
            if (!child.Closed && !parent.Closed && e.NavigationId == child.NavigationId && IsGameUrl(core.Source))
                await InjectGameEnhancementsAsync(child, null, core.Source, e.NavigationId);
        };
        core.DOMContentLoaded += loaded; child.Subscriptions.Add(() => core.DOMContentLoaded -= loaded);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationCompletedEventArgs> completed = async (_, e) =>
        {
            if (child.Closed || parent.Closed || e.NavigationId != child.NavigationId) return;
            if (!e.IsSuccess)
                DiagnosticLog.Write("channel-popup", $"entry={child.EntryId}; slot={child.Slot}; error={e.WebErrorStatus}", level: DiagnosticLevel.Warning);
            else if (IsGameUrl(core.Source))
                await InjectGameEnhancementsAsync(child, null, core.Source, e.NavigationId);
        };
        core.NavigationCompleted += completed; child.Subscriptions.Add(() => core.NavigationCompleted -= completed);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NewWindowRequestedEventArgs> requested = (_, e) => _popups.Request(e, child, core, p => ConfigurePopupAsync(child, p), child.Lifetime.Token);
        core.NewWindowRequested += requested; child.Subscriptions.Add(() => core.NewWindowRequested -= requested);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2FrameCreatedEventArgs> frame = (_, e) => { if (!child.Closed) AttachFrame(child, e.Frame); };
        core.FrameCreated += frame; child.Subscriptions.Add(() => core.FrameCreated -= frame);
        Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2PermissionRequestedEventArgs> permission = (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.Handled = true; };
        core.PermissionRequested += permission; child.Subscriptions.Add(() => core.PermissionRequested -= permission);
        child.Initialized = true;
    }

    private async Task RetryWithScriptsAsync(TabModel tab)
    {
        tab.Recovery.Reset();
        await RunViewOperationAsync(tab, async () =>
        {
            await _popups.CloseOwnedAsync(tab);
            tab.CustomVersions.Clear();
            tab.CustomTokens.Clear();
            tab.CustomMenus.Clear();
            if (tab.NeedsWebViewRecreation || tab.WebView.CoreWebView2 == null) await RecreateTabWebViewAsync(tab);
            else
            {
                await RegisterBootstrapAsync(tab);
                if (!tab.Closed) tab.WebView.CoreWebView2.Reload();
            }
        });
    }

    private async void BtnSafeRetry_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab is not { } tab) return;
        tab.Context.SuppressExternalScripts(true);
        await RetryWithScriptsAsync(tab);
    }

    private void BtnFailureDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try { string path = DiagnosticLog.Export(); ShowStorageWarning("诊断已导出：" + path); }
        catch (Exception ex) { ShowStorageWarning("诊断导出失败：" + ex.Message); }
    }
}
