using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Jinnangdai.Shell.Views;

// Adapts the existing settings commands to a data-only presentation. Password controls
// are deliberately unsupported. Only the active section retains its command objects.
internal sealed class SettingsWebProjection(Action changed) : IDisposable
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Image, Preview> Previews = new();
    private sealed record Preview(string Data);
    internal static void SetPreview(Image image, string data) { Previews.Remove(image); Previews.Add(image, new(data)); }
    internal sealed record Node(string id, string kind, string? text = null, object? value = null,
        bool disabled = false, double? min = null, double? max = null, double? step = null,
        string[]? options = null, Node[]? children = null, string? heading = null);
    private readonly Dictionary<string, FrameworkElement> _controls = new();
    private readonly Dictionary<FrameworkElement, string> _ids = new();
    private readonly List<(DependencyObject Owner, DependencyProperty Property, long Token)> _subscriptions = new();
    private int _sequence;
    private readonly string _prefix = Guid.NewGuid().ToString("N");
    private string Id(FrameworkElement control)
    {
        if (_ids.TryGetValue(control, out var id)) return id;
        id = _prefix + "-" + ++_sequence; _ids[control] = id; _controls[id] = control;
        Watch(control, UIElement.VisibilityProperty);
        if (control is Control) Watch(control, Control.IsEnabledProperty);
        switch (control)
        {
            case ToggleSwitch: Watch(control, ToggleSwitch.IsOnProperty); break;
            case CheckBox: Watch(control, ToggleButton.IsCheckedProperty); break;
            case ComboBox: Watch(control, Selector.SelectedIndexProperty); break;
            case Slider: Watch(control, RangeBase.ValueProperty); break;
            case NumberBox: Watch(control, NumberBox.ValueProperty); break;
            case TextBox: Watch(control, TextBox.TextProperty); break;
            case Button: Watch(control, ContentControl.ContentProperty); break;
            case Expander: Watch(control, Expander.IsExpandedProperty); break;
            case ProgressBar:
                Watch(control, RangeBase.ValueProperty); Watch(control, RangeBase.MinimumProperty); Watch(control, RangeBase.MaximumProperty);
                Watch(control, ProgressBar.IsIndeterminateProperty); break;
            case InfoBar:
                Watch(control, InfoBar.IsOpenProperty); Watch(control, InfoBar.TitleProperty);
                Watch(control, InfoBar.MessageProperty); Watch(control, InfoBar.SeverityProperty); break;
        }
        return id;
    }
    private void Watch(DependencyObject owner, DependencyProperty property)
        => _subscriptions.Add((owner, property, owner.RegisterPropertyChangedCallback(property, (_, _) => changed())));
    internal Node[] Read(Panel panel, Func<FrameworkElement, bool>? include = null) => panel.Children.OfType<FrameworkElement>().Where(n => include?.Invoke(n) != false).Select(Read).OfType<Node>().ToArray();
    internal Node? Read(FrameworkElement element)
    {
        string id = Id(element);
        if (element.Visibility == Visibility.Collapsed || element is VirtualSettingsList or PasswordBox) return null;
        bool disabled = element is Control c && !c.IsEnabled;
        string label = AutomationProperties.GetName(element);
        switch (element)
        {
            case TextBlock text:
                if (!_subscriptions.Any(s => ReferenceEquals(s.Owner, text) && s.Property == TextBlock.TextProperty)) Watch(text, TextBlock.TextProperty);
                return new(id, "text", text.Text);
            case ToggleSwitch toggle: return new(id, "switch", label, toggle.IsOn, disabled);
            case CheckBox check: return new(id, "checkbox", check.Content?.ToString(), check.IsChecked == true, disabled);
            case ComboBox combo:
                return new(id, "select", label, combo.SelectedIndex, disabled,
                    options: combo.Items.Select(i => i is ComboBoxItem item ? item.Content?.ToString() ?? "" : i?.ToString() ?? "").ToArray());
            case Slider slider: return new(id, "slider", label, slider.Value, disabled, slider.Minimum, slider.Maximum, slider.StepFrequency);
            case NumberBox number: return new(id, "number", label, double.IsFinite(number.Value) ? number.Value : 0, disabled,
                double.IsFinite(number.Minimum) ? number.Minimum : null, double.IsFinite(number.Maximum) ? number.Maximum : null, number.SmallChange);
            case TextBox input: return new(id, "input", label.Length > 0 ? label : input.PlaceholderText, input.Text, disabled);
            case Button button: return new(id, "button", string.IsNullOrEmpty(label) ? ContentText(button.Content) : label, disabled: disabled);
            case HyperlinkButton link: return new(id, "button", ContentText(link.Content), disabled: disabled);
            case Expander expander: return new(id, "expander", ContentText(expander.Header), expander.IsExpanded, children: ReadContent(expander.Content));
            case InfoBar info:
                return !info.IsOpen ? null : new(id, "notice", info.Message,
                    info.Severity switch { InfoBarSeverity.Error => "danger", InfoBarSeverity.Warning => "warning", InfoBarSeverity.Success => "success", InfoBarSeverity.Informational => "accent", _ => "default" },
                    children: ReadContent(info.ActionButton), heading: info.Title);
            case ProgressBar progress: return new(id, "progress", value: progress.IsIndeterminate ? null : progress.Value, min: progress.Minimum, max: progress.Maximum);
            case Image image: return Previews.TryGetValue(image, out var preview) ? new(id, "image", "背景封面预览", preview.Data) : null;
            case Panel group:
                string kind = group.Tag as string is "hero-card" or "hero-header" ? (string)group.Tag :
                    group is SettingsActionPanel ? "actions" : group is BackgroundMediaLayout ? "media" : "group";
                if (kind == "hero-card" && group.Children.Count == 1 && group.Children[0] is SettingsRow row && row.Children[0] is Panel labels)
                    return new(id, kind, children: Read(labels).Concat(row.Children.Skip(1).OfType<FrameworkElement>().Select(Read).OfType<Node>()).ToArray());
                return new(id, kind, children: Read(group));
            case Border border: return new(id, "group", children: ReadContent(border.Child));
            case ContentControl content: return new(id, "group", children: ReadContent(content.Content));
            default: return null;
        }
    }
    private static string ContentText(object? value) => value switch
    {
        string text => text,
        TextBlock text => text.Text,
        Panel panel => string.Join(" ", panel.Children.Select(ContentText).Where(t => t.Length > 0)),
        ContentControl content => ContentText(content.Content),
        _ => ""
    };
    private Node[] ReadContent(object? content) => content is FrameworkElement element && Read(element) is { } node ? [node] :
        content is string text ? [new("", "text", text)] : [];
    internal async Task<bool> ApplyAsync(string id, JsonElement value)
    {
        if (_controls.TryGetValue(id, out var control) && control is HyperlinkButton { NavigateUri: { } uri } link &&
            link.Visibility != Visibility.Collapsed && link.IsEnabled && uri.Scheme == "https")
        {
            bool launched = await Windows.System.Launcher.LaunchUriAsync(uri);
            if (!launched) Jinnangdai.Shell.Helpers.UiOperationRecord.Current?.Fail();
            return launched;
        }
        return Apply(id, value);
    }
    internal bool Apply(string id, JsonElement value)
    {
        if (!_controls.TryGetValue(id, out var control) || control.Visibility == Visibility.Collapsed || control is Control { IsEnabled: false }) return false;
        switch (control)
        {
            case HyperlinkButton { NavigateUri: { } uri } when uri.Scheme == "https":
                _ = Windows.System.Launcher.LaunchUriAsync(uri); break;
            case Button button:
                if (new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke) is IInvokeProvider provider) provider.Invoke();
                break;
            case ToggleSwitch toggle when value.ValueKind is JsonValueKind.True or JsonValueKind.False: toggle.IsOn = value.GetBoolean(); break;
            case CheckBox check when value.ValueKind is JsonValueKind.True or JsonValueKind.False: check.IsChecked = value.GetBoolean(); break;
            case Expander expander when value.ValueKind is JsonValueKind.True or JsonValueKind.False: expander.IsExpanded = value.GetBoolean(); break;
            case ComboBox combo when value.TryGetInt32(out var index) && index >= 0 && index < combo.Items.Count: combo.SelectedIndex = index; break;
            case Slider slider when value.TryGetDouble(out var number) && double.IsFinite(number): slider.Value = Math.Clamp(number, slider.Minimum, slider.Maximum); break;
            case NumberBox box when value.TryGetDouble(out var number) && double.IsFinite(number): box.Value = Math.Clamp(number, box.Minimum, box.Maximum); break;
            case TextBox input when value.ValueKind == JsonValueKind.String: input.Text = (value.GetString() ?? "")[..Math.Min(value.GetString()?.Length ?? 0, 4096)]; break;
            default: return false;
        }
        changed(); return true;
    }
    public void Dispose()
    {
        foreach (var (owner, property, token) in _subscriptions) owner.UnregisterPropertyChangedCallback(property, token);
        _subscriptions.Clear(); _controls.Clear(); _ids.Clear();
    }
}
