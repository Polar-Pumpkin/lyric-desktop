using LyricOverlay.Core.Config;
using LyricOverlay.Core.Media;

namespace LyricOverlay.Core.Tests.V3;

public class MediaControlsTests
{
    // ---- 按钮可用性 (state × capability) ----

    [Theory]
    // kind, hasSession, canPlayPause, canPrevious, canNext, muted(null = no device as -1), expected
    [InlineData(MediaButtonKind.Previous, true, true, true, true, 0, true)]
    [InlineData(MediaButtonKind.Previous, true, true, false, true, 0, false)]
    [InlineData(MediaButtonKind.Previous, false, true, true, true, 0, false)]
    [InlineData(MediaButtonKind.PlayPause, true, true, false, false, 0, true)]
    [InlineData(MediaButtonKind.PlayPause, true, false, true, true, 0, false)]
    [InlineData(MediaButtonKind.PlayPause, false, true, true, true, 0, false)]
    [InlineData(MediaButtonKind.Next, true, false, false, true, 0, true)]
    [InlineData(MediaButtonKind.Next, true, true, true, false, 0, false)]
    [InlineData(MediaButtonKind.Next, false, true, true, true, 0, false)]
    [InlineData(MediaButtonKind.Mute, false, false, false, false, 0, true)]
    [InlineData(MediaButtonKind.Mute, false, false, false, false, 1, true)]
    [InlineData(MediaButtonKind.Mute, true, true, true, true, -1, false)]
    public void IsAvailable_CombinesSessionAndCapability(
        MediaButtonKind kind, bool hasSession, bool canPlayPause, bool canPrevious, bool canNext, int muted, bool expected)
    {
        var state = new MediaSessionState(hasSession, false, canPlayPause, canPrevious, canNext);
        bool? mute = muted < 0 ? null : muted == 1;

        Assert.Equal(expected, MediaButtons.IsAvailable(kind, state, mute));
    }

    [Fact]
    public void IsAvailable_NoSessionDisablesTransportButtons()
    {
        foreach (var kind in new[] { MediaButtonKind.Previous, MediaButtonKind.PlayPause, MediaButtonKind.Next })
        {
            Assert.False(MediaButtons.IsAvailable(kind, MediaSessionState.None, false));
        }

        Assert.False(MediaButtons.IsAvailable((MediaButtonKind)99, new MediaSessionState(true, true, true, true, true), false));
    }

    [Fact]
    public void Glyph_FollowsPlayingAndMuteState()
    {
        Assert.NotEqual(MediaButtons.Glyph(MediaButtonKind.PlayPause, true, false), MediaButtons.Glyph(MediaButtonKind.PlayPause, false, false));
        Assert.NotEqual(MediaButtons.Glyph(MediaButtonKind.Mute, false, true), MediaButtons.Glyph(MediaButtonKind.Mute, false, false));
        Assert.Equal(MediaButtons.Glyph(MediaButtonKind.Next, true, true), MediaButtons.Glyph(MediaButtonKind.Next, false, false));
        foreach (var kind in Enum.GetValues<MediaButtonKind>())
        {
            Assert.False(string.IsNullOrEmpty(MediaButtons.Glyph(kind, false, false)));
        }
    }

    // ---- 按钮布局 (horizontal / vertical hit rects) ----

    [Fact]
    public void Layout_Horizontal_PlacesButtonsLeftToRight()
    {
        var rects = MediaButtonLayout.Arrange(3, MediaOrientation.Horizontal, 36, 12);

        Assert.Equal([new(0, 0, 36), new(48, 0, 36), new(96, 0, 36)], rects);
        Assert.Equal((132d, 36d), MediaButtonLayout.Extent(3, MediaOrientation.Horizontal, 36, 12));
    }

    [Fact]
    public void Layout_Vertical_PlacesButtonsTopToBottom()
    {
        var rects = MediaButtonLayout.Arrange(2, MediaOrientation.Vertical, 20, 5);

        Assert.Equal([new(0, 0, 20), new(0, 25, 20)], rects);
        Assert.Equal((20d, 45d), MediaButtonLayout.Extent(2, MediaOrientation.Vertical, 20, 5));
    }

