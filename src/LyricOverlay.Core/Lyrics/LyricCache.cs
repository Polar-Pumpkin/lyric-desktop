using System.Text.Json;
using System.Text.Json.Serialization;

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
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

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

        return utcNow - entry.FetchedAtUtc <= _ttl ? entry : null;
    }

    public void Save(CachedLyric entry) => Write(FilePathFor(_directory, entry.TrackId), entry);

    /// <summary>Manual entries never expire.</summary>
    public CachedLyric? TryGetManual(string trackId) => Read(FilePathFor(_manualDirectory, trackId));

    public void SaveManual(CachedLyric entry) => Write(FilePathFor(_manualDirectory, entry.TrackId), entry);

    private static CachedLyric? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            var entry = JsonSerializer.Deserialize<CachedLyric>(json, JsonOptions);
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
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(entry, JsonOptions);
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    private static string FilePathFor(string directory, string trackId)
    {
        var sanitized = string.Concat(trackId.Select(c => InvalidFileNameChars.Contains(c) ? '_' : c));
        return Path.Combine(directory, sanitized + ".json");
    }
}
