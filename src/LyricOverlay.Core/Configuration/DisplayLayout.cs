namespace LyricOverlay.Core.Configuration;

/// <summary>Quick-position presets for placing an element on the overlay canvas.</summary>
public enum PresetPosition
{
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    Center,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

/// <summary>
/// Pure layout math for migrating element positions when the overlay window moves
/// across displays of different sizes: positions scale proportionally and are
/// clamped so elements never fly off the new screen.
/// </summary>
public static class DisplayLayout
{
    /// <summary>Distance a preset-placed element keeps from the canvas edges, in DIPs.</summary>
    public const double PresetMargin = 40;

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

    /// <summary>Migrates every element's position from one display bounds to another
    /// (see <see cref="MigratePosition"/>). Each element's configured size (see
    /// <see cref="ElementConfig.SizeHint"/>) keeps it on-screen; content-driven sizes
    /// impose no constraint.</summary>
    public static void MigrateElements(
        IEnumerable<ElementConfig> elements,
        double oldWidth, double oldHeight, double newWidth, double newHeight)
    {
        foreach (var element in elements)
        {
            var (x, y) = MigratePosition(
                element.X, element.Y, element.SizeHint.Width, element.SizeHint.Height,
                oldWidth, oldHeight, newWidth, newHeight);
            element.X = x;
            element.Y = y;
        }
    }

    /// <summary>
    /// Computes the Config.X/Y for a quick-position preset so the element keeps
    /// <see cref="PresetMargin"/> from the canvas edges. Anchored elements (karaoke,
    /// title+artist) treat Config.X as their alignment point, so the anchor lands on the
    /// preset column offset by the element's own anchor fraction; unanchored elements
    /// treat it as the top-left corner and are offset by their own size instead.
    /// </summary>
    public static (double X, double Y) PresetAnchor(
        PresetPosition preset, double canvasWidth, double canvasHeight,
        double elementWidth, double elementHeight, bool anchored, double anchorFraction)
    {
        var horizontal = preset switch
        {
            PresetPosition.TopLeft or PresetPosition.MiddleLeft or PresetPosition.BottomLeft => 0,
            PresetPosition.TopRight or PresetPosition.MiddleRight or PresetPosition.BottomRight => 2,
            _ => 1,
        };
        var vertical = preset switch
        {
            PresetPosition.TopLeft or PresetPosition.TopCenter or PresetPosition.TopRight => 0,
            PresetPosition.BottomLeft or PresetPosition.BottomCenter or PresetPosition.BottomRight => 2,
            _ => 1,
        };

        var anchorOffset = anchored ? anchorFraction * elementWidth : 0;
        var x = horizontal switch
        {
            0 => PresetMargin + anchorOffset,
            1 => anchored ? canvasWidth / 2 : (canvasWidth - elementWidth) / 2,
            _ => canvasWidth - PresetMargin - elementWidth + anchorOffset,
        };
        var y = vertical switch
        {
            0 => PresetMargin,
            1 => (canvasHeight - elementHeight) / 2,
            _ => canvasHeight - PresetMargin - elementHeight,
        };

        return (x, y);
    }
}
