using LyricOverlay.Core.SystemStatus;

namespace LyricOverlay.App.Editor;

/// <summary>
/// What the inspector's HWiNFO 指标 editor needs from the app: whether the HWiNFO 数据源 toggle is on and the
/// readings HWiNFO currently publishes (<c>null</c> = unavailable). <see cref="Readings"/> must not open the
/// shared memory while the toggle is off.
/// </summary>
internal sealed record HwinfoBridge(Func<bool> Enabled, Func<IReadOnlyList<HwinfoReading>?> Readings);
