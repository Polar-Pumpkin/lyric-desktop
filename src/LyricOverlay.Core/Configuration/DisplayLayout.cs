namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Pure layout math for migrating element positions when the overlay window moves
/// across displays of different sizes: positions scale proportionally and are
/// clamped so elements never fly off the new screen.
/// </summary>
public static class DisplayLayout
{
    /// <summary>
    /// Maps a position from one display bounds to another, scaling proportionally and
    /// clamping so the element (of the given size, 0 when unknown) stays on-screen.
    /// Degenerate (non-positive) bounds fall back to the origin.
    /// </summary>
    public static (double X, double Y) MigratePosition(
        double x, double y, double width, double height,
        double oldWidth, double oldHeight, double newWidth, double newHeight)
    {
        if (oldWidth <= 0 || oldHeight <= 0 || newWidth <= 0 || newHeight <= 0)
        {
            return (0, 0);
        }

        var scaledX = x / oldWidth * newWidth;
        var scaledY = y / oldHeight * newHeight;
        var maxX = Math.Max(0, newWidth - width);
        var maxY = Math.Max(0, newHeight - height);
        return (Math.Clamp(scaledX, 0, maxX), Math.Clamp(scaledY, 0, maxY));
    }
}
