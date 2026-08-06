using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.App;

/// <summary>
/// Single-line karaoke element: shows the current lyric line whose text sweeps from the
/// completed color to the remaining color with the intra-line playback fraction. A hard
/// gradient edge at the fraction marks the sweep line (solid completed color before it,
/// solid remaining color after). The sweep freezes on pause and corrects instantly on
/// seek because it is frame-driven from the extrapolated position. Overlong lines
/// truncate with an ellipsis at the configurable max width; an optional dimmed translation
/// renders below the line.
/// </summary>
public sealed class KaraokeLineVisual : LyricsVisualBase
{
    private readonly TextBlock _lineText;
    private readonly TextBlock _translationText;
    private readonly GradientStop _completedStartStop;
    private readonly GradientStop _completedEndStop;
    private readonly GradientStop _remainingStartStop;
    private readonly GradientStop _remainingEndStop;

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

        _completedStartStop = new GradientStop();
        _completedEndStop = new GradientStop();
        _remainingStartStop = new GradientStop();
        _remainingEndStop = new GradientStop();
        _lineText.Foreground = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            GradientStops = new GradientStopCollection
            {
                _completedStartStop,
                _completedEndStop,
                _remainingStartStop,
                _remainingEndStop,
            },
        };

        AttachContent(stack);
    }

    public override string DisplayName => $"卡拉 OK（{Config.Id}）";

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

        _completedStartStop.Offset = 0;
        _completedEndStop.Offset = fraction;
        _remainingStartStop.Offset = fraction;
        _remainingEndStop.Offset = 1;

        if (_translationText.Text != (line.Translation ?? ""))
        {
            _translationText.Text = line.Translation ?? "";
        }

        RefreshTranslationVisibility();
    }

    public override void ApplyConfig()
    {
        base.ApplyConfig();
        var family = new FontFamily(Config.FontFamily);

        _lineText.FontFamily = family;
        _lineText.FontSize = Config.FontSize;
        _lineText.MaxWidth = Math.Max(Config.MaxWidth, 200);
        _lineText.TextAlignment = Config.Alignment switch
        {
            "Left" => TextAlignment.Left,
            "Right" => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        _translationText.FontFamily = family;
        _translationText.FontSize = Config.FontSize * TranslationFontScale;
        _translationText.Foreground = ParseColor(Config.FontColor);
        _translationText.Opacity = 0.75;
        _translationText.TextAlignment = _lineText.TextAlignment;

        var completed = ((SolidColorBrush)ParseColor(Config.KaraokeColor)).Color;
        var remaining = ((SolidColorBrush)ParseColor(Config.KaraokeRemainingColor)).Color;
        _completedStartStop.Color = completed;
        _completedEndStop.Color = completed;
        _remainingStartStop.Color = remaining;
        _remainingEndStop.Color = remaining;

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
