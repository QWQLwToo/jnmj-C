using System.Collections.ObjectModel;
using Jinnangdai.Common.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Jinnangdai.Shell.Views;

public sealed class RuntimeTerminalLine
{
    public string Text { get; init; } = "";
    public string Time { get; init; } = "";
    public string Level { get; init; } = "";
    public string Category { get; init; } = "";
    public string Message { get; init; } = "";
    public Brush Foreground { get; init; } = new SolidColorBrush(Colors.White);
    public Brush LevelForeground { get; init; } = new SolidColorBrush(Colors.White);
    public Brush CategoryForeground { get; init; } = new SolidColorBrush(Colors.White);
}

// A view over the application's real diagnostic output, including actual stdout/stderr.
internal sealed class SettingsTerminalPanel : UserControl, IDisposable
{
    private const int Capacity = 500;
    private readonly List<RuntimeOutput> _history = new();
    private readonly ObservableCollection<RuntimeTerminalLine> _lines = new();
    private readonly ListView _output;
    private readonly TextBlock _state = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly CheckBox _follow = new() { Content = "跟随", IsChecked = true, MinWidth = 0, FontSize = 12 };
    private readonly ComboBox _filter = new() { Width = 130, MinHeight = 30, FontSize = 12 };
    private readonly ComboBox _category = new() { Width = 130, MinHeight = 30, FontSize = 12 };
    private readonly CheckBox _technical = new() { Content = "技术详情", IsChecked = false, MinWidth = 0, FontSize = 12 };
    private readonly TextBox _search = new() { PlaceholderText = "筛选输出", Width = 112, MinHeight = 30, FontSize = 12, MaxLength = 120 };
    private readonly Button _pause;
    private bool _paused, _disposed, _followQueued;
    private long _cursor, _dropped;
    private string _summary = "";
    internal bool IsDisposed => _disposed;
    internal bool IsPaused => _paused;
    internal int LineCount => _lines.Count;
    internal string TextSnapshot => string.Join(Environment.NewLine, _lines.Select(l => l.Text));
    internal bool IsAtLatest => _lines.Count == 0 || OutputScroll is { } scroll && scroll.ScrollableHeight - scroll.VerticalOffset < 2 && _output.ContainerFromIndex(_lines.Count - 1) != null;
    internal string OutputGeometry => $"height={_output.ActualHeight}; lines={_lines.Count}; panel={_output.ItemsPanelRoot?.GetType().Name}; scrolls=" + string.Join(" | ", Descendants(_output).OfType<ScrollViewer>().Select(s => $"offset={s.VerticalOffset}; max={s.ScrollableHeight}; viewport={s.ViewportHeight}; extent={s.ExtentHeight}"));
    private ScrollViewer? OutputScroll => Descendants(_output).OfType<ScrollViewer>().FirstOrDefault();

