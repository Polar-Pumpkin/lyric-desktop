namespace LyricOverlay.Core;

/// <summary>Tiny shared math helpers for pure config logic.</summary>
internal static class MathUtils
{
    public static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);
}
