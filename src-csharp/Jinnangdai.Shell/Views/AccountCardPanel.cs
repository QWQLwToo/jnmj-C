using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Jinnangdai.Shell.Views;

public sealed class AccountCardPanel : Panel
{
    private const double Gap = 12;
    private int _columns;
    private double _rowHeight;
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 800 : Math.Max(0, availableSize.Width);
        _columns = Math.Max(1, (int)((width + Gap) / 280));
        double cardWidth = Math.Max(0, (width - Gap * (_columns - 1)) / _columns);
        _rowHeight = 0;
        foreach (var child in Children) { child.Measure(new Size(cardWidth, double.PositiveInfinity)); _rowHeight = Math.Max(_rowHeight, child.DesiredSize.Height); }
        int rows = (Children.Count + _columns - 1) / _columns;
        return new Size(width, rows * (_rowHeight + Gap) - (rows > 0 ? Gap : 0));
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        double width = Math.Max(0, (finalSize.Width - Gap * (_columns - 1)) / _columns);
        for (int i = 0; i < Children.Count; i++) Children[i].Arrange(new Rect((i % _columns) * (width + Gap), (i / _columns) * (_rowHeight + Gap), width, _rowHeight));
        return finalSize;
    }
}