    [Fact]
    public void Layout_ClampsNegativeAndEmpty()
    {
        Assert.Empty(MediaButtonLayout.Arrange(0, MediaOrientation.Horizontal, 36, 12));
        Assert.Empty(MediaButtonLayout.Arrange(-2, MediaOrientation.Horizontal, 36, 12));
        Assert.Equal((0d, 0d), MediaButtonLayout.Extent(0, MediaOrientation.Vertical, 36, 12));
        Assert.Equal([new(0, 0, 10), new(10, 0, 10)], MediaButtonLayout.Arrange(2, MediaOrientation.Horizontal, 10, -4));
    }

    [Theory]
    [InlineData(MediaOrientation.Horizontal, 0, 0, 0)]
    [InlineData(MediaOrientation.Horizontal, 35.9, 35.9, 0)]
    [InlineData(MediaOrientation.Horizontal, 40, 10, -1)] // gap
    [InlineData(MediaOrientation.Horizontal, 48, 10, 1)]
    [InlineData(MediaOrientation.Horizontal, 131, 1, 2)]
    [InlineData(MediaOrientation.Horizontal, 132, 1, -1)] // right edge exclusive
    [InlineData(MediaOrientation.Horizontal, 10, 36, -1)] // bottom edge exclusive
    [InlineData(MediaOrientation.Vertical, 10, 50, 1)]
    [InlineData(MediaOrientation.Vertical, 10, 40, -1)]
    [InlineData(MediaOrientation.Vertical, 50, 10, -1)]
    public void Layout_Hit_FindsButtonOrNothing(MediaOrientation orientation, double x, double y, int expected)
    {
        var rects = MediaButtonLayout.Arrange(3, orientation, 36, 12);

        Assert.Equal(expected, MediaButtonLayout.Hit(rects, x, y));
    }

    [Fact]
    public void Layout_ZeroSizeHitsNothing()
    {
        var rects = MediaButtonLayout.Arrange(2, MediaOrientation.Horizontal, 0, 0);

        Assert.Equal(-1, MediaButtonLayout.Hit(rects, 0, 0));
    }

    // ---- 工厂默认值 ----

    [Fact]
    public void Factory_CreatesDefaultInstance()
    {
        Assert.Contains(ElementType.MediaControls, ElementCatalog.All);
        Assert.False(ElementCatalog.AutoHeight(ElementType.MediaControls)); // height settable so vertical alignment works

        var element = ElementCatalog.Create(ElementType.MediaControls, []);
        var props = Assert.IsType<MediaControlsProps>(element.Props);

        Assert.Equal([MediaButtonKind.Previous, MediaButtonKind.PlayPause, MediaButtonKind.Next], props.Buttons);
        Assert.Equal(MediaOrientation.Horizontal, props.Orientation);
        Assert.Equal(36, props.ButtonSize);
        Assert.Equal(12, props.Spacing);
        Assert.Equal("@text", props.Color);
        Assert.Equal("@accent", props.HoverColor);
        Assert.Equal(HorizontalAlign.Center, props.HorizontalAlign);
        Assert.Equal(VerticalAlign.Center, props.VerticalAlign);
        Assert.Equal(0, element.Frame.Height); // 0 = size to content
        Assert.Equal(Anchor.Bottom, element.Frame.Anchor);
        Assert.Equal(132, element.Frame.Width);
    }

    [Fact]
    public void Factory_DefaultsAreIndependentLists()
    {
        var a = (MediaControlsProps)ElementCatalog.CreateProps(ElementType.MediaControls);
        var b = (MediaControlsProps)ElementCatalog.CreateProps(ElementType.MediaControls);
        a.Buttons.Add(MediaButtonKind.Mute);

        Assert.Equal(3, b.Buttons.Count);
    }

    // ---- 配置往返 ----

