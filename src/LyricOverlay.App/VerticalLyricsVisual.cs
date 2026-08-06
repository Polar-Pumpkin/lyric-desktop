using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.App;

/// <summary>
/// Apple Music style multi-line lyrics element: the current line is centered, scaled up
/// (default 1.15x) and highlighted; other lines are dimmed. A translation renders below the
/// current line when available. Scrolling is frame-driven (see <see cref="UpdateFrame"/>) and
/// follows the extrapolated playback position, so it is smooth and stops on pause. The current
/// line's scale and highlight ease in gradually when the active line changes.
/// </summary>
public sealed class VerticalLyricsVisual : OverlayVisual
{
    private const double ViewportHeight = 560;
    private const int SlotsBeforeAndAfter = 8;
    private const double InactiveOpacity = 0.35;
    private const double TranslationFontScale = 0.55;
    private const double EaseStepPerFrame = 0.25;
    private const double EaseSettleEpsilon = 0.001;

    private readonly Canvas _stack;
    private readonly TranslateTransform _stackTransform;
    private readonly Slot[] _slots;
    private readonly double[] _slotTops;
    private readonly double[] _slotHeights;
    private readonly double[] _easedScale;
    private readonly double[] _easedOpacity;

    private LyricsDocument? _document;
    private int _currentIndex = -1;
    private int _windowStart;
    private double _totalHeight;

    public VerticalLyricsVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        var slotCount = SlotsBeforeAndAfter * 2 + 1;
        _slots = new Slot[slotCount];
        _slotTops = new double[slotCount];
        _slotHeights = new double[slotCount];
        _easedScale = new double[slotCount];
        _easedOpacity = new double[slotCount];

        _stackTransform = new TranslateTransform();
        _stack = new Canvas { RenderTransform = _stackTransform };
        for (var i = 0; i < slotCount; i++)
        {
            var slot = CreateSlot();
            _slots[i] = slot;
            _stack.Children.Add(slot.Panel);
            _easedScale[i] = 1.0;
            _easedOpacity[i] = InactiveOpacity;
        }

