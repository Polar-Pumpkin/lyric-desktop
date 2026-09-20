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
/// follows the extrapolated playback position, so it is smooth and stops on pause.
/// The highlight transition is also frame-driven: each slot's scale and opacity ease toward
/// their targets, applied as a render transform and opacity so the text layout never reflows
/// while animating. Slot heights are reserved at the current-line scale, so positions and the
/// scroll offset stay stable during the transition — no re-measure, no flicker.
/// </summary>
public sealed class VerticalLyricsVisual : LyricsVisualBase<VerticalLyricsConfig>
{
    private const int SlotsBeforeAndAfter = 8;
    private const double InactiveOpacity = 0.35;
    private const double EaseStepPerFrame = 0.25;
    private const double EaseSettleEpsilon = 0.001;

    /// <summary>Scroll-offset change below this counts as the same picture (sub-pixel).</summary>
    private const double ScrollOffsetEpsilon = 0.25;

    /// <summary>Transform center change below this counts as the same anchor (sub-pixel).</summary>
    private const double ScaleCenterEpsilon = 0.5;

    private readonly Canvas _stack;
    private readonly TranslateTransform _stackTransform;
    private readonly Slot[] _slots;
    private readonly double[] _slotTops;
    private readonly double[] _slotHeights;
    private readonly double[] _easedScale;
    private readonly double[] _easedOpacity;
    private readonly double[] _easedTranslationOpacity;
    private readonly int[] _slotLineIndex;

    private int _currentIndex = -1;
    private int _windowStart;
    private double _totalHeight;

