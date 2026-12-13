using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

// Owns every child controller until native NewWindowRequested has completed.
// Methods run on the UI dispatcher; native close events only enqueue cleanup.
internal sealed class BrowserPopupManager
{
    internal sealed class Popup
    {
        internal required BrowserPopupSurface Surface;
        internal required WebView2 View;
        internal required string Name;
        internal required object Owner;
        internal required object PresentationOwner;
        internal bool Active;
        internal bool HasContent;
        internal ulong NavigationId;
        internal TaskCompletionSource<bool> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Closed;
        internal bool Closing;
        internal Action? Cleanup;
        internal Action? ReleaseResources;
        internal object? ChildOwner;
        internal Action? StopRequests;
        internal EventSubscriptions Subscriptions { get; } = new();
        internal TaskCompletionSource ClosedCompletion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly List<Action> ClosedCallbacks = new();
    }

    private readonly DispatcherQueue _dispatcher;
    private readonly Grid _host;
    private readonly Func<object, bool> _ownerVisible;
    private readonly List<Popup> _windows = new();
    internal BrowserPopupManager(DispatcherQueue dispatcher, Grid host, Func<object, bool> ownerVisible)
    { _dispatcher = dispatcher; _host = host; _ownerVisible = ownerVisible; _host.IsHitTestVisible = false; }
    internal int Count => _windows.Count;
    internal Popup? Presented { get; private set; }
    internal event Action? PresentationChanged;
    internal bool HeroFeedback { get; set; }
    internal IEnumerable<Popup> AvailablePages => _windows.Where(p => !p.Closing && p.HasContent && _ownerVisible(p.PresentationOwner));
    internal IEnumerable<Popup> PagesFor(object owner) => _windows.Where(p => !p.Closing && ReferenceEquals(p.PresentationOwner, owner));
    internal void Show(Popup popup) { if (_windows.Contains(popup) && !popup.Closing) Activate(popup); }

    internal void RefreshPresentation()
    {
        var selected = _windows.LastOrDefault(p => !p.Closing && p.Active && p.HasContent && p.Ready.Task.IsCompletedSuccessfully && p.Ready.Task.Result && _ownerVisible(p.PresentationOwner));
        bool changed = !ReferenceEquals(Presented, selected);
        Presented = selected;
        foreach (var popup in _windows)
        {
            popup.Surface.HeroFeedback = HeroFeedback; popup.Surface.SynchronizeFallback();
            bool visible = ReferenceEquals(popup, selected);
            // Keep a transparent visual-tree host while EnsureCoreWebView2Async
            // runs. An empty helper window never covers or takes focus from the game.
            popup.Surface.Visibility = visible || !popup.Ready.Task.IsCompleted ? Visibility.Visible : Visibility.Collapsed;
            popup.Surface.Opacity = visible ? 1 : 0;
            popup.Surface.IsHitTestVisible = visible;
            popup.Surface.IsTabStop = visible;
            popup.Surface.IsEnabled = visible;
        }
        _host.IsHitTestVisible = selected != null;
        if (changed) PresentationChanged?.Invoke();
    }

    private void Activate(Popup popup)
    {
        popup.Active = true;
        _windows.Remove(popup); _windows.Add(popup);
        RefreshPresentation();
    }

    internal static bool Allowed(string uri) => uri is "" or "about:blank" ||
        Uri.TryCreate(uri, UriKind.Absolute, out var target) && target.Scheme is "https" or "http" && string.IsNullOrEmpty(target.UserInfo);

