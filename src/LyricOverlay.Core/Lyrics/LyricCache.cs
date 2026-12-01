using System.Text.Json;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.Lyrics;

/// <summary>A cached lyrics entry for one track, persisted per track as a JSON file.</summary>
public sealed record CachedLyric
{
    /// <summary>Track id the entry belongs to.</summary>
    public required string TrackId { get; init; }

    /// <summary>Source the lyrics came from (e.g. "netease").</summary>
    public string Source { get; init; } = "";

    /// <summary>Primary LRC text; empty when the track is known to have no lyrics.</summary>
    public string LrcText { get; init; } = "";

    /// <summary>Translation LRC text; empty when unavailable.</summary>
    public string TranslationText { get; init; } = "";

    /// <summary>Romanization LRC text; empty when unavailable.</summary>
    public string RomanizationText { get; init; } = "";

    /// <summary>
    /// Cache format version. Fetched entries below <see cref="LyricCache.CurrentVersion"/>
    /// predate a field (e.g. romanization) and are treated as misses so they get refetched.
    /// </summary>
    public int Version { get; init; }

    /// <summary>Time the entry was written, used for expiry.</summary>
    public DateTime FetchedAtUtc { get; init; }
}

/// <summary>
/// Persistent per-track lyrics cache. Entries are JSON files named by track id (invalid
/// filename characters sanitized). Expired, missing, or corrupt entries yield null.
/// Manual entries live in a separate directory and never expire: they are user-provided
/// lyrics that must survive until the user replaces them.
/// </summary>
public sealed class LyricCache
{
    /// <summary>2: adds <see cref="CachedLyric.RomanizationText"/>.</summary>
    public const int CurrentVersion = 2;

    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private readonly string _directory;
    private readonly string _manualDirectory;
    private readonly TimeSpan _ttl;

    public LyricCache(string directory, TimeSpan ttl)
    {
        _directory = directory;
        _manualDirectory = Path.Combine(directory, "manual");
        _ttl = ttl;
    }

    public CachedLyric? TryGet(string trackId, DateTime utcNow)
    {
        var entry = Read(FilePathFor(_directory, trackId));
        if (entry is null)
        {
            return null;
        }

        return entry.Version >= CurrentVersion && utcNow - entry.FetchedAtUtc <= _ttl ? entry : null;
    }

    public void Save(CachedLyric entry)
        => Write(FilePathFor(_directory, entry.TrackId), entry with { Version = CurrentVersion });

    /// <summary>Manual entries never expire.</summary>
    public CachedLyric? TryGetManual(string trackId) => Read(FilePathFor(_manualDirectory, trackId));

    public void SaveManual(CachedLyric entry)
        => Write(FilePathFor(_manualDirectory, entry.TrackId), entry with { Version = CurrentVersion });

    private static CachedLyric? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            var entry = JsonSerializer.Deserialize<CachedLyric>(json, JsonDefaults.Options);
            if (entry is null || string.IsNullOrEmpty(entry.TrackId))
            {
                return null;
            }

            return entry;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            return null;
        }
    }

    private static void Write(string path, CachedLyric entry)
    {
        var json = JsonSerializer.Serialize(entry, JsonDefaults.Options);
        AtomicFileWriter.Write(path, json);
    }

    private static string FilePathFor(string directory, string trackId)
    {
        var sanitized = string.Concat(trackId.Select(c => InvalidFileNameChars.Contains(c) ? '_' : c));
        return Path.Combine(directory, sanitized + ".json");
    }
}
