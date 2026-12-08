using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Jinnangdai.Shell.Views;

// Descriptors contain no controls. ListView requests a card only when its container
// enters the viewport, then drops all card event handlers when it is recycled.
internal sealed record SettingsListItem(string Key, string Revision, Func<FrameworkElement> Build,
    Action<FrameworkElement>? Refresh = null);

internal sealed class VirtualSettingsList : ListView
{
    private readonly ObservableCollection<SettingsListItem> _items = new();
    private readonly Dictionary<SelectorItem, (SettingsListItem Item, FrameworkElement View)> _visible = new();
    internal int RealizedCount => _visible.Count;

    internal VirtualSettingsList(string accessibleName)
    {
        ItemsSource = _items;
        SelectionMode = ListViewSelectionMode.None;
        IsItemClickEnabled = false;
        MaxHeight = 520; // A finite viewport is required inside the settings ScrollViewer.
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetHorizontalScrollMode(this, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, accessibleName);
        ContainerContentChanging += OnContainerContentChanging;
    }

    internal void Reconcile(IEnumerable<SettingsListItem> source)
    {
        var desired = source.ToArray();
        var keys = desired.Select(i => i.Key).ToHashSet();
        for (int i = _items.Count - 1; i >= 0; i--) if (!keys.Contains(_items[i].Key)) _items.RemoveAt(i);
        for (int i = 0; i < desired.Length; i++)
        {
            int index = -1;
            for (int j = i; j < _items.Count; j++) if (_items[j].Key == desired[i].Key) { index = j; break; }
            if (index < 0) _items.Insert(i, desired[i]);
            else
            {
                if (index != i) _items.Move(index, i);
                if (_items[i].Revision != desired[i].Revision) _items[i] = desired[i];
            }
        }
        RefreshVisible();
    }

    internal void RefreshVisible()
    {
        foreach (var pair in _visible.Values.ToArray()) pair.Item.Refresh?.Invoke(pair.View);
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        _visible.Remove(args.ItemContainer);
        args.ItemContainer.Content = null;
        if (!args.InRecycleQueue && args.Item is SettingsListItem item)
        {
            var view = item.Build();
            view.Margin = new Thickness(0, 0, 0, 8);
            args.ItemContainer.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            args.ItemContainer.Padding = new Thickness(0);
            args.ItemContainer.ContentTemplate = null;
            args.ItemContainer.Content = view;
            _visible[args.ItemContainer] = (item, view);
            item.Refresh?.Invoke(view);
        }
        args.Handled = true;
    }
}
