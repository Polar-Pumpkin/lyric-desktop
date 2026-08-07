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
public sealed class TitleArtistVisual : OverlayVisual<TitleArtistConfig>
{
    private readonly StackPanel _contentStack;

    public TitleArtistVisual(TitleArtistConfig config, Canvas canvas, Action onLayoutChanged)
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
    public override bool PositionAnchorsToAlignment => true;

    public override bool HasContent => true;

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var brush = ParseColor(Config.FontColor);
        var family = BuildFontFamily(Config);
        var weight = BuildFontWeight(Config);
        var style = BuildFontStyle(Config);
        var alignment = Config.Alignment switch
        {
            ElementAlignment.Left => TextAlignment.Left,
            ElementAlignment.Right => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        TitleText.FontFamily = family;
        TitleText.FontWeight = weight;
        TitleText.FontStyle = style;
        TitleText.FontSize = Config.FontSize;
        TitleText.Foreground = brush;
        TitleText.TextAlignment = alignment;
        ArtistText.FontFamily = family;
        ArtistText.FontWeight = weight;
        ArtistText.FontStyle = style;
        ArtistText.FontSize = Config.FontSize * 0.7;
        ArtistText.Foreground = brush;
        ArtistText.TextAlignment = alignment;
        _contentStack.Width = Config.Width > 0 ? Config.Width : double.NaN;
        ApplyLineOrder();
    }

    /// <summary>Stacks the two lines in the configured order: title above artist, or artist above title.</summary>
    private void ApplyLineOrder()
    {
        if (_contentStack.Children.Count > 0
            && ReferenceEquals(_contentStack.Children[0],
                Config.Layout == TitleArtistLayout.ArtistFirst ? ArtistText : TitleText))
        {
            return;
        }

        _contentStack.Children.Remove(ArtistText);
        _contentStack.Children.Remove(TitleText);
        if (Config.Layout == TitleArtistLayout.ArtistFirst)
        {
            _contentStack.Children.Add(ArtistText);
            _contentStack.Children.Add(TitleText);
        }
        else
        {
            _contentStack.Children.Add(TitleText);
            _contentStack.Children.Add(ArtistText);
        }
    }
}
