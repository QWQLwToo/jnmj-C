using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Jinnangdai.Shell.Views;

internal sealed class BackgroundMediaLayout : Panel
{
    internal BackgroundMediaLayout(FrameworkElement preview, FrameworkElement details)
    { Children.Add(preview); Children.Add(details); }
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 860;
        bool wide = width >= 640;
        double previewWidth = wide ? Math.Min(360, width * .45) : width;
        Children[0].Measure(new Size(previewWidth, previewWidth * 9 / 16));
        Children[1].Measure(new Size(wide ? width - previewWidth - 24 : width, double.PositiveInfinity));
        return new Size(width, wide ? Math.Max(previewWidth * 9 / 16, Children[1].DesiredSize.Height) : previewWidth * 9 / 16 + 16 + Children[1].DesiredSize.Height);
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        bool wide = finalSize.Width >= 640;
        double width = wide ? Math.Min(360, finalSize.Width * .45) : finalSize.Width;
        double height = width * 9 / 16;
        Children[0].Arrange(new Rect(0, wide ? Math.Max(0, (finalSize.Height - height) / 2) : 0, width, height));
        Children[1].Arrange(wide ? new Rect(width + 24, 0, Math.Max(0, finalSize.Width - width - 24), finalSize.Height) :
            new Rect(0, height + 16, finalSize.Width, Math.Max(0, finalSize.Height - height - 16)));
        return finalSize;
    }
}
