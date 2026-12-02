namespace LyricOverlay.Core.Visibility;

/// <summary>
/// Render-side interpolation towards a <see cref="VisibilityDecision"/>: every opacity moves linearly,
/// a full 0↔1 change taking <see cref="FadeSeconds"/>.
/// </summary>
public sealed class VisibilityFader
{
    public const double FadeSeconds = 0.25;

    private double[] _elements = Array.Empty<double>();

    public double Global { get; private set; } = 1;

    public IReadOnlyList<double> Elements => _elements;

    /// <summary>True while any value still differs from the last target.</summary>
    public bool Animating { get; private set; }

    /// <summary>Advances by <paramref name="deltaSeconds"/>. A changed element count resets per-element values to 1.</summary>
    public void Step(VisibilityDecision target, double deltaSeconds)
    {
        var count = target.PerElementOpacity.Count;
        if (_elements.Length != count)
        {
            _elements = new double[count];
            Array.Fill(_elements, 1.0);
        }

        var step = deltaSeconds <= 0 ? 0 : deltaSeconds / FadeSeconds;
        Global = Toward(Global, target.GlobalOpacity, step);
        var animating = Global != Math.Clamp(target.GlobalOpacity, 0, 1);
        for (var i = 0; i < count; i++)
        {
            var goal = Math.Clamp(target.PerElementOpacity[i], 0, 1);
            _elements[i] = Toward(_elements[i], goal, step);
            animating |= _elements[i] != goal;
        }

        Animating = animating;
    }

    /// <summary>Jumps straight to fully shown (entering edit mode, or showing the overlay again).</summary>
    public void Reset()
    {
        Global = 1;
        Array.Fill(_elements, 1.0);
        Animating = false;
    }

    public static double Toward(double current, double target, double step)
    {
        target = Math.Clamp(target, 0, 1);
        return current < target ? Math.Min(target, current + step) : Math.Max(target, current - step);
    }
}

/// <summary>Measures how long playback has been paused, from per-frame play-state samples.</summary>
public sealed class PauseTimer
{
    private long? _pausedSinceMs;

    /// <summary>Seconds paused as of <paramref name="nowMs"/>; 0 while playing.</summary>
    public double Sample(bool playing, long nowMs)
    {
        if (playing)
        {
            _pausedSinceMs = null;
            return 0;
        }

        _pausedSinceMs ??= nowMs;
        return (nowMs - _pausedSinceMs.Value) / 1000.0;
    }
}
