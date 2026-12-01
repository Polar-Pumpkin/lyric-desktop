using System.Net.Http;
using System.Windows.Media;
using LyricOverlay.App.Overlay;
using LyricOverlay.App.Overlay.Renderers;
using LyricOverlay.Core.Audio;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Presentation;
using LyricOverlay.Core.Theming;
using LyricOverlay.Core.Volume;

namespace LyricOverlay.App.Tests;

public class OverlayClockTests
{
    private static readonly DynamicsConfig Dynamics = new();

    [Fact]
    public void EditingWithoutTrack_UsesLoopingSampleContent()
    {
        var clock = new OverlayClock();

        var frame = clock.Next(10, editing: true, TrackSnapshot.None, default, Dynamics);

        Assert.True(frame.HasTrack);
        Assert.Equal(SampleContent.Title, frame.Title);
        Assert.NotNull(frame.Lyrics);
        Assert.True(frame.LineIndex >= 0);
        Assert.Equal(SampleContent.Volume, frame.Volume);
        Assert.Null(frame.CoverUrl);
    }

    [Fact]
    public void NotEditingWithoutTrack_ShowsNothing()
    {
        var frame = new OverlayClock().Next(10, editing: false, TrackSnapshot.None, default, Dynamics);

        Assert.False(frame.HasTrack);
        Assert.Null(frame.Lyrics);
        Assert.Equal(-1, frame.LineIndex);
        Assert.Null(frame.Volume);
    }

    [Fact]
    public void RealTrack_LocatesCurrentLine()
    {
        var lyrics = new LyricsDocument
        {
            Lines = new[] { new LyricLine(0, "a", null), new LyricLine(10, "b", null), new LyricLine(20, "c", null) },
        };
        var playback = new TrackSnapshot(true, "t", "x", "http://c", 15, 200, lyrics);

        var frame = new OverlayClock().Next(1, editing: true, playback, default, Dynamics);

        Assert.Equal("t", frame.Title);
        Assert.Equal("http://c", frame.CoverUrl);
        Assert.Equal(1, frame.LineIndex);
        Assert.Equal(0.5, frame.LineFraction, 3);
    }

    [Fact]
    public void DeltaSeconds_StartsAtOneFrame_AndIsClamped()
    {
        var clock = new OverlayClock();

        Assert.Equal(1.0 / 60, clock.Next(5, false, TrackSnapshot.None, default, Dynamics).DeltaSeconds, 6);
        Assert.Equal(0.1, clock.Next(5.1, false, TrackSnapshot.None, default, Dynamics).DeltaSeconds, 6);
        Assert.Equal(0.5, clock.Next(50, false, TrackSnapshot.None, default, Dynamics).DeltaSeconds, 6);
        Assert.Equal(0, clock.Next(40, false, TrackSnapshot.None, default, Dynamics).DeltaSeconds, 6);
    }

    [Fact]
    public void DisabledDynamics_HasNoBreathOrPulse()
    {
        var clock = new OverlayClock();
        var loud = new AudioSnapshot(null, true, new AudioFeatures(1, 1, true, 0, true), null);
        var off = new DynamicsConfig { Enabled = false };

        FrameContext frame = default!;
        for (var i = 0; i < 30; i++)
        {
            frame = clock.Next(i / 60.0, false, TrackSnapshot.None, loud, off);
        }

        Assert.Equal(0, frame.Breath);
        Assert.Equal(0, frame.Pulse);
    }
}

public class OverlayRenderingTests
{
    private static RendererRegistry Registry() => RendererRegistry.CreateDefault(new CoverImageCache(new HttpClient()));

    private static RenderStyle Style(AppConfig config)
        => new(ThemeCatalog.Resolve(config, config.ActiveLayout!), config.General);

    private static DisplayInfo Display(double width = 1920, double height = 1040)
        => new(@"\\.\DISPLAY1", new LayoutRect(0, 0, width, height + 40), new LayoutRect(0, 0, width, height), true);