    internal SettingsTerminalPanel(Action collapse)
    {
        RequestedTheme = ElementTheme.Dark;
        // The B shell has explicit light surface resources; the terminal owns a stable dark palette.
        foreach (var control in new Control[] { _filter, _category, _search })
        {
            control.Background = ColorBrush(0x25, 0x2C, 0x36); control.Foreground = ColorBrush(0xE0, 0xE6, 0xEF);
            control.BorderBrush = ColorBrush(0x48, 0x53, 0x63); control.BorderThickness = new Thickness(1); control.CornerRadius = new CornerRadius(4);
        }
        _follow.Foreground = ColorBrush(0xE0, 0xE6, 0xEF);
        _technical.Foreground = ColorBrush(0xE0, 0xE6, 0xEF);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        var root = new Grid { Background = ColorBrush(0x10, 0x13, 0x18), BorderBrush = ColorBrush(0x30, 0x37, 0x44), BorderThickness = new Thickness(0, 1, 0, 0) };
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(12, 6, 12, 6) };
        tools.Children.Add(new TextBlock { Text = ">_ 运行终端", FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Foreground = ColorBrush(0xE0, 0xE6, 0xEF) });
        _pause = ActionButton("暂停", "暂停显示，软件日志继续记录", () =>
        {
            _paused = !_paused; _pause!.Content = _paused ? "继续" : "暂停";
            Refresh(_summary);
        });
        tools.Children.Add(_pause);
        _follow.Checked += (_, _) => { UpdateScrollMode(); FollowLatest(); };
        _follow.Unchecked += (_, _) => UpdateScrollMode();
        tools.Children.Add(_follow);
        _filter.Items.Add("全部级别"); _filter.Items.Add("警告与错误"); _filter.SelectedIndex = 0;
        _filter.SelectionChanged += (_, _) => RebuildVisible();
        AutomationProperties.SetName(_filter, "按日志级别筛选"); tools.Children.Add(_filter);
        foreach (string group in RuntimeLogPresentation.Groups) _category.Items.Add(group);
        _category.SelectedIndex = 0; _category.SelectionChanged += (_, _) => RebuildVisible();
        AutomationProperties.SetName(_category, "按运行分类筛选"); tools.Children.Add(_category);
        _search.TextChanged += (_, _) => RebuildVisible();
        AutomationProperties.SetName(_search, "筛选运行输出"); tools.Children.Add(_search);
        _technical.Checked += (_, _) => RebuildVisible(); _technical.Unchecked += (_, _) => RebuildVisible();
        ToolTipService.SetToolTip(_technical, "显示实际脱敏原文；导出的诊断日志始终保留技术详情"); tools.Children.Add(_technical);
        tools.Children.Add(ActionButton("复制", "复制当前筛选的脱敏输出", Copy));
        tools.Children.Add(ActionButton("导出", "导出实际诊断日志文件", Export));
        tools.Children.Add(ActionButton("清屏", "只清空本面板，磁盘日志继续保留", Clear));
        tools.Children.Add(ActionButton("收起", "收起底部终端", collapse));
        var toolScroll = new ScrollViewer { Content = tools, HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = ColorBrush(0x1A, 0x1F, 0x27) };
        root.Children.Add(toolScroll);
        _output = new ListView { ItemsSource = _lines, SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false,
            Padding = new Thickness(12, 4, 12, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
                <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                    <TextBlock Foreground="{Binding Foreground}" FontFamily="Cascadia Mono, Consolas, Microsoft YaHei UI"
                        FontSize="12" IsTextSelectionEnabled="True" TextWrapping="Wrap" Padding="0,1">
                        <Run Text="{Binding Time}" Foreground="#8794AA" /><Run Text="{Binding Level}" Foreground="{Binding LevelForeground}" FontWeight="SemiBold" /><Run Text="{Binding Category}" Foreground="{Binding CategoryForeground}" FontWeight="SemiBold" /><Run Text="{Binding Message}" />
                    </TextBlock>
                </DataTemplate>
                """),
            ItemsPanel = (ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
                <ItemsPanelTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                    <ItemsStackPanel ItemsUpdatingScrollMode="KeepLastItemInView" />
                </ItemsPanelTemplate>
                """),
            ItemContainerStyle = (Style)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
                <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ListViewItem">
                    <Setter Property="MinHeight" Value="0" /><Setter Property="Padding" Value="0" />
                    <Setter Property="HorizontalContentAlignment" Value="Stretch" />
                </Style>
                """) };
        AutomationProperties.SetName(_output, "软件实时运行输出");
        ScrollViewer.SetVerticalScrollMode(_output, ScrollMode.Enabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_output, ScrollBarVisibility.Auto);
        Grid.SetRow(_output, 1); root.Children.Add(_output);
        _state.Foreground = ColorBrush(0xAC, 0xB8, 0xC9); _state.Margin = new Thickness(12, 4, 12, 6);
        Grid.SetRow(_state, 2); root.Children.Add(_state);
        Content = root;
        Loaded += (_, _) => { UpdateScrollMode(); FollowLatest(); };
        _output.SizeChanged += (_, _) => FollowLatest();
    }

    private static SolidColorBrush ColorBrush(byte r, byte g, byte b) => new(Windows.UI.Color.FromArgb(255, r, g, b));
    private static Button ActionButton(string text, string description, Action action)
    {
        var button = new Button { Content = text, FontSize = 12, MinWidth = 0, MinHeight = 30, Padding = new Thickness(8, 4, 8, 4),
            Background = ColorBrush(0x25, 0x2C, 0x36), Foreground = ColorBrush(0xE0, 0xE6, 0xEF),
            BorderBrush = ColorBrush(0x48, 0x53, 0x63), CornerRadius = new CornerRadius(4) };
        AutomationProperties.SetName(button, description); ToolTipService.SetToolTip(button, description);
        button.Click += (_, _) => action(); return button;
    }

    internal void Refresh(string summary)
    {
        if (_disposed) return;
        _summary = summary;
        if (!_paused)
        {
            var batch = DiagnosticLog.ReadOutput(_cursor);
            _cursor = batch.Cursor; _dropped += batch.Dropped;
            foreach (var item in batch.Entries)
            {
                if (_history.Count == Capacity)
                {
                    var first = _history[0]; _history.RemoveAt(0);
                    if (Matches(first)) _lines.RemoveAt(0);
                }
                _history.Add(item);
                if (Matches(item)) _lines.Add(Line(item));
            }
            if (batch.Entries.Length > 0) FollowLatest();
        }
        long pending = Math.Max(0, DiagnosticLog.OutputSequence - _cursor);
        _state.Text = $"{(_paused ? "显示已暂停" : "实时输出")} · PID {Environment.ProcessId} · {_lines.Count}/{_history.Count} 行" +
            (pending > 0 ? $" · {pending} 条待显示" : "") + (_dropped > 0 ? $" · 缓存滚动略过 {_dropped} 条（更多记录可导出）" : "") + " · " + summary;
        ToolTipService.SetToolTip(_state, _state.Text);
    }

    private bool Matches(RuntimeOutput item) => (_filter.SelectedIndex != 1 || item.Level is DiagnosticLevel.Warning or DiagnosticLevel.Error) &&
        (_category.SelectedIndex <= 0 || RuntimeLogPresentation.Group(item.Category) == _category.SelectedItem as string) &&
        (string.IsNullOrWhiteSpace(_search.Text) || item.Text.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase) ||
            RuntimeLogPresentation.Message(item, _technical.IsChecked == true).Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase));
    private RuntimeTerminalLine Line(RuntimeOutput item) => new()
    {
        Text = $"{item.Time:HH:mm:ss.fff}  {item.LevelLabel}  [{item.Category}] {RuntimeLogPresentation.Message(item, _technical.IsChecked == true)}",
        Time = $"{item.Time:HH:mm:ss.fff}  ", Level = item.LevelLabel + "  ", Category = $"[{item.Category}] ", Message = RuntimeLogPresentation.Message(item, _technical.IsChecked == true),
        LevelForeground = item.Level switch { DiagnosticLevel.Success => ColorBrush(0x79, 0xD9, 0x9F), DiagnosticLevel.Warning => ColorBrush(0xF4, 0xCA, 0x78),
            DiagnosticLevel.Error => ColorBrush(0xFF, 0x90, 0x9A), _ => ColorBrush(0x83, 0xB9, 0xFF) },
        CategoryForeground = CategoryBrush(item.Category),
        Foreground = item.Level switch { DiagnosticLevel.Success => ColorBrush(0x79, 0xD9, 0x9F), DiagnosticLevel.Warning => ColorBrush(0xF4, 0xCA, 0x78),
            DiagnosticLevel.Error => ColorBrush(0xFF, 0x90, 0x9A), _ => ColorBrush(0xD6, 0xDB, 0xE4) }
    };
    private static Brush CategoryBrush(string category)
    {
        if (category.Contains("performance", StringComparison.OrdinalIgnoreCase)) return ColorBrush(0xC4, 0xAB, 0xFF);
        if (category.Contains("stderr", StringComparison.OrdinalIgnoreCase) || category.Contains("crash", StringComparison.OrdinalIgnoreCase)) return ColorBrush(0xFF, 0xA6, 0xAF);
        if (category.Contains("settings", StringComparison.OrdinalIgnoreCase)) return ColorBrush(0x85, 0xD8, 0xBE);
        if (category.Contains("background", StringComparison.OrdinalIgnoreCase) || category.Contains("media", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("plugin", StringComparison.OrdinalIgnoreCase)) return ColorBrush(0xE8, 0xBF, 0x8A);
        return ColorBrush(0x81, 0xCF, 0xE0);
    }
    private void RebuildVisible()
    {
        if (_disposed) return;
        _lines.Clear(); foreach (var item in _history.Where(Matches)) _lines.Add(Line(item));
        Refresh(_summary); FollowLatest();
    }
    private void FollowLatest()
    {
        if (_disposed || _follow.IsChecked != true || _lines.Count == 0 || _followQueued || _output == null) return;
        _followQueued = true;
        if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _followQueued = false;
            if (!_disposed && _follow.IsChecked == true && _lines.Count > 0 && Visibility == Visibility.Visible)
            {
                _output.UpdateLayout();
                _output.ScrollIntoView(_lines[^1], ScrollIntoViewAlignment.Leading);
                _output.UpdateLayout();
                if (OutputScroll is { } scroll) scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
            }
        })) _followQueued = false;
    }
    private void UpdateScrollMode()
    {
        if (_output?.ItemsPanelRoot is ItemsStackPanel panel)
            panel.ItemsUpdatingScrollMode = _follow.IsChecked == true ? ItemsUpdatingScrollMode.KeepLastItemInView : ItemsUpdatingScrollMode.KeepItemsInView;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
    private void Copy()
    {
        try { var data = new DataPackage(); data.SetText(_summary + Environment.NewLine + TextSnapshot); Clipboard.SetContent(data); Clipboard.Flush(); _state.Text = "已复制当前脱敏输出"; }
        catch { _state.Text = "复制失败，可重试或导出日志"; }
    }
    private async void Export()
    {
        try
        {
            string path = await Task.Run(DiagnosticLog.Export);
            if (_disposed) return;
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            await Windows.System.Launcher.LaunchFileAsync(file);
            if (!_disposed) _state.Text = "已导出诊断日志 · " + path;
        }
        catch (Exception ex) { DiagnosticLog.Write("diagnostic-export", ex.Message, level: DiagnosticLevel.Error); if (!_disposed) _state.Text = "导出失败，详见运行输出"; }
    }
    private void Clear()
    {
        _cursor = DiagnosticLog.OutputSequence; _history.Clear(); _lines.Clear(); _dropped = 0; Refresh(_summary);
    }
    public void Dispose()
    {
        _disposed = true; _lines.Clear(); _history.Clear(); _summary = "";
    }
}
