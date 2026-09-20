using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.App;

/// <summary>
/// Single-line karaoke element: shows the current lyric line whose text sweeps from the
/// completed color to the remaining color with the intra-line playback fraction. The sweep
/// direction is its own config setting (see <see cref="KaraokeGradientLayout"/>) — left-to-right,
/// right-to-left, or center-out — defaulting to following the text alignment. A hard gradient
/// edge marks the sweep line. The sweep freezes on pause and corrects instantly on seek
/// because it is frame-driven from the extrapolated position. Overlong lines truncate with
/// an ellipsis at the configurable max width; an optional dimmed translation renders below
/// the line.
/// Line changes animate with a selectable transition (Config.KaraokeTransition: none, fade,
/// slide up, or slide left), eased per frame on the whole stack so the sweep and translation
/// move together.
/// </summary>
public sealed class KaraokeLineVisual : LyricsVisualBase<KaraokeLineConfig>
{
    private const double TransitionEasePerFrame = 0.2;
    private const double TransitionSettleEpsilon = 0.002;
    private const double SlideDistance = 14;

    private readonly StackPanel _stack;
    private readonly TranslateTransform _stackTransform;
    private readonly StrokedTextBlock _lineText;
    private readonly StrokedTextBlock _translationText;
    private readonly GradientStop[] _stops;
    private Color _completedColor;
    private Color _remainingColor;

    private KaraokeTransition _transitionType = KaraokeTransition.None;
    private double _transitionOpacity = 1.0;
    private double _transitionOffset;

    /// <summary>Audio-reactive brightness boost on the completed fill; 0 at rest (see ApplyDynamics).</summary>
    private double _dynamicsBrightness;

