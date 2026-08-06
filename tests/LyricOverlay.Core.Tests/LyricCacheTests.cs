using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.Core.Tests;

public sealed class LyricCacheTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 8, 6, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromDays(30);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lyric-overlay-tests", Guid.NewGuid().ToString("N"));
    private readonly LyricCache _cache;

    public LyricCacheTests()
    {
        Directory.CreateDirectory(_dir);
        _cache = new LyricCache(_dir, DefaultTtl);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void TryGet_MissingEntry_ReturnsNull()
    {
        Assert.Null(_cache.TryGet("123", Now));
    }

    [Fact]
    public void SaveThenTryGet_RoundTripsAllFields()
    {
        _cache.Save(new CachedLyric
        {
            TrackId = "123",
            Source = "netease",
            LrcText = "[00:10.00]text",
            TranslationText = "[00:10.00]trans",
            FetchedAtUtc = Now,
        });

        var entry = _cache.TryGet("123", Now.AddDays(1));

        Assert.NotNull(entry);
        Assert.Equal("123", entry.TrackId);
        Assert.Equal("netease", entry.Source);
        Assert.Equal("[00:10.00]text", entry.LrcText);
        Assert.Equal("[00:10.00]trans", entry.TranslationText);
        Assert.Equal(Now, entry.FetchedAtUtc);
    }

    [Fact]
    public void SaveThenTryGet_EmptyLyricsEntry_RoundTrips()
    {
        _cache.Save(new CachedLyric { TrackId = "99", Source = "netease", FetchedAtUtc = Now });

        var entry = _cache.TryGet("99", Now);

        Assert.NotNull(entry);
        Assert.Equal("", entry.LrcText);
        Assert.Equal("", entry.TranslationText);
    }

    [Fact]
    public void TryGet_ExpiredEntry_ReturnsNull()
    {
        _cache.Save(new CachedLyric { TrackId = "123", Source = "netease", FetchedAtUtc = Now });

        Assert.Null(_cache.TryGet("123", Now + DefaultTtl + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void TryGet_EntryAtExactTtlBoundary_StillValid()
    {
        _cache.Save(new CachedLyric { TrackId = "123", Source = "netease", FetchedAtUtc = Now });

        Assert.NotNull(_cache.TryGet("123", Now + DefaultTtl));
    }

    [Fact]
    public void TryGet_CorruptEntryFile_ReturnsNull()
    {
        File.WriteAllText(Path.Combine(_dir, "123.json"), "{ not json");

        Assert.Null(_cache.TryGet("123", Now));
    }

    [Fact]
    public void Save_ThenSaveAgain_OverwritesPreviousEntry()
    {
        _cache.Save(new CachedLyric { TrackId = "123", Source = "netease", LrcText = "v1", FetchedAtUtc = Now });
        _cache.Save(new CachedLyric { TrackId = "123", Source = "netease", LrcText = "v2", FetchedAtUtc = Now });

        var entry = _cache.TryGet("123", Now);

        Assert.NotNull(entry);
        Assert.Equal("v2", entry.LrcText);
    }

    [Fact]
    public void Save_TrackIdWithInvalidFilenameCharacters_StillRoundTrips()
    {
        const string trackId = "a/b\\c:d*?\"<>|";

        _cache.Save(new CachedLyric { TrackId = trackId, Source = "netease", FetchedAtUtc = Now });
        var entry = _cache.TryGet(trackId, Now);

        Assert.NotNull(entry);
        Assert.Equal(trackId, entry.TrackId);
    }

    [Fact]
    public void SaveManualThenTryGetManual_RoundTrips()
    {
        _cache.SaveManual(new CachedLyric
        {
            TrackId = "123",
            Source = "manual",
            LrcText = "[00:10.00]text",
            FetchedAtUtc = Now,
        });

        var entry = _cache.TryGetManual("123");

        Assert.NotNull(entry);
        Assert.Equal("manual", entry.Source);
        Assert.Equal("[00:10.00]text", entry.LrcText);
    }

    [Fact]
    public void TryGetManual_MissingEntry_ReturnsNull()
    {
        Assert.Null(_cache.TryGetManual("123"));
    }

    [Fact]
    public void TryGetManual_ExpiredManualEntry_StillValid()
    {
        _cache.SaveManual(new CachedLyric { TrackId = "123", Source = "manual", FetchedAtUtc = Now });

        Assert.NotNull(_cache.TryGetManual("123"));
    }

    [Fact]
    public void ManualEntry_DoesNotShowUpAsAutoEntry()
    {
        _cache.SaveManual(new CachedLyric { TrackId = "123", Source = "manual", LrcText = "x", FetchedAtUtc = Now });

        Assert.Null(_cache.TryGet("123", Now));
    }

    [Fact]
    public void AutoEntry_DoesNotShowUpAsManualEntry()
    {
        _cache.Save(new CachedLyric { TrackId = "123", Source = "netease", LrcText = "x", FetchedAtUtc = Now });

        Assert.Null(_cache.TryGetManual("123"));
    }
}
