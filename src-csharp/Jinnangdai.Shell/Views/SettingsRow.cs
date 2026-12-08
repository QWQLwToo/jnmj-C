using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Jinnangdai.Shell.Views;

// A setting row measures itself; window resizing does not register new handlers.
public sealed class SettingsRow : Panel
{
    public SettingsRow(FrameworkElement description, FrameworkElement action)
    {
        action.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(description);
        Children.Add(action);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 900 : Math.Max(0, availableSize.Width);
        Children[1].Measure(new Size(Math.Min(220, width), double.PositiveInfinity));
        bool narrow = width < 600;
        double actionWidth = Children[1].DesiredSize.Width;
        Children[0].Measure(new Size(narrow ? width : Math.Max(0, width - actionWidth - 20), double.PositiveInfinity));
        return new Size(width, narrow
            ? Children[0].DesiredSize.Height + 12 + Children[1].DesiredSize.Height
            : Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize.Width < 600)
        {
            double height = Children[0].DesiredSize.Height;
            Children[0].Arrange(new Rect(0, 0, finalSize.Width, height));
            Children[1].Arrange(new Rect(0, height + 12, finalSize.Width, Children[1].DesiredSize.Height));
        }
        else
        {
            double width = Math.Min(finalSize.Width, Children[1].DesiredSize.Width);
            Children[0].Arrange(new Rect(0, 0, Math.Max(0, finalSize.Width - width - 20), finalSize.Height));
            Children[1].Arrange(new Rect(finalSize.Width - width, Math.Max(0, (finalSize.Height - Children[1].DesiredSize.Height) / 2), width, Children[1].DesiredSize.Height));
        }
        return finalSize;
    }
}
