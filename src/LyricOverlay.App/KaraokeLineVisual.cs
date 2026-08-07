using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.App;

/// <summary>
/// Single-line karaoke element: shows the current lyric line whose text sweeps from the
/// completed color to the remaining color with the intra-line playback fraction. The sweep
/// follows the element's alignment — left-to-right for "Left", right-to-left for "Right",
/// and from the line's center toward both ends for "Center" (see
/// <see cref="KaraokeGradientLayout"/>). A hard gradient edge marks the sweep line. The
/// sweep freezes on pause and corrects instantly on seek because it is frame-driven from
/// the extrapolated position. Overlong lines truncate with an ellipsis at the configurable
/// max width; an optional dimmed translation renders below the line.
/// </summary>
public sealed class KaraokeLineVisual : LyricsVisualBase
{
    private readonly TextBlock _lineText;
    private readonly TextBlock _translationText;
    private readonly GradientStop[] _stops;
    private Color _completedColor;
    private Color _remainingColor;

    public KaraokeLineVisual(ElementConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
        _lineText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };
        _translationText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Margin = new Thickness(0, 4, 0, 0),
        };
        var stack = new StackPanel();
        stack.Children.Add(_lineText);
        stack.Children.Add(_translationText);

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

        AttachContent(stack);
    }

    public override string DisplayName => $"卡拉 OK（{Config.Id}）";

    /// <summary>The line text width changes per lyric line; keep the alignment anchor fixed instead of the top-left corner.</summary>
    public override bool PositionAnchorsToAlignment => true;

    protected override void OnDocumentChanged()
    {
        _lineText.Text = "";
        _translationText.Text = "";
        _translationText.Visibility = Visibility.Collapsed;
        ApplyConfig();
    }

    protected override void RefreshTranslations() => RefreshTranslationVisibility();

    /// <summary>Frame hook: refreshes the current line and its sweep fraction.</summary>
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
        }

        var layout = KaraokeGradientLayout.Build(Config.Alignment, fraction);
        for (var i = 0; i < _stops.Length; i++)
        {
            _stops[i].Offset = layout[i].Offset;
            _stops[i].Color = layout[i].Completed ? _completedColor : _remainingColor;
        }

        if (_translationText.Text != (line.Translation ?? ""))
        {
            _translationText.Text = line.Translation ?? "";
        }

        RefreshTranslationVisibility();
    }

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
            "Left" => TextAlignment.Left,
            "Right" => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        _translationText.FontFamily = family;
        _translationText.FontWeight = weight;
        _translationText.FontStyle = style;
        _translationText.FontSize = Config.FontSize * TranslationFontScale;
        _translationText.Foreground = ParseColor(Config.FontColor);
        _translationText.Opacity = 0.75;
        _translationText.TextAlignment = _lineText.TextAlignment;

        _completedColor = ((SolidColorBrush)ParseColor(Config.KaraokeColor)).Color;
        _remainingColor = ((SolidColorBrush)ParseColor(Config.KaraokeRemainingColor)).Color;

        var layout = KaraokeGradientLayout.Build(Config.Alignment, 0);
        for (var i = 0; i < _stops.Length; i++)
        {
            _stops[i].Offset = layout[i].Offset;
            _stops[i].Color = layout[i].Completed ? _completedColor : _remainingColor;
        }

        RefreshTranslationVisibility();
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
