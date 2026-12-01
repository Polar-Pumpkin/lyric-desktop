using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Presentation;

/// <summary>Which audio inputs the visible layout needs. WASAPI capture runs only when one is true.</summary>
public readonly record struct RenderDemand(bool Spectrum, bool Features)
{
    /// <summary>
    /// Live (not editing, overlay shown) layouts need the spectrum when a visible spectrum element
    /// exists, and audio features when dynamics are on and a visible element follows them.
    /// Edit mode draws sample content, so it needs neither.
    /// </summary>
    public static RenderDemand For(LayoutScheme? layout, DynamicsConfig dynamics, bool editing, bool overlayVisible)
    {
        if (layout is null || editing || !overlayVisible)
        {
            return default;
        }

        var spectrum = false;
        var features = false;
        foreach (var element in layout.Elements)
        {
            if (!element.Visible)
            {
                continue;
            }

            spectrum |= element.Type == ElementType.Spectrum;
            features |= dynamics.Enabled && Dynamics.Engaged(element.Dynamics, dynamics);
        }

        return new RenderDemand(spectrum, features);
    }
}

/// <summary>Per-element dynamics resolution.</summary>
public static class Dynamics
{
    public static bool Engaged(ElementDynamics element, DynamicsConfig global)
        => global.Enabled && element.Mode != DynamicsMode.Off && Intensity(element, global) > 0;

    /// <summary>Global intensity, times the element's own for <see cref="DynamicsMode.Custom"/>; 0..2.</summary>
    public static double Intensity(ElementDynamics element, DynamicsConfig global)
    {
        if (!global.Enabled || element.Mode == DynamicsMode.Off)
        {
            return 0;
        }

        var intensity = Math.Clamp(global.Intensity, DynamicsConfig.MinIntensity, DynamicsConfig.MaxIntensity);
        if (element.Mode == DynamicsMode.Custom)
        {
            intensity *= Math.Clamp(element.Intensity, 0, DynamicsConfig.MaxIntensity);
        }

        return Math.Clamp(intensity, 0, DynamicsConfig.MaxIntensity);
    }
}

/// <summary>Lets work through at most once per interval (edit-mode content preview at ~30 Hz).</summary>
public sealed class FrameThrottle
{
    public const double EditModeIntervalMs = 1000.0 / 30;

    private readonly double _intervalMs;
    private double _last = double.NegativeInfinity;

    public FrameThrottle(double intervalMs = EditModeIntervalMs)
    {
        _intervalMs = intervalMs;
    }

    public bool TryAdvance(double nowMs)
    {
        // Allow a little early arrival so a 60 Hz clock lands on every second frame, not every third.
        if (nowMs - _last < _intervalMs - 2)
        {
            return false;
        }

        _last = nowMs;
        return true;
    }

    public void Reset() => _last = double.NegativeInfinity;
}
