namespace LyricOverlay.Core.Playback;

public interface IClock
{
    /// <summary>Monotonic milliseconds since an arbitrary epoch (e.g. <see cref="Environment.TickCount64"/>).</summary>
    long MonotonicMs { get; }
}

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();

    public long MonotonicMs => Environment.TickCount64;
}
