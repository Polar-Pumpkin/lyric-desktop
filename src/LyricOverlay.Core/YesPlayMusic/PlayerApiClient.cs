using System.Globalization;
using System.Text.Json;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>
/// Client for the YesPlayMusic local API (<c>GET /player</c> on
/// <see cref="DefaultBaseAddress"/>). A failed request means YesPlayMusic is not
/// running and yields null; a successful response with no current track yields a
/// poll with a null <see cref="PlayerPoll.TrackId"/>. The HttpClient is provided by
/// <see cref="HttpClientFactory"/> (base address + timeout applied there once).
/// </summary>
public sealed class PlayerApiClient : IPlayerPollSource
{
    public const string DefaultBaseAddress = "http://127.0.0.1:27232";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http;

    public PlayerApiClient(HttpClient http) => _http = http;

    /// <inheritdoc />
    public PlayerSourceStatus Status { get; private set; } = PlayerSourceStatus.NotRunning;

    /// <inheritdoc />
    public PlayerScales Scales => PlayerScales.LegacyApi;

    public async Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.GetAsync("/player", cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                Status = PlayerSourceStatus.NotRunning;
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            var poll = Parse(json);
            Status = poll is null ? PlayerSourceStatus.Error : PlayerSourceStatus.Connected;
            return poll;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Status = PlayerSourceStatus.NotRunning;
            return null;
        }
        catch (HttpRequestException)
        {
            Status = PlayerSourceStatus.NotRunning;
            return null;
        }
        catch (JsonException)
        {
            Status = PlayerSourceStatus.Error;
            return null;
        }
    }

    private static PlayerPoll? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var track = JsonHelpers.GetObject(root, "currentTrack");
        if (track is null)
        {
            return new PlayerPoll(null, "", Array.Empty<string>(), null, 0);
        }

        var trackElement = track.Value;
        var id = ReadTrackId(trackElement);
        var title = JsonHelpers.GetString(trackElement, "name") ?? JsonHelpers.GetString(trackElement, "title") ?? "";
        var artists = ReadArtists(trackElement);
        var album = JsonHelpers.GetObject(trackElement, "al") ?? JsonHelpers.GetObject(trackElement, "album");
        var picUrl = album is null ? null : JsonHelpers.GetString(album.Value, "picUrl");
        var positionRaw = JsonHelpers.ReadNumeric(root, "progress");
        var durationRaw = ReadDuration(trackElement);
        return new PlayerPoll(id, title, artists, picUrl, positionRaw, durationRaw);
    }

    private static string? ReadTrackId(JsonElement track)
    {
        if (!track.TryGetProperty("id", out var id))
        {
            return null;
        }

        return id.ValueKind switch
        {
            JsonValueKind.Number => id.TryGetInt64(out var numeric) ? numeric.ToString(CultureInfo.InvariantCulture) : null,
            JsonValueKind.String => id.GetString(),
            _ => null,
        };
    }

    private static IReadOnlyList<string> ReadArtists(JsonElement track)
    {
        var artists = new List<string>();
        var artistsElement = JsonHelpers.GetArray(track, "ar") ?? JsonHelpers.GetArray(track, "artists");
        if (artistsElement is not null)
        {
            foreach (var artist in artistsElement.Value.EnumerateArray())
            {
                if (artist.ValueKind == JsonValueKind.String)
                {
                    var name = artist.GetString();
                    if (!string.IsNullOrEmpty(name))
                    {
                        artists.Add(name);
                    }
                }
                else if (artist.ValueKind == JsonValueKind.Object)
                {
                    var name = JsonHelpers.GetString(artist, "name");
                    if (!string.IsNullOrEmpty(name))
                    {
                        artists.Add(name);
                    }
                }
            }
        }

        if (artists.Count == 0)
        {
            var fallback = JsonHelpers.GetString(track, "artist");
            if (!string.IsNullOrEmpty(fallback))
            {
                artists.Add(fallback);
            }
        }

        return artists;
    }

    private static double ReadDuration(JsonElement track)
    {
        var dt = JsonHelpers.ReadNumeric(track, "dt");
        var duration = JsonHelpers.ReadNumeric(track, "duration");
        return dt != 0 ? dt : duration;
    }
}
