using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace LyricOverlay.App.Overlay;

/// <summary>
/// A text block with an optional stroke outline: the text renders eight times at ±the
/// stroke thickness in the outline color behind the real fill, producing a crisp outline
/// around the glyphs while keeping the block's own foreground — gradient fills like the
/// karaoke sweep stay intact. The wrapper's size matches the text it holds, so it can
/// replace a <see cref="TextBlock"/> anywhere; layout properties (margin, visibility,
/// opacity, transforms, max width) apply to the whole group.
/// </summary>
public sealed class StrokedTextBlock : Grid
{
    private static readonly (double X, double Y)[] Offsets =
    {
        (0, -1), (0, 1), (-1, 0), (1, 0),
        (-1, -1), (-1, 1), (1, -1), (1, 1),
    };

    private readonly TextBlock _fill;
    private readonly TextBlock[] _outlines;
    private bool _outlineEnabled;
    private bool _hasInlineContent;

    public StrokedTextBlock()
    {
        _fill = new TextBlock();
        _outlines = new TextBlock[Offsets.Length];
        for (var i = 0; i < Offsets.Length; i++)
        {
            _outlines[i] = new TextBlock { Text = "" };
            Children.Add(_outlines[i]);
        }

        Children.Add(_fill);
    }

    public string Text
    {
        get => _fill.Text;
        set
        {
            _fill.Text = value;
            _hasInlineContent = false;
            SyncOutlineText();
        }
    }

    public TextWrapping TextWrapping
    {
        get => _fill.TextWrapping;
        set
        {
            _fill.TextWrapping = value;
            foreach (var copy in _outlines)
            {
                copy.TextWrapping = value;
            }
        }
    }

    public TextTrimming TextTrimming
    {
        get => _fill.TextTrimming;
        set
        {
            _fill.TextTrimming = value;
            foreach (var copy in _outlines)
            {
                copy.TextTrimming = value;
            }
        }
    }

    public FontFamily FontFamily
    {
        get => _fill.FontFamily;
        set
        {
            _fill.FontFamily = value;
            foreach (var copy in _outlines)
            {
                copy.FontFamily = value;
            }
        }
    }

    public double FontSize
    {
        get => _fill.FontSize;
        set
        {
            _fill.FontSize = value;
            foreach (var copy in _outlines)
            {
                copy.FontSize = value;
            }
        }
    }

    public FontWeight FontWeight
    {
        get => _fill.FontWeight;
        set
        {
            _fill.FontWeight = value;
            foreach (var copy in _outlines)
            {
                copy.FontWeight = value;
            }
        }
    }

    public FontStyle FontStyle
    {
        get => _fill.FontStyle;
        set
        {
            _fill.FontStyle = value;
            foreach (var copy in _outlines)
            {
                copy.FontStyle = value;
            }
        }
    }

    public TextAlignment TextAlignment
    {
        get => _fill.TextAlignment;
        set
        {
            _fill.TextAlignment = value;
            foreach (var copy in _outlines)
            {
                copy.TextAlignment = value;
            }
        }
    }

    /// <summary>The fill brush, applied only to the fill layer — never to the outline copies.</summary>
    public Brush Foreground
    {
        get => _fill.Foreground;
        set => _fill.Foreground = value;
    }

    /// <summary>Inline content, forwarded to the fill layer; rows built from inlines never get an outline.
    /// Note: <see cref="TextBlock.Inlines"/> holds the text itself once <see cref="Text"/> is set, so
    /// inline usage is tracked explicitly instead of by counting the collection.</summary>
    public InlineCollection Inlines
    {
        get
        {
            _hasInlineContent = true;
            return _fill.Inlines;
        }
    }

    /// <summary>Applies the outline state from the global settings; disabled clears the outline copies.</summary>
    public void ApplyOutline(bool enabled, Brush? outlineBrush, double thickness)
    {
        _outlineEnabled = enabled && thickness > 0 && !_hasInlineContent;
        for (var i = 0; i < _outlines.Length; i++)
        {
            var copy = _outlines[i];
            var offset = Offsets[i];
            if (_outlineEnabled)
            {
                copy.Foreground = outlineBrush ?? Brushes.Black;
                copy.Text = _fill.Text;
                copy.TextWrapping = _fill.TextWrapping;
                copy.TextTrimming = _fill.TextTrimming;
                copy.TextAlignment = _fill.TextAlignment;
                copy.Margin = new Thickness(offset.X * thickness, offset.Y * thickness, 0, 0);
            }
            else
            {
                copy.Foreground = Brushes.Transparent;
                copy.Text = "";
                copy.Margin = new Thickness(0);
            }
        }
    }

    /// <summary>Keeps the outline copies in sync when the fill text changes at runtime.</summary>
    private void SyncOutlineText()
    {
        if (!_outlineEnabled)
        {
            return;
        }

        foreach (var copy in _outlines)
        {
            copy.Text = _fill.Text;
        }
    }
}
