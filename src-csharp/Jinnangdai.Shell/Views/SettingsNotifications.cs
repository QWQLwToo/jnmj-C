using System.Diagnostics;
using Jinnangdai.Common.Presentation;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

// This host belongs to the window, never to a section or its ScrollViewer.
internal sealed class SettingsNotifications : UserControl, IDisposable
{
    private readonly StackPanel _panel = new() { Spacing = 8 };
    private readonly ScrollViewer _scroll = new()
    {
        IsTabStop = false, HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    private readonly SettingsToastQueue _queue = new();
    private readonly Dictionary<SettingsToastQueue.Entry, InfoBar> _views = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private long _lastTick;
    private bool _disposed;
    internal bool IsDisposed => _disposed;
    internal bool TimerRunning => _timer.IsEnabled;
    internal int ToastCount => _panel.Children.Count;
    internal SettingsNotifications()
    {
        _scroll.Content = _panel; Content = _scroll; MaxWidth = 380; IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        HorizontalAlignment = HorizontalAlignment.Right; VerticalAlignment = VerticalAlignment.Bottom;
        _timer.Tick += Tick;
        AutomationProperties.SetName(this, "设置操作通知");
    }
    internal void Resize(double width, double height, double bottomReserved = 0)
    {
        double inset = width < 648 ? 12 : 24;
        Margin = new Thickness(inset, inset, inset, inset + Math.Max(0, bottomReserved));
        Width = Math.Max(0, Math.Min(380, width - 2 * inset));
        MaxHeight = Math.Max(0, height - 2 * inset - Math.Max(0, bottomReserved));
    }
    internal void Show(string message, bool error)
    {
        if (_disposed || string.IsNullOrWhiteSpace(message)) return;
        Advance();
        _queue.Push(message, error);
        Reconcile();
        _lastTick = Stopwatch.GetTimestamp();
        _timer.Start();
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_disposed) return;
            UpdateLayout(); _scroll.ChangeView(null, _scroll.ScrollableHeight, null, true);
        });
    }
    private void Advance()
    {
        long now = Stopwatch.GetTimestamp();
        if (_lastTick != 0) _queue.Advance(Stopwatch.GetElapsedTime(_lastTick, now));
        _lastTick = now;
    }
    private void Tick(object? sender, object e) { Advance(); Reconcile(); }
    private void Reconcile()
    {
        foreach (var pair in _views.Where(p => !_queue.Items.Contains(p.Key)).ToArray())
        { _panel.Children.Remove(pair.Value); _views.Remove(pair.Key); }
        foreach (var entry in _queue.Items)
        {
            if (_views.ContainsKey(entry)) continue;
            var toast = new InfoBar
            {
                IsOpen = true, IsClosable = true, Title = entry.Error ? "操作未完成" : "操作成功",
                Message = entry.Message, Severity = entry.Error ? InfoBarSeverity.Error : InfoBarSeverity.Success,
                CornerRadius = new CornerRadius(12), Background = HeroTheme.Brush("HeroSurface"),
                BorderBrush = HeroTheme.Brush("HeroBorder"), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetLiveSetting(toast, AutomationLiveSetting.Polite);
            toast.PointerEntered += (_, _) => { Advance(); entry.PointerInside = true; };
            toast.PointerExited += (_, _) => { Advance(); entry.PointerInside = false; };
            toast.GotFocus += (_, _) => { Advance(); entry.FocusInside = true; };
            toast.LostFocus += (_, _) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_disposed) return;
                    Advance();
                    var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
                    entry.FocusInside = IsDescendant(focused, toast);
                });
            };
            toast.CloseButtonClick += (_, _) => { _queue.Remove(entry); Reconcile(); };
            _views.Add(entry, toast); _panel.Children.Add(toast);
            toast.Loaded += (_, _) =>
            {
                if (!_disposed) FrameworkElementAutomationPeer.FromElement(toast)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            };
        }
        if (_queue.Items.Count == 0) { _timer.Stop(); _lastTick = 0; }
    }
    private static bool IsDescendant(DependencyObject? node, DependencyObject ancestor)
    {
        for (; node != null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, ancestor)) return true;
        return false;
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _timer.Stop(); _timer.Tick -= Tick;
        _queue.Clear(); _views.Clear(); _panel.Children.Clear();
    }
}
