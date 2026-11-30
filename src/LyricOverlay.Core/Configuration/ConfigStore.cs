using System.Text.Json;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.YesPlayMusic;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Loads and saves the application configuration as JSON. Missing or corrupt files
/// fall back to defaults; unknown or missing fields are tolerated.
/// </summary>
public sealed class ConfigStore
{
    private readonly string _path;

    public ConfigStore(string path) => _path = path;

    public string Path => _path;

    public AppConfig Load()
    {
        if (!File.Exists(_path))
        {
            return AppConfig.CreateDefault();
        }

        try
        {
            var json = File.ReadAllText(_path);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonDefaults.Options) ?? AppConfig.CreateDefault();
            Normalize(config);
            return config;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppConfig.CreateDefault();
        }
    }

    /// <summary>
    /// Fills in defaults for fields a file (or an imported layout) may omit; also fixes up
    /// legacy progress configs. Public so the layout import path normalizes identically.
    /// </summary>
    public static void Normalize(AppConfig config)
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

    public void Save(AppConfig config)
    {
        var json = JsonSerializer.Serialize(config, JsonDefaults.Options);
        AtomicFileWriter.Write(_path, json);
    }
}
