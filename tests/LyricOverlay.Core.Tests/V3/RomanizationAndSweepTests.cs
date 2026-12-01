using LyricOverlay.Core.Config;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using static LyricOverlay.Core.Tests.HttpTestHelpers;

namespace LyricOverlay.Core.Tests.V3;

public sealed class RomanizationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-v3-roma-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public async Task Netease_ParsesRomalrc()
    {
        var client = new NeteaseLyricsClient(new HttpClient(new FakeHttpMessageHandler(_ => JsonResponse("""
            {
              "code": 200,
              "lrc": { "lyric": "[00:01.00]夜に駆ける" },
              "romalrc": { "lyric": "[00:01.00]yoru ni kakeru" }
            }
            """))) { BaseAddress = new Uri("http://localhost/") });

        var result = await client.GetLyricsAsync(new LyricsTrack("1", "t", "a"), CancellationToken.None);

        Assert.Equal(LyricsFetchStatus.Found, result.Status);
        Assert.Equal("[00:01.00]yoru ni kakeru", result.RomanizationText);
        Assert.Equal("", result.TranslationText);
    }

    [Fact]
    public void LrcParser_MergesRomanizationByTime()
    {
        var lines = LrcParser.Parse(
            "[00:01.00]夜に駆ける\n[00:05.00]沈むように",
            "[00:01.00]奔向夜晚",
            "[00:01.02]yoru ni kakeru\n[00:05.00]shizumu you ni");

        Assert.Equal("奔向夜晚", lines[0].Translation);
        Assert.Equal("yoru ni kakeru", lines[0].Romanization);
        Assert.Null(lines[1].Translation);
        Assert.Equal("shizumu you ni", lines[1].Romanization);
        Assert.All(lines, l => Assert.Null(l.Words));
    }

    [Fact]
    public void Cache_RoundTripsRomanization()
    {
        var cache = new LyricCache(_dir, TimeSpan.FromDays(30));
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        cache.Save(new CachedLyric
        {
            TrackId = "42", Source = "netease", LrcText = "[00:01.00]a", RomanizationText = "[00:01.00]ro", FetchedAtUtc = now,
        });

        var loaded = new LyricCache(_dir, TimeSpan.FromDays(30)).TryGet("42", now);

        Assert.NotNull(loaded);
        Assert.Equal("[00:01.00]ro", loaded!.RomanizationText);
        Assert.Equal(LyricCache.CurrentVersion, loaded.Version);
    }

    [Fact]
    public void Cache_EntryFromBeforeRomanization_IsAMiss()
    {
        Directory.CreateDirectory(_dir);
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var cache = new LyricCache(_dir, TimeSpan.FromDays(30));
        cache.Save(new CachedLyric { TrackId = "7", Source = "netease", LrcText = "[00:01.00]a", FetchedAtUtc = now });
        var file = Directory.GetFiles(_dir, "*.json").Single();
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"Version\": 2", "\"Version\": 1"));

        Assert.Null(cache.TryGet("7", now));
    }
}

public sealed class KaraokeSweepTests
{
    [Fact]
    public void AutoDirection_CenterAligned_FillsFromLeftOnly()
    {
        var g = KaraokeSweep.Build(SweepDirection.Auto, 0.3, boxWidth: 1000, inkWidth: 400, TextAlign.Center);

        Assert.Equal(300, g.StartX, 6);
        Assert.Equal(700, g.EndX, 6);
        Assert.True(g.Stops[0].Completed);           // left edge filled
        Assert.False(g.Stops[^1].Completed);         // right edge not filled
        Assert.Equal(0.3, KaraokeSweep.CompletedWidth(g.Stops), 6);
        Assert.Equal(4, g.Stops.Count);              // single fill edge
    }

    [Theory]
    [InlineData(SweepDirection.Auto)]
    [InlineData(SweepDirection.LeftToRight)]
    [InlineData(SweepDirection.RightToLeft)]
    [InlineData(SweepDirection.CenterOut)]
    public void Stops_AtZeroHalfOne_CompleteMatchesFraction(SweepDirection direction)
    {
        foreach (var f in new[] { 0.0, 0.5, 1.0 })
        {
            var stops = KaraokeSweep.Stops(direction, f);
            Assert.Equal(0, stops[0].Offset);
            Assert.Equal(1, stops[^1].Offset);
            for (var i = 1; i < stops.Length; i++)
            {
                Assert.True(stops[i].Offset >= stops[i - 1].Offset);
            }

            Assert.Equal(f, KaraokeSweep.CompletedWidth(stops), 6);
        }
    }

    [Fact]
    public void Stops_Directions_HaveExpectedEdges()
    {
        var ltr = KaraokeSweep.Stops(SweepDirection.LeftToRight, 0.5);
        Assert.Equal(new[] { (0.0, true), (0.5, true), (0.5, false), (1.0, false) }, ltr);

        var rtl = KaraokeSweep.Stops(SweepDirection.RightToLeft, 0.5);
        Assert.Equal(new[] { (0.0, false), (0.5, false), (0.5, true), (1.0, true) }, rtl);

        var center = KaraokeSweep.Stops(SweepDirection.CenterOut, 0.5);
        Assert.Equal(new[] { (0.0, false), (0.25, false), (0.25, true), (0.75, true), (0.75, false), (1.0, false) }, center);
    }

    [Fact]
    public void Stops_ClampOutOfRangeAndNaN()
    {
        Assert.Equal(1, KaraokeSweep.CompletedWidth(KaraokeSweep.Stops(SweepDirection.LeftToRight, 3)), 6);
        Assert.Equal(0, KaraokeSweep.CompletedWidth(KaraokeSweep.Stops(SweepDirection.LeftToRight, -1)), 6);
        Assert.Equal(0, KaraokeSweep.CompletedWidth(KaraokeSweep.Stops(SweepDirection.CenterOut, double.NaN)), 6);
    }

    [Theory]
    [InlineData(TextAlign.Left, 0, 400)]
    [InlineData(TextAlign.Right, 600, 1000)]
    [InlineData(TextAlign.Center, 300, 700)]
    public void Build_InkSpanFollowsAlignment(TextAlign align, double start, double end)
    {
        var g = KaraokeSweep.Build(SweepDirection.LeftToRight, 0.5, 1000, 400, align);
        Assert.Equal(start, g.StartX, 6);
        Assert.Equal(end, g.EndX, 6);
    }

    [Fact]
    public void Build_InkWiderThanBox_IsClamped()
    {
        var g = KaraokeSweep.Build(SweepDirection.LeftToRight, 0.5, 500, 900, TextAlign.Center);
        Assert.Equal(0, g.StartX, 6);
        Assert.Equal(500, g.EndX, 6);
    }
}