    [Fact]
    public void Registry_CoversEveryCatalogType()
    {
        var registry = Registry();

        foreach (var type in ElementCatalog.All)
        {
            Assert.True(registry.Supports(type), type.ToString());
        }

        Assert.Null(registry.Create(ElementType.Unknown));
    }

    [Fact]
    public void EveryRenderer_AppliesAndTicksWithSampleContent()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var config = DefaultConfig.Create();
            var style = Style(config);
            var registry = Registry();
            var frame = new OverlayClock().Next(12, editing: true, TrackSnapshot.None, default, config.Dynamics);

            foreach (var type in ElementCatalog.All)
            {
                var element = ElementCatalog.Create(type, Array.Empty<string>());
                var renderer = registry.Create(type)!;
                renderer.Apply(element, style);
                renderer.Tick(frame);
                renderer.ApplyDynamics(frame, 0.5);
                renderer.View.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(renderer.HasContent(frame) || type == ElementType.Cover, type.ToString());
            }
        });
    }

    [Fact]
    public void Window_SyncsHostsWithLayout_ReusingByIdAndType()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var config = DefaultConfig.Create();
            var layout = config.ActiveLayout!;
            var window = new OverlayWindow(Registry());
            window.Place(Display());
            window.Apply(layout, Style(config));

            Assert.Equal(layout.Elements.Select(e => e.Id), window.Hosts.Select(h => h.Element.Id));
            Assert.Equal(layout.Elements.Count, window.Canvas.Children.Count);
            var firstHost = window.Hosts[0];

            // Remove the second element, move the first to the end, add a spectrum.
            layout.Elements.RemoveAt(1);
            var first = layout.Elements[0];
            layout.Elements.RemoveAt(0);
            layout.Elements.Add(first);
            layout.Elements.Add(ElementCatalog.Create(ElementType.Spectrum, layout.Elements.Select(e => e.Id)));
            window.Apply(layout, Style(config));

            Assert.Equal(layout.Elements.Select(e => e.Id), window.Hosts.Select(h => h.Element.Id));
            Assert.Same(firstHost, window.Hosts[^2]);
            Assert.Equal(window.Hosts.Select(h => (object)h.View), window.Canvas.Children.Cast<object>());
            window.Close();
        });
    }

    [Fact]
    public void Window_ScalesByWorkAreaHeight()
    {
        DisplayMonitorTests.RunSta(() =>
        {
            var config = DefaultConfig.Create();
            var window = new OverlayWindow(Registry());
            window.Place(Display(3840, 2080));
            window.Apply(config.ActiveLayout!, Style(config));

            Assert.Equal(2080 / config.ActiveLayout!.DesignHeight, window.Scale, 6);
            Assert.Equal(3840, window.Width);
            window.Close();
        });
    }

    [Fact]
    public void RingArc_EmptyPartialAndFull()
    {
        Assert.Null(RatioRenderer.BuildRingArc(0, 40, 4));
        var half = RatioRenderer.BuildRingArc(0.5, 40, 4);
        var full = RatioRenderer.BuildRingArc(1, 40, 4);
        Assert.NotNull(half);
        Assert.NotNull(full);
        Assert.True(full!.Bounds.Height > half!.Bounds.Height * 0.9);
        Assert.True(full.Bounds.Width > half.Bounds.Width * 1.5);
    }

    [Theory]
    [InlineData(ConnectionMode.Auto, YesPlayMusicMode.Auto)]
    [InlineData(ConnectionMode.LegacyApi, YesPlayMusicMode.Legacy)]
    [InlineData(ConnectionMode.Mcp, YesPlayMusicMode.Mcp)]
    public void ConnectionMode_MapsToPlayerMode(ConnectionMode mode, YesPlayMusicMode expected)
        => Assert.Equal(expected, App.ToPlayerMode(mode));
}