    public KaraokeLineVisual(KaraokeLineConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        _lineText = new StrokedTextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };
        _translationText = new StrokedTextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Margin = new Thickness(0, 4, 0, 0),
        };
        _stackTransform = new TranslateTransform();
        _stack = new StackPanel { RenderTransform = _stackTransform };
        _stack.Children.Add(_lineText);
        _stack.Children.Add(_translationText);

        _stops = new GradientStop[KaraokeGradientLayout.StopCount];
        for (var i = 0; i < _stops.Length; i++)
        {
            _stops[i] = new GradientStop();
        }

        _lineText.Foreground = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            GradientStops = new GradientStopCollection(_stops),
        };

        AttachContent(_stack);
    }

    public override string DisplayName => DisplayNameOf("卡拉 OK", Config);

    /// <summary>The line text width changes per lyric line; keep the alignment anchor fixed instead of the top-left corner.</summary>
    public override bool PositionAnchorsToAlignment => true;

    protected override void OnDocumentChanged()
    {
        _lineText.Text = "";
        _translationText.Text = "";
        _translationText.Visibility = Visibility.Collapsed;
        _transitionType = KaraokeTransition.None;
        _transitionOpacity = 1.0;
        _transitionOffset = 0;
        ApplyConfig();
    }

    protected override void RefreshTranslations() => RefreshTranslationVisibility();

    /// <summary>Frame hook: refreshes the current line, its sweep fraction, and the line-change transition.</summary>
    public void UpdateFrame(double positionSeconds)
    {
        var document = Document;
        if (document is null || document.Lines.Count == 0 || Root.Visibility != Visibility.Visible)
        {
            return;
        }

        var (index, fraction) = LyricLineLocator.Locate(positionSeconds, document.Lines);
        var line = document.Lines[index];
        if (_lineText.Text != line.Text)
        {
            _lineText.Text = line.Text;
            StartTransition();
        }

        var layout = KaraokeGradientLayout.Build(Config.KaraokeSweepDirection, Config.Alignment, fraction);
        for (var i = 0; i < _stops.Length; i++)
        {
            _stops[i].Offset = layout[i].Offset;
            _stops[i].Color = layout[i].Completed ? BrightenedCompletedColor() : _remainingColor;
        }

        if (_translationText.Text != (line.Translation ?? ""))
        {
            _translationText.Text = line.Translation ?? "";
        }

        RefreshTranslationVisibility();
        UpdateTransition();
    }

    /// <summary>The completed fill color with the dynamics brightness mixed in (breathing + beat flash).</summary>
    private Color BrightenedCompletedColor()
    {
        var t = _dynamicsBrightness;
        if (t <= 0.001)
        {
            return _completedColor;
        }

        return Color.FromArgb(
            _completedColor.A,
            (byte)Math.Min(255, _completedColor.R + (255 - _completedColor.R) * t),
            (byte)Math.Min(255, _completedColor.G + (255 - _completedColor.G) * t),
            (byte)Math.Min(255, _completedColor.B + (255 - _completedColor.B) * t));
    }

    /// <summary>Audio-reactive extension: the completed fill breathes ±8% in brightness and flashes +12% on beats.</summary>
    protected override void ApplyDynamics(AudioFeatures features, float breath, float pulse, double intensity, double dtSeconds)
    {
        base.ApplyDynamics(features, breath, pulse, intensity, dtSeconds);
        _dynamicsBrightness = Math.Min(0.6, intensity * (0.08 * breath + 0.12 * pulse));
    }

    protected override void OnDynamicsRest() => _dynamicsBrightness = 0.0;

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var family = BuildFontFamily(Config);
        var weight = BuildFontWeight(Config);
        var style = BuildFontStyle(Config);

        _lineText.FontFamily = family;
        _lineText.FontWeight = weight;
        _lineText.FontStyle = style;
        _lineText.FontSize = Config.FontSize;
        _lineText.MaxWidth = Math.Max(Config.MaxWidth, 200);
        _lineText.TextAlignment = Config.Alignment switch
        {
            ElementAlignment.Left => TextAlignment.Left,
            ElementAlignment.Right => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        _translationText.FontFamily = family;
        _translationText.FontWeight = weight;
        _translationText.FontStyle = style;
        _translationText.FontSize = Config.FontSize * TranslationFontScale;
        _translationText.Foreground = ParseColor(Config.FontColor);
        _translationText.Opacity = 0.75;
        _translationText.TextAlignment = _lineText.TextAlignment;
        ApplyTextOutline(_lineText);
        ApplyTextOutline(_translationText);

        _completedColor = ((SolidColorBrush)ParseColor(Config.KaraokeColor)).Color;
        _remainingColor = ((SolidColorBrush)ParseColor(Config.KaraokeRemainingColor)).Color;

        var layout = KaraokeGradientLayout.Build(Config.KaraokeSweepDirection, Config.Alignment, 0);
        for (var i = 0; i < _stops.Length; i++)
        {
            _stops[i].Offset = layout[i].Offset;
            _stops[i].Color = layout[i].Completed ? _completedColor : _remainingColor;
        }

        if (Config.KaraokeTransition == KaraokeTransition.None)
        {
            _transitionType = KaraokeTransition.None;
            _transitionOpacity = 1.0;
            _transitionOffset = 0;
            _stack.Opacity = 1.0;
            _stackTransform.X = 0;
            _stackTransform.Y = 0;
        }

        RefreshTranslationVisibility();
    }

    /// <summary>Starts the selectable line-change transition on the whole stack.</summary>
    private void StartTransition()
    {
        _transitionType = Config.KaraokeTransition;
        if (_transitionType == KaraokeTransition.None)
        {
            _transitionOpacity = 1.0;
            _transitionOffset = 0;
            return;
        }

        _transitionOpacity = 0;
        _transitionOffset = SlideDistance;
    }

    /// <summary>Eases the transition toward the settled state and applies it to the stack.</summary>
    private void UpdateTransition()
    {
        if (_transitionType == KaraokeTransition.None)
        {
            return;
        }

        _transitionOpacity += (1.0 - _transitionOpacity) * TransitionEasePerFrame;
        _transitionOffset += (0 - _transitionOffset) * TransitionEasePerFrame;
        if (_transitionOpacity >= 1.0 - TransitionSettleEpsilon
            && Math.Abs(_transitionOffset) <= TransitionSettleEpsilon)
        {
            _transitionType = KaraokeTransition.None;
            _transitionOpacity = 1.0;
            _transitionOffset = 0;
        }

        var slidesVertically = _transitionType == KaraokeTransition.SlideUp;
        _stack.Opacity = _transitionOpacity;
        _stackTransform.X = slidesVertically ? 0 : _transitionOffset;
        _stackTransform.Y = slidesVertically ? _transitionOffset : 0;
    }

    private void RefreshTranslationVisibility()
    {
        var show = GlobalShowTranslation
            && Config.ShowTranslation
            && !string.IsNullOrEmpty(_translationText.Text);
        if (_translationText.Visibility == Visibility.Visible != show)
        {
            _translationText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
