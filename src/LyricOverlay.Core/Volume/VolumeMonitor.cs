using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Volume;

/// <summary>
/// Gated reader over an <see cref="IVolumeProvider"/>: re-reads the device volume at most
/// every <paramref name="gateMs"/> (default 200 ms, so the overlay reflects system slider
/// changes within about 200 ms), driven from the existing per-frame hook — no new thread,
/// no COM callbacks. A null provider result (no default output device) is kept as the current
/// state, so the element hides and reappears automatically as the device comes and goes.
/// </summary>
public sealed class VolumeMonitor
{
    public const long DefaultGateMs = 200;

    private readonly IVolumeProvider _provider;
    private readonly IClock _clock;
    private readonly long _gateMs;
    private long? _lastReadMs;

    public VolumeMonitor(IVolumeProvider provider, IClock clock, long gateMs = DefaultGateMs)
    {
        _provider = provider;
        _clock = clock;
        _gateMs = gateMs;
    }

    /// <summary>The last read volume state, or null when no default output device was available.</summary>
    public VolumeState? Current { get; private set; }

    /// <summary>
    /// Re-reads the provider when at least <c>gateMs</c> elapsed since the last read (the
    /// first call always reads), then returns the effective state. Call once per frame.
    /// </summary>
    public VolumeState? Update()
    {
        var now = _clock.MonotonicMs;
        if (_lastReadMs is null || now - _lastReadMs >= _gateMs)
        {
            _lastReadMs = now;
            Current = _provider.Read();
        }

        return Current;
    }

    /// <summary>Forces the next <see cref="Update"/> to re-read the device, e.g. right after the overlay changed the volume itself.</summary>
    public void Invalidate() => _lastReadMs = null;
}
