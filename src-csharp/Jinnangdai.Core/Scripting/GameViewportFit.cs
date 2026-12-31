using System;

namespace Jinnangdai.Core.Scripting;

internal readonly record struct GameViewportBounds(double Width, double Height, double Left, double Top, double Scale);

internal static class GameViewportFit
{
    internal const double MinimumScale = 0.25;
    internal const double MaximumScale = 1.5;

    internal static double NormalizeScale(double scale) => double.IsFinite(scale)
        ? Math.Clamp(scale, MinimumScale, MaximumScale)
        : 1.0;

    internal static GameViewportBounds Calculate(double availableWidth, double availableHeight, double contentWidth = 1600, double contentHeight = 900, double viewportScale = 1.0)
    {
        if (!double.IsFinite(availableWidth) || !double.IsFinite(availableHeight) || !double.IsFinite(contentWidth) || !double.IsFinite(contentHeight) ||
            availableWidth <= 0 || availableHeight <= 0 || contentWidth <= 0 || contentHeight <= 0)
            return new GameViewportBounds(0, 0, 0, 0, 0);

        double scale = Math.Min(availableWidth / contentWidth, availableHeight / contentHeight) * NormalizeScale(viewportScale);
        double width = Math.Floor(contentWidth * scale);
        double height = Math.Floor(contentHeight * scale);
        return new GameViewportBounds(width, height, Math.Max(0, Math.Floor((availableWidth - width) / 2)),
            Math.Max(0, Math.Floor((availableHeight - height) / 2)), scale);
    }
}
