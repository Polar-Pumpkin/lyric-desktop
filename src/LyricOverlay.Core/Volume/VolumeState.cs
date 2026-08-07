namespace LyricOverlay.Core.Volume;

/// <summary>
/// A volume snapshot from the system's default output device. <see cref="Level"/> is the
/// endpoint's master volume as a 0..1 scalar; <see cref="IsMuted"/> is the endpoint mute state.
/// </summary>
/// <param name="Level">Master volume scalar in [0, 1].</param>
/// <param name="IsMuted">Whether the endpoint is muted; the level still holds the pre-mute value.</param>
public readonly record struct VolumeState(double Level, bool IsMuted);

/// <summary>
/// Raw source of the system output volume. The app layer provides the Windows CoreAudio
/// implementation; tests inject a fake. Null means no default output device is available
/// (or the read failed), and the element hides entirely until the device comes back.
/// </summary>
public interface IVolumeProvider
{
    /// <summary>Current system output volume, or null when no default output device is available.</summary>
    VolumeState? Read();
}
