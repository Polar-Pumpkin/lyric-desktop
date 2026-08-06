using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using LyricOverlay.Core.Configuration;

namespace LyricOverlay.App;

/// <summary>Title + artist stacked text element.</summary>
public sealed class TitleArtistVisual : OverlayVisual
{
    public TitleArtistVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        TitleText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Left,
        };
        ArtistText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Left,
        };
        var contentStack = new StackPanel();
        contentStack.Children.Add(TitleText);
        contentStack.Children.Add(ArtistText);

        var content = new Border
        {
            Background = Brushes.Transparent,
            Child = contentStack,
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

    public override bool HasContent => true;

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var brush = ParseColor(Config.FontColor);
        var family = new FontFamily(Config.FontFamily);

        TitleText.FontFamily = family;
        TitleText.FontSize = Config.FontSize;
        TitleText.Foreground = brush;
        ArtistText.FontFamily = family;
        ArtistText.FontSize = Config.FontSize * 0.7;
        ArtistText.Foreground = brush;
    }
}
