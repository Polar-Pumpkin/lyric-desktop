using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.Core.Presentation;

/// <summary>
/// Built-in sample content shown by overlay elements in edit mode when live content is
/// missing (no track, no lyrics, no output device), so every element stays visible,
/// selectable and configurable regardless of the player state. Pure data — the host owns
/// when to apply it.
/// </summary>
public static class SampleContent
{
    public const string Title = "示例歌曲标题";
    public const string Artists = "示例歌手A / 示例歌手B";

    /// <summary>Length of the fake track the sample lyrics and progress sweep through, in seconds.</summary>
    public const double DurationSeconds = 30;

    /// <summary>Sample system volume: 62%, unmuted.</summary>
    public static VolumeState Volume { get; } = new(0.62, false);

    /// <summary>
    /// A small timed document (with a few translations) the lyrics elements and the
    /// progress element sweep through in edit mode; built through the real LRC parser so
    /// the sample exercises the same path as live data.
    /// </summary>
    public static LyricsDocument Lyrics() => new()
    {
        Lines = LrcParser.Parse(LrcText, TranslationText),
    };

    private const string LrcText = """
        [00:00.50]这是第一行示例歌词
        [00:05.50]拖动元素可以调整位置
        [00:10.50]角柄缩放改变字号与宽度
        [00:15.50]方向键可以微调坐标
        [00:20.50]对齐参考线帮助精确排版
        [00:25.50]按 Esc 退出编辑模式
        """;

    private const string TranslationText = """
        [00:00.50]This is the first sample line
        [00:05.50]Drag elements to move them
        [00:10.50]Corner handles resize text and width
        [00:15.50]Arrow keys nudge positions
        [00:20.50]Snap guides keep layouts precise
        [00:25.50]Press Esc to leave edit mode
        """;
}
