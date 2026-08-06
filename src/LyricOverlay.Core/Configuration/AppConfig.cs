namespace LyricOverlay.Core.Configuration;

public static class ElementTypes
{
    public const string TitleArtist = "TitleArtist";
}

/// <summary>
/// One overlay element instance. Same type may appear multiple times; the overlay
/// layout and display properties are all derived from these fields.
/// </summary>
public sealed class ElementConfig
{
    internal const string DefaultFontFamily = "Microsoft YaHei UI";
    internal const string DefaultFontColor = "#FFFFFFFF";

    public string Id { get; set; } = "";
    public string Type { get; set; } = ElementTypes.TitleArtist;
    public bool Visible { get; set; } = true;
    public double X { get; set; }
    public double Y { get; set; }
    public double Opacity { get; set; } = 1.0;
    public string FontFamily { get; set; } = DefaultFontFamily;
    public double FontSize { get; set; } = 28;
    public string FontColor { get; set; } = DefaultFontColor;
}

public sealed class AppConfig
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public List<ElementConfig> Elements { get; set; } = new();

    public static AppConfig CreateDefault() => new();
}
