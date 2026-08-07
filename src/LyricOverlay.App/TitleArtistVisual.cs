using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using LyricOverlay.Core.Configuration;

namespace LyricOverlay.App;

/// <summary>
/// Title + artist stacked text element. Both lines share the element's alignment, applied
/// within a text region whose width is Config.Width (0 means the region hugs the text).
/// </summary>
public sealed class TitleArtistVisual : OverlayVisual
{
    private readonly StackPanel _contentStack;

    public TitleArtistVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        TitleText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ArtistText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _contentStack = new StackPanel();
        _contentStack.Children.Add(TitleText);
        _contentStack.Children.Add(ArtistText);

        var content = new Border
        {
            Background = Brushes.Transparent,
            Child = _contentStack,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 6,
                ShadowDepth = 1,
                Opacity = 0.6,
            },
        };
        AttachContent(content);
    }

    public TextBlock TitleText { get; }

    public TextBlock ArtistText { get; }

    public override string DisplayName => $"标题+作者（{Config.Id}）";

    /// <summary>The title text width changes per track; keep the alignment anchor fixed instead of the top-left corner.</summary>
    protected override bool PositionAnchorsToAlignment => true;

    public override bool HasContent => true;

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var brush = ParseColor(Config.FontColor);
        var family = new FontFamily(Config.FontFamily);
        var alignment = Config.Alignment switch
        {
            "Left" => TextAlignment.Left,
            "Right" => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        TitleText.FontFamily = family;
        TitleText.FontSize = Config.FontSize;
        TitleText.Foreground = brush;
        TitleText.TextAlignment = alignment;
        ArtistText.FontFamily = family;
        ArtistText.FontSize = Config.FontSize * 0.7;
        ArtistText.Foreground = brush;
        ArtistText.TextAlignment = alignment;
        _contentStack.Width = Config.Width > 0 ? Config.Width : double.NaN;
    }
}
