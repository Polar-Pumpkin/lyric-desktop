using System.Windows;
using System.Windows.Media;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.App.Overlay;

/// <summary>Everything a renderer needs besides its own element: the layout's theme and the global text settings.</summary>
public sealed class RenderStyle
{
    public RenderStyle(ResolvedTheme theme, GeneralConfig general)
    {
        Theme = theme;
        General = general;
    }

    public ResolvedTheme Theme { get; }

    public GeneralConfig General { get; }

    /// <summary>Resolves a color value or <c>@token</c> to a frozen brush (white when unparsable).</summary>
    public SolidColorBrush Brush(string? value, string? fallback = null) => RenderKit.Brush(Color(value, fallback));

    public Color Color(string? value, string? fallback = null)
        => RenderKit.TryParseColor(Theme.Resolve(value, fallback), out var color) ? color : Colors.White;

    /// <summary>Western font first, Chinese font as fallback (both may be tokens).</summary>
    public FontFamily FontFamily(TextProps props)
    {
        var font = Theme.Resolve(props.Font, "Segoe UI").Trim();
        var chinese = Theme.Resolve(props.ChineseFont).Trim();
        if (font.Length == 0)
        {
            font = "Segoe UI";
        }

        return chinese.Length == 0 || string.Equals(chinese, font, StringComparison.OrdinalIgnoreCase)
            ? new FontFamily(font)
            : new FontFamily($"{font}, {chinese}");
    }

    public bool OutlineEnabled => General.ShowOutline && General.OutlineThickness > 0;

    public SolidColorBrush OutlineBrush => Brush(General.OutlineColor);

    /// <summary>Applies the shared text look (font, weight, style, size, color, alignment, outline).</summary>
    public void ApplyText(StrokedTextBlock block, TextProps props, double fontSize, Brush foreground)
    {
        block.FontFamily = FontFamily(props);
        block.FontWeight = RenderKit.Weight(props.Weight);
        block.FontStyle = props.Italic ? FontStyles.Italic : FontStyles.Normal;
        block.FontSize = Math.Max(1, fontSize);
        block.Foreground = foreground;
        block.TextAlignment = RenderKit.Alignment(props.Align);
        block.ApplyOutline(OutlineEnabled, OutlineBrush, General.OutlineThickness);
    }
}

internal static class RenderKit
{
    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static bool TryParseColor(string? value, out Color color)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            try
            {
                color = (Color)ColorConverter.ConvertFromString(value.Trim());
                return true;
            }
            catch (FormatException)
            {
            }
        }

        color = Colors.White;
        return false;
    }

    public static FontWeight Weight(TextWeight weight) => weight switch
    {
        TextWeight.Light => FontWeights.Light,
        TextWeight.SemiBold => FontWeights.SemiBold,
        TextWeight.Bold => FontWeights.Bold,
        _ => FontWeights.Normal,
    };

    public static TextAlignment Alignment(TextAlign align) => align switch
    {
        TextAlign.Left => TextAlignment.Left,
        TextAlign.Right => TextAlignment.Right,
        _ => TextAlignment.Center,
    };

    public static HorizontalAlignment Horizontal(TextAlign align) => align switch
    {
        TextAlign.Left => HorizontalAlignment.Left,
        TextAlign.Right => HorizontalAlignment.Right,
        _ => HorizontalAlignment.Center,
    };

    /// <summary>Linear blend of two colors including alpha.</summary>
    public static Color Lerp(Color from, Color to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte L(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromArgb(L(from.A, to.A), L(from.R, to.R), L(from.G, to.G), L(from.B, to.B));
    }

    /// <summary>Same hue pushed toward white, alpha kept (dynamics brightening).</summary>
    public static Color Brighten(Color color, double amount)
        => Lerp(color, Color.FromArgb(color.A, 255, 255, 255), amount);
}