    public VerticalLyricsVisual(VerticalLyricsConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        var slotCount = SlotsBeforeAndAfter * 2 + 1;
        _slots = new Slot[slotCount];
        _slotTops = new double[slotCount];
        _slotHeights = new double[slotCount];
        _easedScale = new double[slotCount];
        _easedOpacity = new double[slotCount];
        _easedTranslationOpacity = new double[slotCount];
        _slotLineIndex = new int[slotCount];
        Array.Fill(_slotLineIndex, -1);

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

    /// <summary>Visible height of the lyrics viewport, in DIPs (configurable via Config.Height).</summary>
    private double ViewportHeight => Config.Height > 0 ? Config.Height : VerticalLyricsConfig.DefaultViewportHeight;

    public override string DisplayName => DisplayNameOf("多行歌词", Config);

    protected override void OnDocumentChanged()
    {
        _currentIndex = -1;
        if (Document is not null)
        {
            ApplyConfig();
        }
    }

    protected override void RefreshTranslations()
    {
        if (Document is not null && _currentIndex >= 0)
        {
            ApplyTargets();
            Relayout();
            ApplyVisuals();
        }
    }

    /// <summary>Frame hook: eases the highlight transition and repositions the stack so the current line stays centered.</summary>
    public void UpdateFrame(double positionSeconds)
    {
        var document = Document;
        if (document is null || document.Lines.Count == 0 || Root.Visibility != Visibility.Visible)
        {
            return;
        }

        var (index, fraction) = LyricLineLocator.Locate(positionSeconds, document.Lines);
        if (index != _currentIndex)
        {
            _currentIndex = index;
            _windowStart = Math.Max(0, index - SlotsBeforeAndAfter);
            ApplyTargets();
            Relayout();
        }

        EaseTowardTargets();
        ApplyVisuals();

        var slotIndex = index - _windowStart;
        var lineCenter = _slotTops[slotIndex] + _slotHeights[slotIndex] / 2;
        var nextCenter = index + 1 < document.Lines.Count
            ? _slotTops[slotIndex + 1] + _slotHeights[slotIndex + 1] / 2
            : lineCenter;
        var center = lineCenter + (nextCenter - lineCenter) * fraction;

        var offset = _totalHeight <= ViewportHeight
            ? (ViewportHeight - _totalHeight) / 2
            : Clamp(center - ViewportHeight / 2, 0, _totalHeight - ViewportHeight);
        // Sub-pixel gate: a slow intra-line fraction would otherwise nudge the offset every
        // frame, dirtying the whole stack for moves no one can see.
        if (Math.Abs(_stackTransform.Y - -offset) >= ScrollOffsetEpsilon)
        {
            _stackTransform.Y = -offset;
        }
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        Viewport.Width = Math.Max(Config.MaxWidth, 200);
        Viewport.Height = ViewportHeight;
        foreach (var slot in _slots)
        {
            slot.Panel.Width = Viewport.Width;
            ApplyTextOutline(slot.MainText);
            ApplyTextOutline(slot.TranslationText);
        }

        if (Document is not null && _currentIndex >= 0)
        {
            ApplyTargets();
            Relayout();
            ApplyVisuals();
        }
    }

    /// <summary>
    /// Writes the target text, fonts and highlight targets for the current window of lines.
    /// When a slot's line changes, its eased values snap to the new targets so a slot that
    /// jumps between windows never flashes a stale highlight. The translation visibility is
    /// decided by the line's own properties (not its current-ness) so slot heights stay
    /// stable; its opacity eases separately per frame.
    /// </summary>
    private void ApplyTargets()
    {
        var document = Document!;
        var lines = document.Lines;
        var windowEnd = Math.Min(lines.Count - 1, _currentIndex + SlotsBeforeAndAfter);

        var fontFamily = BuildFontFamily(Config);
        var fontWeight = BuildFontWeight(Config);
        var fontStyle = BuildFontStyle(Config);
        var brush = ParseColor(Config.FontColor);
        var alignment = Config.Alignment switch
        {
            ElementAlignment.Left => TextAlignment.Left,
            ElementAlignment.Right => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        for (var slotIndex = 0; slotIndex < _slots.Length; slotIndex++)
        {
            var lineIndex = _windowStart + slotIndex;
            var slot = _slots[slotIndex];
            if (lineIndex > windowEnd)
            {
                slot.Panel.Visibility = Visibility.Collapsed;
                _slotLineIndex[slotIndex] = -1;
                continue;
            }

            var line = lines[lineIndex];
            var isCurrent = lineIndex == _currentIndex;
            var isNewLine = _slotLineIndex[slotIndex] != lineIndex;
            if (isNewLine)
            {
                _slotLineIndex[slotIndex] = lineIndex;
            }

            slot.MainText.FontFamily = fontFamily;
            slot.MainText.FontWeight = fontWeight;
            slot.MainText.FontStyle = fontStyle;
            slot.MainText.Foreground = brush;
            slot.MainText.TextAlignment = alignment;
            slot.MainText.Text = line.Text;

            var targetScale = isCurrent ? Config.CurrentLineScale : 1.0;
            var targetOpacity = isCurrent ? 1.0 : InactiveOpacity;
            if (isNewLine)
            {
                _easedScale[slotIndex] = targetScale;
                _easedOpacity[slotIndex] = targetOpacity;
            }

            slot.TargetScale = targetScale;
            slot.TargetOpacity = targetOpacity;

            var hasTranslation = GlobalShowTranslation && Config.ShowTranslation && line.Translation is not null;
            slot.TranslationText.FontFamily = fontFamily;
            slot.TranslationText.FontWeight = fontWeight;
            slot.TranslationText.FontStyle = fontStyle;
            slot.TranslationText.Foreground = brush;
            slot.TranslationText.TextAlignment = alignment;
            slot.TranslationText.FontSize = Config.FontSize * TranslationFontScale;
            slot.TranslationText.Text = line.Translation ?? "";
            slot.TranslationText.Visibility = hasTranslation ? Visibility.Visible : Visibility.Collapsed;

            var targetTranslationOpacity = hasTranslation && isCurrent ? 0.75 : 0.0;
            if (isNewLine)
            {
                _easedTranslationOpacity[slotIndex] = targetTranslationOpacity;
            }

            slot.TargetTranslationOpacity = targetTranslationOpacity;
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
            var targetTranslationOpacity = _slots[i].TargetTranslationOpacity;
            _easedScale[i] += (targetScale - _easedScale[i]) * EaseStepPerFrame;
            _easedOpacity[i] += (targetOpacity - _easedOpacity[i]) * EaseStepPerFrame;
            _easedTranslationOpacity[i] += (targetTranslationOpacity - _easedTranslationOpacity[i]) * EaseStepPerFrame;
            if (Math.Abs(targetScale - _easedScale[i]) > EaseSettleEpsilon
                || Math.Abs(targetOpacity - _easedOpacity[i]) > EaseSettleEpsilon
                || Math.Abs(targetTranslationOpacity - _easedTranslationOpacity[i]) > EaseSettleEpsilon)
            {
                animating = true;
            }
        }

        return animating;
    }

    /// <summary>
    /// Applies the eased scale as a render transform on each main text and the eased
    /// opacities. Only the transform and opacity change here — font sizes and slot
    /// positions are frozen between relayouts, so nothing reflows mid-transition.
    /// </summary>
    private void ApplyVisuals()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot.Panel.Visibility != Visibility.Visible)
            {
                continue;
            }

            ApplySlotScale(slot, _easedScale[i]);
            slot.MainText.Opacity = _easedOpacity[i];
            slot.TranslationText.Opacity = _easedTranslationOpacity[i];
        }
    }

    /// <summary>
    /// Applies one slot's eased scale through a persistent per-slot transform, writing a
    /// property only when it moved beyond the epsilon: the current line rests at
    /// CurrentLineScale (never 1.0), so rebuilding the transform per frame — or rewriting
    /// settled values — would dirty and re-render the stack every frame for a picture
    /// that has stopped changing.
    /// </summary>
    private void ApplySlotScale(Slot slot, double scale)
    {
        if (Math.Abs(scale - 1.0) <= EaseSettleEpsilon)
        {
            if (slot.Transform is not null)
            {
                slot.MainText.RenderTransform = null;
                slot.Transform = null;
            }

            return;
        }

        var transform = slot.Transform ??= new ScaleTransform();
        if (!ReferenceEquals(slot.MainText.RenderTransform, transform))
        {
            slot.MainText.RenderTransform = transform;
        }

        if (Math.Abs(transform.ScaleX - scale) > EaseSettleEpsilon)
        {
            transform.ScaleX = scale;
        }

        if (Math.Abs(transform.ScaleY - scale) > EaseSettleEpsilon)
        {
            transform.ScaleY = scale;
        }

        var centerX = slot.MainText.DesiredSize.Width / 2;
        var centerY = slot.MainText.DesiredSize.Height / 2;
        if (Math.Abs(transform.CenterX - centerX) > ScaleCenterEpsilon)
        {
            transform.CenterX = centerX;
        }

        if (Math.Abs(transform.CenterY - centerY) > ScaleCenterEpsilon)
        {
            transform.CenterY = centerY;
        }
    }

    /// <summary>
    /// Measures every visible slot at the current-line scale (its largest possible size) and
    /// records its reserved position, so animated scales never change the layout. Run only
    /// when the window shifts or the config changes, never per frame.
    /// </summary>
    private void Relayout()
    {
        double cursor = 0;
        _totalHeight = 0;
        Array.Clear(_slotTops);
        Array.Clear(_slotHeights);

        var measureScale = Config.CurrentLineScale;
        for (var slotIndex = 0; slotIndex < _slots.Length; slotIndex++)
        {
            var slot = _slots[slotIndex];
            if (slot.Panel.Visibility != Visibility.Visible)
            {
                continue;
            }

            slot.MainText.FontSize = Config.FontSize * measureScale;
            slot.Panel.Measure(new Size(Viewport.Width, double.PositiveInfinity));
            _slotTops[slotIndex] = cursor;
            _slotHeights[slotIndex] = slot.Panel.DesiredSize.Height;
            Canvas.SetLeft(slot.Panel, 0);
            Canvas.SetTop(slot.Panel, cursor);
            cursor += _slotHeights[slotIndex] + Config.LineSpacing;
        }

        _totalHeight = cursor > 0 ? cursor - Config.LineSpacing : 0;
    }

    private Slot CreateSlot()
    {
        var mainText = new StrokedTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
        };
        var translationText = new StrokedTextBlock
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
        public Slot(StackPanel panel, StrokedTextBlock mainText, StrokedTextBlock translationText)
        {
            Panel = panel;
            MainText = mainText;
            TranslationText = translationText;
        }

        public StackPanel Panel { get; }
        public StrokedTextBlock MainText { get; }
        public StrokedTextBlock TranslationText { get; }

        /// <summary>The slot's persistent eased-scale transform; null while the slot rests at scale 1.</summary>
        public ScaleTransform? Transform { get; set; }

        public double TargetScale { get; set; } = 1.0;
        public double TargetOpacity { get; set; } = InactiveOpacity;
        public double TargetTranslationOpacity { get; set; }
    }
}
