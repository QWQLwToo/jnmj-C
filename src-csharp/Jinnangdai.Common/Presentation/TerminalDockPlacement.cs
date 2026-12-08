namespace Jinnangdai.Common.Presentation;

internal readonly record struct DockRectangle(int X, int Y, int Width, int Height);

internal static class TerminalDockPlacement
{
    // All coordinates are physical pixels, including work areas on monitors with negative origins.
    internal static DockRectangle? Below(DockRectangle owner, DockRectangle workArea, double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0 || owner.Width <= 0 || owner.Height <= 0) return null;
        long bottom = (long)owner.Y + owner.Height;
        long available = (long)workArea.Y + workArea.Height - bottom;
        int minimum = (int)Math.Ceiling(120 * scale);
        if (owner.X < workArea.X || (long)owner.X + owner.Width > (long)workArea.X + workArea.Width ||
            bottom < workArea.Y || bottom > int.MaxValue || available < minimum) return null;
        return new(owner.X, (int)bottom, owner.Width, (int)Math.Min(available, Math.Ceiling(260 * scale)));
    }
}