    internal async Task<Popup> OpenAsync(object owner, CoreWebView2 parent, string name, bool active, Func<Popup, Task> configure, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(name) && name != "_blank")
        {
            var existing = _windows.FirstOrDefault(p => ReferenceEquals(p.Owner, owner) && p.Name == name && !p.Closing);
            if (existing != null) { if (!await existing.Ready.Task.WaitAsync(token) || existing.Closing) throw new InvalidOperationException("子页面已关闭"); if (active) Activate(existing); return existing; }
        }
        token.ThrowIfCancellationRequested();
        var view = new WebView2 { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var surface = new BrowserPopupSurface { Opacity = 0, IsHitTestVisible = false, IsTabStop = false, IsEnabled = false };
        var ancestor = _windows.FirstOrDefault(p => ReferenceEquals(p, owner) || ReferenceEquals(p.ChildOwner, owner));
        var popup = new Popup { Owner = owner, PresentationOwner = ancestor?.PresentationOwner ?? owner, View = view, Surface = surface, Name = name, Active = active };
        _windows.Add(popup);
        try
        {
            surface.Attach(view);
            surface.FeedbackChanged = () => PresentationChanged?.Invoke();
            surface.CloseRequested = () => QueueClose(popup);
            surface.RetryRequested = () => _dispatcher.TryEnqueue(() =>
            {
                if (popup.Closing) return;
                try { view.CoreWebView2?.Reload(); }
                catch (Exception ex) { surface.CompleteLoad(false, "重试失败"); DiagnosticLog.Write("popup-retry", ex.GetType().Name); }
            });
            _host.Children.Add(surface);
            var options = parent.Environment.CreateCoreWebView2ControllerOptions();
            options.ProfileName = parent.Profile.ProfileName;
            options.IsInPrivateModeEnabled = parent.Profile.IsInPrivateModeEnabled;
            await view.EnsureCoreWebView2Async(parent.Environment, options);
            token.ThrowIfCancellationRequested();
            if (popup.Closing) throw new OperationCanceledException(token);
            var core = view.CoreWebView2;
            Windows.Foundation.TypedEventHandler<CoreWebView2, object> closeRequested = (_, _) => QueueClose(popup);
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationStartingEventArgs> navigating = (_, e) =>
            {
                if (popup.Closing || !Allowed(e.Uri)) { e.Cancel = true; return; }
                popup.NavigationId = e.NavigationId;
                popup.HasContent = !string.IsNullOrEmpty(e.Uri) && e.Uri != "about:blank";
                surface.BeginLoad();
                RefreshPresentation();
            };
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2NavigationCompletedEventArgs> completed = (_, e) =>
            {
                if (popup.Closing || popup.NavigationId != e.NavigationId) return;
                surface.CompleteLoad(e.IsSuccess, e.WebErrorStatus.ToString());
            };
            Windows.Foundation.TypedEventHandler<CoreWebView2, object> historyChanged = (_, _) => { if (ReferenceEquals(Presented, popup)) PresentationChanged?.Invoke(); };
            // Some authorization pages open about:blank and then document.write
            // their form. Reveal only real body content, never an empty helper.
            string contentToken = Guid.NewGuid().ToString("N");
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2WebMessageReceivedEventArgs> content = (_, e) =>
            {
                if (popup.Closing || core.Source != "about:blank" || e.Source != "about:blank" || e.WebMessageAsJson != "\"" + contentToken + "\"") return;
                popup.HasContent = true;
                surface.CompleteLoad(true, "");
                RefreshPresentation();
            };
            Windows.Foundation.TypedEventHandler<CoreWebView2, CoreWebView2ProcessFailedEventArgs> failed = (_, e) => { DiagnosticLog.Write("popup-process-failed", $"kind={e.ProcessFailedKind}; runtime={parent.Environment.BrowserVersionString}"); QueueClose(popup); };
            core.WindowCloseRequested += closeRequested; popup.Subscriptions.Add(() => core.WindowCloseRequested -= closeRequested);
            core.NavigationStarting += navigating; popup.Subscriptions.Add(() => core.NavigationStarting -= navigating);
            core.NavigationCompleted += completed; popup.Subscriptions.Add(() => core.NavigationCompleted -= completed);
            core.HistoryChanged += historyChanged; popup.Subscriptions.Add(() => core.HistoryChanged -= historyChanged);
            core.WebMessageReceived += content; popup.Subscriptions.Add(() => core.WebMessageReceived -= content);
            core.ProcessFailed += failed; popup.Subscriptions.Add(() => core.ProcessFailed -= failed);
            await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                (() => {
                    if (window !== top || location.href !== 'about:blank') return;
                    const observer = new MutationObserver(check);
                    function check() {
                        if (!document.body || !(document.body.innerText.trim() || document.body.querySelector('iframe,img,canvas,form,input,button,video,svg'))) return;
                        observer.disconnect(); chrome.webview.postMessage('CONTENT_TOKEN');
                    }
                    observer.observe(document, {subtree:true,childList:true,characterData:true}); check();
                })();
                """.Replace("CONTENT_TOKEN", contentToken, StringComparison.Ordinal));
            await configure(popup);
            token.ThrowIfCancellationRequested();
            if (popup.Closing) throw new OperationCanceledException(token);
            popup.Ready.TrySetResult(true);
            RefreshPresentation();
            return popup;
        }
        catch (Exception ex) { popup.Ready.TrySetResult(false); QueueClose(popup); throw new InvalidOperationException("子窗口初始化失败", ex); }
    }

    internal void Request(CoreWebView2NewWindowRequestedEventArgs e, object owner, CoreWebView2 parent, Func<Popup, Task> configure, CancellationToken token)
    {
        e.Handled = true;
        if (!Allowed(e.Uri) || token.IsCancellationRequested) return;
        var deferral = e.GetDeferral();
        if (!_dispatcher.TryEnqueue(async () =>
        {
            try
            {
                var popup = await OpenAsync(owner, parent, e.Name, true, configure, token);
                if (!popup.Closing && !token.IsCancellationRequested) e.NewWindow = popup.View.CoreWebView2;
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) DiagnosticLog.Write("popup-create", ex.GetBaseException().Message); }
            finally { deferral.Complete(); }
        })) deferral.Complete();
    }

    internal void CloseOwned(object owner)
    { foreach (var popup in _windows.Where(p => ReferenceEquals(p.Owner, owner)).ToArray()) QueueClose(popup); }

    internal Task CloseOwnedAsync(object owner)
    {
        var owned = _windows.Where(p => ReferenceEquals(p.Owner, owner)).ToArray();
        foreach (var popup in owned) QueueClose(popup);
        return Task.WhenAll(owned.Select(p => p.ClosedCompletion.Task));
    }

    internal void QueueClose(Popup popup)
    {
        if (popup.Closing) return;
        popup.Closing = true;
        RefreshPresentation();
        try { popup.StopRequests?.Invoke(); } catch (Exception ex) { DiagnosticLog.Write("popup-stop", ex.GetType().Name); }
        popup.StopRequests = null;
        _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, async () =>
        {
            await popup.Ready.Task;
            await Task.Yield();
            if (popup.Closed) return;
            await CloseOwnedAsync(popup.ChildOwner ?? popup);
            popup.ChildOwner = null;
            popup.Closed = true;
            _windows.Remove(popup);
            popup.Subscriptions.Dispose();
            try { popup.Cleanup?.Invoke(); } catch (Exception ex) { DiagnosticLog.Write("popup-cleanup", ex.GetType().Name); }
            popup.Cleanup = null;
            try { popup.View.Close(); } catch (Exception ex) { DiagnosticLog.Write("popup-close", ex.GetType().Name); }
            popup.ReleaseResources?.Invoke(); popup.ReleaseResources = null;
            popup.Surface.CloseRequested = null;
            popup.Surface.RetryRequested = null;
            popup.Surface.FeedbackChanged = null;
            popup.Surface.Detach(popup.View);
            _host.Children.Remove(popup.Surface);
            RefreshPresentation();
            foreach (var callback in popup.ClosedCallbacks)
                try { callback(); } catch (Exception ex) { DiagnosticLog.Write("popup-callback", ex.GetType().Name); }
            popup.ClosedCallbacks.Clear();
            popup.ClosedCompletion.TrySetResult();
        });
    }
}
