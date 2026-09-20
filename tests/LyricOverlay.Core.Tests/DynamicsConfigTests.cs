using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.Tests;

public sealed class DynamicsConfigTests
{
    [Fact]
    public void RoundTrip_PreservesDynamicsSettings()
    {
        var config = new AppConfig
        {
            Dynamics = new DynamicsConfig { Enabled = false, Intensity = 1.5, BreathWeight = 0.3, PulseWeight = 0.9 },
            Elements =
            {
                new KaraokeLineConfig { Id = "kara-1", DynamicsMode = DynamicsMode.Custom, DynamicsIntensity = 1.7 },
                new SpectrumConfig { Id = "spec-1", DynamicsMode = DynamicsMode.FollowGlobal },
            },
        };

        var restored = ConfigJson.Deserialize(ConfigJson.Serialize(config))!;

        Assert.False(restored.Dynamics.Enabled);
        Assert.Equal(1.5, restored.Dynamics.Intensity);
        Assert.Equal(0.3, restored.Dynamics.BreathWeight);
        Assert.Equal(0.9, restored.Dynamics.PulseWeight);
        var karaoke = Assert.IsType<KaraokeLineConfig>(restored.Elements[0]);
        Assert.Equal(DynamicsMode.Custom, karaoke.DynamicsMode);
        Assert.Equal(1.7, karaoke.DynamicsIntensity);
        Assert.Equal(DynamicsMode.FollowGlobal, Assert.IsType<SpectrumConfig>(restored.Elements[1]).DynamicsMode);
    }

    [Fact]
    public void LegacyJsonWithoutDynamics_FillsDefaults()
    {
        const string json = """
            { "Version": 1, "Elements": [ { "Type": "Cover", "Id": "cover-1" }, { "Type": "Spectrum", "Id": "spec-1" } ] }
            """;

        var config = ConfigJson.Deserialize(json)!;

        Assert.True(config.Dynamics.Enabled);
        Assert.Equal(DynamicsConfig.DefaultIntensity, config.Dynamics.Intensity);
        Assert.Equal(DynamicsConfig.DefaultBreathWeight, config.Dynamics.BreathWeight);
        Assert.Equal(DynamicsConfig.DefaultPulseWeight, config.Dynamics.PulseWeight);
        Assert.Equal(DynamicsMode.FollowGlobal, Assert.IsType<CoverConfig>(config.Elements[0]).DynamicsMode);
        // The spectrum is itself audio-reactive: its default opts out of the element dynamics.
        Assert.Equal(DynamicsMode.Off, Assert.IsType<SpectrumConfig>(config.Elements[1]).DynamicsMode);
    }

    [Fact]
    public void NullDynamicsNode_NormalizesToDefaults()
    {
        const string json = """{ "Version": 1, "Dynamics": null, "Elements": [] }""";

        var config = ConfigJson.Deserialize(json)!;
        ConfigStore.Normalize(config);

        Assert.NotNull(config.Dynamics);
        Assert.True(config.Dynamics.Enabled);
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeValues()
    {
        var config = new AppConfig
        {
            Dynamics = new DynamicsConfig { Intensity = 5.0, BreathWeight = 3.0, PulseWeight = -1.0 },
            Elements =
            {
                new CoverConfig { Id = "cover-1", DynamicsIntensity = 9.0 },
            },
        };

        ConfigStore.Normalize(config);

        Assert.Equal(DynamicsConfig.MaxIntensity, config.Dynamics.Intensity);
        Assert.Equal(1.0, config.Dynamics.BreathWeight);
        Assert.Equal(0.0, config.Dynamics.PulseWeight);
        Assert.Equal(2.0, config.Elements[0].DynamicsIntensity);
    }

    [Fact]
    public void ExplicitSpectrumFollowGlobal_SurvivesLoad()
    {
        const string json = """
            { "Version": 1, "Elements": [ { "Type": "Spectrum", "Id": "spec-1", "DynamicsMode": "FollowGlobal" } ] }
            """;

        var config = ConfigJson.Deserialize(json)!;

        Assert.Equal(DynamicsMode.FollowGlobal, Assert.IsType<SpectrumConfig>(config.Elements[0]).DynamicsMode);
    }

    [Fact]
    public void SpectrumDefault_DoesNotAffectOtherElements()
    {
        var spectrum = new SpectrumConfig();
        var karaoke = new KaraokeLineConfig();

        Assert.Equal(DynamicsMode.Off, spectrum.DynamicsMode);
        Assert.Equal(DynamicsMode.FollowGlobal, karaoke.DynamicsMode);
    }
}
