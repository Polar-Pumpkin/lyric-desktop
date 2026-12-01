using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;

namespace LyricOverlay.Core.Presentation;

/// <summary>
/// Bar rectangles for a spectrum element. A mirrored bar is one rectangle centered on the
/// mirror axis (both halves share the band value), so it has no seam and can be rounded at
/// both tips like any other bar.
/// </summary>
public static class SpectrumGeometry
{
    /// <summary>Fills <paramref name="bars"/> (length ≥ bands.Length) and returns how many were written.</summary>
    public static int Layout(
        ReadOnlySpan<float> bands, double width, double height, SpectrumProps props, double floor, Span<LayoutRect> bars)
    {
        var count = bands.Length;
        if (count == 0 || width <= 0 || height <= 0)
        {
            return 0;
        }

        var gap = Math.Max(0, props.Gap);
        var vertical = props.Growth is SpectrumGrowth.Up or SpectrumGrowth.Down;
        var cross = vertical ? width : height;
        var along = vertical ? height : width;
        var cell = Math.Max(0, (cross - (count - 1) * gap) / count);
        var reach = props.Mirror ? along / 2 : along;
        floor = Math.Clamp(floor, 0, reach);
        var maxGrow = Math.Max(0, reach - floor);

        for (var i = 0; i < count; i++)
        {
            var length = floor + Math.Clamp(bands[i], 0f, 1f) * maxGrow;
            var offset = i * (cell + gap);
            double start;
            if (props.Mirror)
            {
                start = along / 2 - length;
                length *= 2;
            }
            else
            {
                start = props.Growth is SpectrumGrowth.Up or SpectrumGrowth.Left ? along - length : 0;
            }

            bars[i] = vertical
                ? new LayoutRect(offset, start, cell, length)
                : new LayoutRect(start, offset, length, cell);
        }

        return count;
    }

    /// <summary>Smallest frame width that still fits one DIP per bar plus gaps.</summary>
    public static double MinCrossLength(SpectrumProps props)
        => props.BarCount + Math.Max(0, props.BarCount - 1) * Math.Max(0, props.Gap);

    /// <summary>Linear blend between two ARGB colors by <paramref name="t"/> (0..1); alpha comes from <paramref name="from"/>.</summary>
    public static uint Blend(uint from, uint to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte Ch(int shift) => (byte)Math.Round(((from >> shift) & 0xFF) + ((((to >> shift) & 0xFF) - (double)((from >> shift) & 0xFF)) * t));
        return (from & 0xFF000000) | ((uint)Ch(16) << 16) | ((uint)Ch(8) << 8) | Ch(0);
    }
}
