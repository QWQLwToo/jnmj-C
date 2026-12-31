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
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DescendantCloseTimeout = TimeSpan.FromSeconds(2);
    private const int MaxPopupsPerOwner = 8;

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
        internal Action? CancelOpening;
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
            if (existing != null) { if (!await existing.Ready.Task.WaitAsync(OpenTimeout, token) || existing.Closing) throw new InvalidOperationException("子页面已关闭"); if (active) Activate(existing); return existing; }
        }
        token.ThrowIfCancellationRequested();
        var ancestor = _windows.FirstOrDefault(p => ReferenceEquals(p, owner) || ReferenceEquals(p.ChildOwner, owner));
        if (ancestor?.Closing == true) throw new OperationCanceledException(token);
        var presentationOwner = ancestor?.PresentationOwner ?? owner;
        if (_windows.Count(p => ReferenceEquals(p.PresentationOwner, presentationOwner)) >= MaxPopupsPerOwner)
            throw new InvalidOperationException("Popup controller limit reached");
        var view = new WebView2 { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var surface = new BrowserPopupSurface { Opacity = 0, IsHitTestVisible = false, IsTabStop = false, IsEnabled = false };
        var popup = new Popup { Owner = owner, PresentationOwner = presentationOwner, View = view, Surface = surface, Name = name, Active = active };
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(token);
        opening.CancelAfter(OpenTimeout);
        var openingToken = opening.Token;
        popup.CancelOpening = opening.Cancel;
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
            await view.EnsureCoreWebView2Async(parent.Environment, options).AsTask().WaitAsync(openingToken);
            openingToken.ThrowIfCancellationRequested();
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
                """.Replace("CONTENT_TOKEN", contentToken, StringComparison.Ordinal)).AsTask().WaitAsync(openingToken);
            openingToken.ThrowIfCancellationRequested();
            await configure(popup).WaitAsync(openingToken);
            openingToken.ThrowIfCancellationRequested();
            popup.Ready.TrySetResult(true);
            RefreshPresentation();
            return popup;
        }
        catch (Exception ex) { popup.Ready.TrySetResult(false); QueueClose(popup); throw new InvalidOperationException("子窗口初始化失败", ex); }
        finally { popup.CancelOpening = null; }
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
                token.ThrowIfCancellationRequested();
                var popup = await OpenAsync(owner, parent, e.Name, true, configure, token);
                if (!popup.Closing && !token.IsCancellationRequested) e.NewWindow = popup.View.CoreWebView2;
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) DiagnosticLog.Write("popup-create", ex.GetBaseException().Message); }
            finally { TryCleanup("popup-deferral", deferral.Complete); }
        })) TryCleanup("popup-deferral", deferral.Complete);
    }

    internal void CloseOwned(object owner)
        => QueueCloseTree(_windows.Where(p => ReferenceEquals(p.Owner, owner)));

    internal Task CloseOwnedAsync(object owner)
    {
        var owned = _windows.Where(p => ReferenceEquals(p.Owner, owner)).ToArray();
        QueueCloseTree(owned);
        return Task.WhenAll(owned.Select(p => p.ClosedCompletion.Task));
    }

    internal void QueueClose(Popup popup) => QueueCloseTree([popup]);

    private void QueueCloseTree(IEnumerable<Popup> roots)
    {
        var pending = new Stack<Popup>(roots.Where(popup => !popup.Closing));
        if (pending.Count == 0) return;
        var byOwner = _windows.ToLookup(popup => popup.Owner, ReferenceEqualityComparer.Instance);
        var closing = new List<(Popup Popup, Popup[] Children)>();
        while (pending.TryPop(out var popup))
        {
            if (popup.Closing) continue;
            popup.Closing = true;
            var children = popup.ChildOwner is { } childOwner
                ? byOwner[popup].Concat(byOwner[childOwner]).ToArray()
                : byOwner[popup].ToArray();
            closing.Add((popup, children));
            foreach (var child in children) pending.Push(child);
        }
        foreach (var entry in closing)
        {
            var popup = entry.Popup;
            TryCleanup("popup-cancel-open", popup.CancelOpening);
            popup.Ready.TrySetResult(false);
            TryCleanup("popup-stop", popup.StopRequests);
            popup.StopRequests = null;
        }
        TryCleanup("popup-presentation", RefreshPresentation);
        for (int index = closing.Count - 1; index >= 0; index--)
        {
            var (popup, children) = closing[index];
            if (!_dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => _ = FinishCloseAsync(popup, children)))
                _ = FinishCloseAsync(popup, children);
        }
    }

    private async Task FinishCloseAsync(Popup popup, Popup[] children)
    {
        try
        {
            if (children.Any(child => !child.ClosedCompletion.Task.IsCompleted))
            {
                try { await Task.WhenAll(children.Select(child => child.ClosedCompletion.Task)).WaitAsync(DescendantCloseTimeout); }
                catch (TimeoutException) { DiagnosticLog.Write("popup-descendant-close-timeout", $"count={children.Length}"); }
            }
        }
        finally
        {
            popup.ChildOwner = null;
            popup.Closed = true;
            _windows.Remove(popup);
            TryCleanup("popup-unsubscribe", popup.Subscriptions.Dispose);
            TryCleanup("popup-cleanup", popup.Cleanup);
            popup.Cleanup = null;
            TryCleanup("popup-close", popup.View.Close);
            TryCleanup("popup-release", popup.ReleaseResources);
            popup.ReleaseResources = null;
            popup.Surface.CloseRequested = null;
            popup.Surface.RetryRequested = null;
            popup.Surface.FeedbackChanged = null;
            TryCleanup("popup-detach", () => popup.Surface.Detach(popup.View));
            TryCleanup("popup-remove", () => _host.Children.Remove(popup.Surface));
            TryCleanup("popup-presentation", RefreshPresentation);
            var callbacks = popup.ClosedCallbacks.ToArray();
            popup.ClosedCallbacks.Clear();
            foreach (var callback in callbacks)
                TryCleanup("popup-callback", callback);
            popup.ClosedCompletion.TrySetResult();
        }
    }

    private static void TryCleanup(string stage, Action? action)
    {
        try { action?.Invoke(); } catch (Exception ex) { DiagnosticLog.Write(stage, ex.GetType().Name); }
    }
}