        var viewport = new Border
        {
            Background = Brushes.Transparent,
            ClipToBounds = true,
            Child = _stack,
        };
        AttachContent(viewport);
        Viewport = viewport;
    }

    private Border Viewport { get; }

    public override string DisplayName => $"多行歌词（{Config.Id}）";

    public override bool HasContent => _document is not null;

    /// <summary>Sets the lyrics to display; null hides the element.</summary>
    public void SetDocument(LyricsDocument? document)
    {
        _document = document;
        _currentIndex = -1;
        if (document is not null)
        {
            ApplyConfig();
        }
    }

    /// <summary>Frame hook: eases the highlight transition and repositions the stack so the current line stays centered.</summary>
    public void UpdateFrame(double positionSeconds)
    {
        var document = _document;
        if (document is null || document.Lines.Count == 0 || Root.Visibility != Visibility.Visible)
        {
            return;
        }

        var (index, fraction) = Locate(positionSeconds, document.Lines);
        if (index != _currentIndex)
        {
            _currentIndex = index;
            _windowStart = Math.Max(0, index - SlotsBeforeAndAfter);
            ApplyTargets();
        }

        var animating = EaseTowardTargets();
        if (animating)
        {
            Relayout();
        }

        var slotIndex = index - _windowStart;
        var lineCenter = _slotTops[slotIndex] + _slotHeights[slotIndex] / 2;
        var nextCenter = index + 1 < document.Lines.Count
            ? _slotTops[slotIndex + 1] + _slotHeights[slotIndex + 1] / 2
            : lineCenter;
        var center = lineCenter + (nextCenter - lineCenter) * fraction;

        var offset = _totalHeight <= ViewportHeight
            ? (ViewportHeight - _totalHeight) / 2
            : Clamp(center - ViewportHeight / 2, 0, _totalHeight - ViewportHeight);
        _stackTransform.Y = -offset;
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        Viewport.Width = Math.Max(Config.MaxWidth, 200);
        Viewport.Height = ViewportHeight;
        foreach (var slot in _slots)
        {
            slot.Panel.Width = Viewport.Width;
        }

        if (_document is not null && _currentIndex >= 0)
        {
            ApplyTargets();
            Relayout();
        }
    }

    /// <summary>
    /// Writes the target text, fonts, scales and opacities for the current window of lines.
    /// Animated values (scale, opacity) are only recorded here and eased in per frame.
    /// </summary>
    private void ApplyTargets()
    {
        var document = _document!;
        var lines = document.Lines;
        var windowEnd = Math.Min(lines.Count - 1, _currentIndex + SlotsBeforeAndAfter);

        var fontFamily = new FontFamily(Config.FontFamily);
        var brush = ParseColor(Config.FontColor);
        var alignment = Config.Alignment switch
        {
            "Left" => TextAlignment.Left,
            "Right" => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        for (var slotIndex = 0; slotIndex < _slots.Length; slotIndex++)
        {
            var lineIndex = _windowStart + slotIndex;
            var slot = _slots[slotIndex];
            if (lineIndex > windowEnd)
            {
                slot.Panel.Visibility = Visibility.Collapsed;
                continue;
            }

            var line = lines[lineIndex];
            var isCurrent = lineIndex == _currentIndex;

            slot.MainText.FontFamily = fontFamily;
            slot.MainText.Foreground = brush;
            slot.MainText.TextAlignment = alignment;
            slot.MainText.Text = line.Text;

            var targetScale = isCurrent ? Config.CurrentLineScale : 1.0;
            var targetOpacity = isCurrent ? 1.0 : InactiveOpacity;
            slot.TargetScale = targetScale;
            slot.TargetOpacity = targetOpacity;

            var hasTranslation = isCurrent && Config.ShowTranslation && line.Translation is not null;
            slot.TranslationText.FontFamily = fontFamily;
            slot.TranslationText.Foreground = brush;
            slot.TranslationText.TextAlignment = alignment;
            slot.TranslationText.Visibility = hasTranslation ? Visibility.Visible : Visibility.Collapsed;
            if (hasTranslation)
            {
                slot.TranslationText.FontSize = Config.FontSize * TranslationFontScale;
                slot.TranslationText.Text = line.Translation;
                slot.TranslationText.Opacity = 0.75;
            }

            slot.Panel.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Moves each slot's animated values toward its targets; true while anything still moves.</summary>
    private bool EaseTowardTargets()
    {
        var animating = false;
        for (var i = 0; i < _slots.Length; i++)
        {
            var targetScale = _slots[i].TargetScale;
            var targetOpacity = _slots[i].TargetOpacity;
            _easedScale[i] += (targetScale - _easedScale[i]) * EaseStepPerFrame;
            _easedOpacity[i] += (targetOpacity - _easedOpacity[i]) * EaseStepPerFrame;
            if (Math.Abs(targetScale - _easedScale[i]) > EaseSettleEpsilon
                || Math.Abs(targetOpacity - _easedOpacity[i]) > EaseSettleEpsilon)
            {
                animating = true;
            }
        }

        return animating;
    }

    /// <summary>Applies the eased sizes/opacities, measures every visible slot, and records its position.</summary>
    private void Relayout()
    {
        double cursor = 0;
        _totalHeight = 0;
        Array.Clear(_slotTops);
        Array.Clear(_slotHeights);

        for (var slotIndex = 0; slotIndex < _slots.Length; slotIndex++)
        {
            var slot = _slots[slotIndex];
            if (slot.Panel.Visibility != Visibility.Visible)
            {
                continue;
            }

            slot.MainText.FontSize = Config.FontSize * _easedScale[slotIndex];
            slot.MainText.Opacity = _easedOpacity[slotIndex];

            slot.Panel.Measure(new Size(Viewport.Width, double.PositiveInfinity));
            _slotTops[slotIndex] = cursor;
            _slotHeights[slotIndex] = slot.Panel.DesiredSize.Height;
            Canvas.SetLeft(slot.Panel, 0);
            Canvas.SetTop(slot.Panel, cursor);
            cursor += _slotHeights[slotIndex] + Config.LineSpacing;
        }

        _totalHeight = cursor > 0 ? cursor - Config.LineSpacing : 0;
    }

    private static (int Index, double Fraction) Locate(double positionSeconds, IReadOnlyList<LyricLine> lines)
    {
        if (positionSeconds <= lines[0].TimeSeconds)
        {
            return (0, 0);
        }

        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].TimeSeconds <= positionSeconds)
            {
                if (i >= lines.Count - 1)
                {
                    return (i, 1);
                }

                var duration = lines[i + 1].TimeSeconds - lines[i].TimeSeconds;
                var fraction = duration > 0
                    ? (positionSeconds - lines[i].TimeSeconds) / duration
                    : 1.0;
                return (i, Clamp(fraction, 0, 1));
            }
        }

        return (0, 0);
    }

    private Slot CreateSlot()
    {
        var mainText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
        };
        var translationText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
        };
        var panel = new StackPanel();
        panel.Children.Add(mainText);
        panel.Children.Add(translationText);
        return new Slot(panel, mainText, translationText);
    }

    private sealed class Slot
    {
        public Slot(StackPanel panel, TextBlock mainText, TextBlock translationText)
        {
            Panel = panel;
            MainText = mainText;
            TranslationText = translationText;
        }

        public StackPanel Panel { get; }
        public TextBlock MainText { get; }
        public TextBlock TranslationText { get; }
        public double TargetScale { get; set; } = 1.0;
        public double TargetOpacity { get; set; } = InactiveOpacity;
    }
}
