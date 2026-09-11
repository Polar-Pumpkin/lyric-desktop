namespace LyricOverlay.Core.Configuration;

/// <summary>Edge or center line the batch align commands line the selection up to.</summary>
public enum AlignMode
{
    Left,
    CenterHorizontal,
    Right,
    Top,
    Middle,
    Bottom,
}

/// <summary>A movement-only rectangle of one element in canvas coordinates.</summary>
public readonly record struct ElementBounds(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
    public double CenterX => Left + Width / 2;
    public double CenterY => Top + Height / 2;
}

/// <summary>
/// Pure math behind the multi-select batch commands: align lines every element up to the
/// selection's union bounding box; distribute evens the gaps between neighboring element
/// centers along one axis, keeping the two extremes fixed. Both return the new top-left
/// per input element, in input order; the host writes them back per element.
/// </summary>
public static class BatchLayout
{
    /// <summary>
    /// Align targets for every element. The union box of all elements provides the target
    /// line: leftmost edge for <see cref="AlignMode.Left"/>, horizontal midline for
    /// <see cref="AlignMode.Middle"/>, and so on. Fewer than two elements change nothing.
    /// </summary>
    public static (double Left, double Top)[] Align(IReadOnlyList<ElementBounds> bounds, AlignMode mode)
    {
        var result = new (double Left, double Top)[bounds.Count];
        if (bounds.Count < 2)
        {
            for (var i = 0; i < bounds.Count; i++)
            {
                result[i] = (bounds[i].Left, bounds[i].Top);
            }

            return result;
        }

        var left = bounds.Min(b => b.Left);
        var right = bounds.Max(b => b.Right);
        var top = bounds.Min(b => b.Top);
        var bottom = bounds.Max(b => b.Bottom);

        for (var i = 0; i < bounds.Count; i++)
        {
            var b = bounds[i];
            result[i] = mode switch
            {
                AlignMode.Left => (left, b.Top),
                AlignMode.CenterHorizontal => ((left + right) / 2 - b.Width / 2, b.Top),
                AlignMode.Right => (right - b.Width, b.Top),
                AlignMode.Top => (b.Left, top),
                AlignMode.Middle => (b.Left, (top + bottom) / 2 - b.Height / 2),
                AlignMode.Bottom => (b.Left, bottom - b.Height),
                _ => (b.Left, b.Top),
            };
        }

        return result;
    }

    /// <summary>
    /// Distribute targets along one axis: elements sorted by center keep the extremes in
    /// place and the in-between ones take evenly spaced centers. Needs at least three
    /// elements to mean anything; fewer return their inputs unchanged.
    /// </summary>
    public static (double Left, double Top)[] Distribute(IReadOnlyList<ElementBounds> bounds, bool horizontal)
    {
        var result = new (double Left, double Top)[bounds.Count];
        for (var i = 0; i < bounds.Count; i++)
        {
            result[i] = (bounds[i].Left, bounds[i].Top);
        }

        if (bounds.Count < 3)
        {
            return result;
        }

        var order = Enumerable.Range(0, bounds.Count)
            .OrderBy(i => horizontal ? bounds[i].CenterX : bounds[i].CenterY)
            .ToArray();
        var first = bounds[order[0]];
        var last = bounds[order[^1]];
        var (firstCenter, lastCenter) = horizontal ? (first.CenterX, last.CenterX) : (first.CenterY, last.CenterY);
        var step = (lastCenter - firstCenter) / (order.Length - 1);

        for (var slot = 1; slot < order.Length - 1; slot++)
        {
            var index = order[slot];
            var b = bounds[index];
            var center = firstCenter + step * slot;
            result[index] = horizontal ? (center - b.Width / 2, b.Top) : (b.Left, center - b.Height / 2);
        }

        return result;
    }
}