    [Fact]
    public void Config_RoundTrips()
    {
        var config = DefaultConfig.Create();
        var element = ElementCatalog.Create(ElementType.MediaControls, config.Layouts[0].Elements.Select(e => e.Id));
        var props = (MediaControlsProps)element.Props;
        props.Buttons = [MediaButtonKind.Mute, MediaButtonKind.Next, MediaButtonKind.PlayPause];
        props.Orientation = MediaOrientation.Vertical;
        props.ButtonSize = 28;
        props.Spacing = 4;
        props.HoverColor = "#FFAA0000";
        props.HorizontalAlign = HorizontalAlign.Right;
        props.VerticalAlign = VerticalAlign.Bottom;
        element.Frame.Height = 120;
        config.Layouts[0].Elements.Add(element);

        var json = ConfigSerializer.Serialize(config);
        var back = ConfigSerializer.Deserialize(json);

        Assert.Equal(json, ConfigSerializer.Serialize(back));
        Assert.Contains("\"Mute\"", json);
        var backProps = Assert.IsType<MediaControlsProps>(back.Layouts[0].Elements.Single(e => e.Id == element.Id).Props);
        Assert.Equal([MediaButtonKind.Mute, MediaButtonKind.Next, MediaButtonKind.PlayPause], backProps.Buttons);
        Assert.Equal(MediaOrientation.Vertical, backProps.Orientation);
        Assert.Equal(28, backProps.ButtonSize);
        Assert.Equal(4, backProps.Spacing);
        Assert.Equal("#FFAA0000", backProps.HoverColor);
        Assert.Equal(HorizontalAlign.Right, backProps.HorizontalAlign);
        Assert.Equal(VerticalAlign.Bottom, backProps.VerticalAlign);
        Assert.Equal(120, back.Layouts[0].Elements.Single(e => e.Id == element.Id).Frame.Height);
    }

    [Fact]
    public void Config_EmptyButtonListRoundTrips()
    {
        var element = ElementCatalog.Create(ElementType.MediaControls, []);
        ((MediaControlsProps)element.Props).Buttons = [];

        var back = ConfigSerializer.CloneElement(element);

        Assert.Empty(((MediaControlsProps)back.Props).Buttons);
    }

    [Fact]
    public void UnknownButtonKinds_AreDroppedOnLoad()
    {
        const string json = """
        { "Version": 3, "Layouts": [ { "Id": "a", "Elements": [
            { "Id": "m", "Type": "MediaControls",
              "Props": { "Buttons": [ "next", "Shuffle", 7, "42", { "x": 1 }, null, "Mute" ], "Orientation": "Diagonal", "HorizontalAlign": "Justify", "VerticalAlign": "Middle" } } ] } ] }
        """;

        var config = ConfigSerializer.Deserialize(json);
        ConfigNormalizer.Normalize(config);

        var props = Assert.IsType<MediaControlsProps>(config.Layouts.SelectMany(l => l.Elements).Single(e => e.Id == "m").Props);
        Assert.Equal([MediaButtonKind.Next, MediaButtonKind.Mute], props.Buttons);
        Assert.Equal(HorizontalAlign.Center, props.HorizontalAlign);
        Assert.Equal(VerticalAlign.Center, props.VerticalAlign);
        Assert.Equal(MediaOrientation.Horizontal, props.Orientation);
    }

    [Fact]
    public void NonArrayButtons_FallBackToDefaults()
    {
        const string json = """
        { "Version": 3, "Layouts": [ { "Id": "a", "Elements": [
            { "Id": "m", "Type": "MediaControls", "Props": { "Buttons": "Next" } },
            { "Id": "n", "Type": "MediaControls", "Props": { "Buttons": null } } ] } ] }
        """;

        var config = ConfigSerializer.Deserialize(json);
        ConfigNormalizer.Normalize(config);

        var elements = config.Layouts.SelectMany(l => l.Elements).ToList();
        MediaButtonKind[] defaults = [MediaButtonKind.Previous, MediaButtonKind.PlayPause, MediaButtonKind.Next];
        Assert.Equal(defaults, ((MediaControlsProps)elements.Single(e => e.Id == "m").Props).Buttons);
        Assert.Equal(defaults, ((MediaControlsProps)elements.Single(e => e.Id == "n").Props).Buttons);
    }

    [Fact]
    public void Normalizer_DropsUndefinedKindsKeepingOrder()
    {
        var element = ElementCatalog.Create(ElementType.MediaControls, []);
        ((MediaControlsProps)element.Props).Buttons = [MediaButtonKind.Next, (MediaButtonKind)42, MediaButtonKind.Previous];

        ConfigNormalizer.NormalizeElement(element);

        Assert.Equal([MediaButtonKind.Next, MediaButtonKind.Previous], ((MediaControlsProps)element.Props).Buttons);
    }
}
