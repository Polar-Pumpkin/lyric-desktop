using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Config;

namespace LyricOverlay.App.Overlay.Renderers;

/// <summary>Track title and artists on two lines; order and artist scale configurable.</summary>
public sealed class TitleArtistRenderer : IElementRenderer
{
    private readonly StackPanel _stack = new();
    private readonly StrokedTextBlock _title = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StrokedTextBlock _artist = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _root;

    public TitleArtistRenderer()
    {
        _root = new Border { Background = System.Windows.Media.Brushes.Transparent, Child = _stack };
    }

    public FrameworkElement View => _root;

    public void Apply(Element element, RenderStyle style)
    {
        var props = element.Props as TitleArtistProps ?? new TitleArtistProps();
        style.ApplyText(_title, props, props.FontSize, style.Brush(props.Color));
        style.ApplyText(_artist, props, props.FontSize * Math.Clamp(props.ArtistScale, 0.2, 2), style.Brush(props.ArtistColor, props.Color));
        _stack.Width = element.Frame.Width > 0 ? element.Frame.Width : double.NaN;

        var first = props.Order == TitleOrder.ArtistFirst ? _artist : _title;
        if (_stack.Children.Count == 2 && ReferenceEquals(_stack.Children[0], first))
        {
            return;
        }

        _stack.Children.Clear();
        _stack.Children.Add(first);
        _stack.Children.Add(ReferenceEquals(first, _title) ? _artist : _title);
    }

    public bool HasContent(FrameContext frame) => !string.IsNullOrWhiteSpace(frame.Title);

    public void Tick(FrameContext frame)
    {
        if (_title.Text != frame.Title)
        {
            _title.Text = frame.Title;
        }

        if (_artist.Text != frame.Artists)
        {
            _artist.Text = frame.Artists;
        }
    }
}
