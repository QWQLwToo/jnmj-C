using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Jinnangdai.Shell.Views;

// Measures children with real available width; no parent SizeChanged closures.
public sealed class SettingsActionPanel : Panel
{
    public double Spacing { get; set; } = 8;
    protected override Size MeasureOverride(Size availableSize)
    {
        double limit = double.IsInfinity(availableSize.Width) ? 900 : Math.Max(0, availableSize.Width);
        double x = 0, y = 0, height = 0, width = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(limit, double.PositiveInfinity));
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > limit) { width = Math.Max(width, x - Spacing); y += height + Spacing; x = 0; height = 0; }
            x += size.Width + Spacing;
            height = Math.Max(height, size.Height);
        }
        return new Size(Math.Min(limit, Math.Max(width, Math.Max(0, x - Spacing))), y + height);
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0, y = 0, height = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            double width = Math.Min(size.Width, finalSize.Width);
            if (x > 0 && x + width > finalSize.Width) { y += height + Spacing; x = 0; height = 0; }
            child.Arrange(new Rect(x, y, width, size.Height));
            x += width + Spacing;
            height = Math.Max(height, size.Height);
        }
        return finalSize;
    }
}
