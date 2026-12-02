using System.Text.Json;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Config.Legacy;

/// <summary>
/// Reads the v2 config file shape (flat element list in canvas pixels). Kept only so
/// <see cref="ConfigMigrator"/> can upgrade old files; nothing writes this shape anymore
/// except tests building v2 samples.
/// </summary>
public static class LegacyJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new NullTolerantEnumConverterFactory(),
            new ElementConfigConverter(),
        },
    };

    /// <summary>Serializes a v2 config (indented JSON, flat element shape).</summary>
    public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, Options);

    /// <summary>Parses and normalizes a v2 config; unknown fields and element types are tolerated.</summary>
    /// <exception cref="JsonException">The JSON is malformed or empty.</exception>
    public static AppConfig Parse(string json)
    {
        var config = JsonSerializer.Deserialize<AppConfig>(json, Options)
            ?? throw new JsonException("旧版配置为空");
        Normalize(config);
        return config;
    }

    /// <summary>Fills in defaults for fields a v2 file may omit and fixes up legacy progress configs.</summary>
    internal static void Normalize(AppConfig config)
    {
        config.Elements ??= new List<ElementConfig>();
        config.Dynamics ??= new DynamicsConfig();
        config.Dynamics.Intensity = MathUtils.Clamp(config.Dynamics.Intensity, DynamicsConfig.MinIntensity, DynamicsConfig.MaxIntensity);
        config.Dynamics.BreathWeight = MathUtils.Clamp(config.Dynamics.BreathWeight, 0.0, 1.0);
        config.Dynamics.PulseWeight = MathUtils.Clamp(config.Dynamics.PulseWeight, 0.0, 1.0);
        foreach (var element in config.Elements)
        {
            if (!Enum.IsDefined(element.DynamicsMode))
            {
                element.DynamicsMode = DynamicsMode.FollowGlobal;
            }

            element.DynamicsIntensity = MathUtils.Clamp(element.DynamicsIntensity, 0.0, DynamicsConfig.MaxIntensity);

            if (element is TextElementConfig text)
            {
                text.FontFamily ??= TextElementConfig.DefaultFontFamily;
                text.FontColor ??= TextElementConfig.DefaultFontColor;
            }

            if (element is KaraokeLineConfig karaoke)
            {
                karaoke.KaraokeColor ??= KaraokeLineConfig.DefaultKaraokeColor;
                karaoke.KaraokeRemainingColor ??= KaraokeLineConfig.DefaultKaraokeRemainingColor;
            }

            if (element is ProgressConfig progress
                && progress.Style == RatioDisplayStyle.Bar
                && !progress.ShowProgressBar)
            {
                progress.Style = RatioDisplayStyle.None;
                progress.ShowProgressBar = true;
            }

            if (element is SpectrumConfig spectrum)
            {
                spectrum.BaseColor ??= SpectrumConfig.DefaultBaseColor;
                spectrum.GradientColor ??= SpectrumConfig.DefaultGradientColor;
                if (!Enum.IsDefined(spectrum.Growth))
                {
                    spectrum.Growth = SpectrumGrowth.Up;
                }

                if (!SpectrumConfig.AllowedFps.Contains(spectrum.Fps))
                {
                    spectrum.Fps = SpectrumConfig.DefaultFps;
                }

                spectrum.BarCount = (int)MathUtils.Clamp(spectrum.BarCount, SpectrumConfig.MinBarCount, SpectrumConfig.MaxBarCount);
                spectrum.Sensitivity = MathUtils.Clamp(spectrum.Sensitivity, SpectrumConfig.MinSensitivity, SpectrumConfig.MaxSensitivity);
                spectrum.Smoothing = MathUtils.Clamp(spectrum.Smoothing, 0.0, 1.0);
            }
        }

        config.TargetDisplayDeviceName ??= "";

        if (!Enum.IsDefined(config.YesPlayMusicMode))
        {
            config.YesPlayMusicMode = YesPlayMusicMode.Auto;
        }

        config.YesPlayMusicMcpPort = config.YesPlayMusicMcpPort is >= 1 and <= 65535
            ? config.YesPlayMusicMcpPort
            : 18888;
        config.YesPlayMusicMcpToken ??= "";
        config.Version = AppConfig.CurrentVersion;
    }
}
