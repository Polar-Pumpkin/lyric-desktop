using System.Globalization;
using System.Text.Json;

namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>
/// Client for the YesPlayMusic local API (<c>GET /player</c> on
/// <see cref="DefaultBaseAddress"/>). A failed request means YesPlayMusic is not
/// running and yields null; a successful response with no current track yields a
/// poll with a null <see cref="PlayerPoll.TrackId"/>.
/// </summary>
public sealed class PlayerApiClient
{
    public const string DefaultBaseAddress = "http://127.0.0.1:27232";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http;

    public PlayerApiClient(HttpClient http)
    {
        _http = http;
        _http.BaseAddress ??= new Uri(DefaultBaseAddress);
        if (_http.Timeout == Timeout.InfiniteTimeSpan)
        {
            _http.Timeout = TimeSpan.FromSeconds(10);
        }
    }

    public async Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.GetAsync("/player", cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            return Parse(json);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (JsonException)
        {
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

        var track = GetObject(root, "currentTrack");
        if (track is null)
        {
            return new PlayerPoll(null, "", Array.Empty<string>(), null, null, 0);
        }

        var trackElement = track.Value;
        var id = ReadTrackId(trackElement);
        var title = GetString(trackElement, "name") ?? GetString(trackElement, "title") ?? "";
        var artists = ReadArtists(trackElement);
        var album = GetObject(trackElement, "al") ?? GetObject(trackElement, "album");
        var albumName = album is null ? null : GetString(album.Value, "name");
        var picUrl = album is null ? null : GetString(album.Value, "picUrl");
        var positionRaw = ReadPosition(root);
        var durationRaw = ReadDuration(trackElement);
        return new PlayerPoll(id, title, artists, albumName, picUrl, positionRaw, durationRaw);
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
        var artistsElement = ReadArray(track, "ar") ?? ReadArray(track, "artists");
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
                    var name = GetString(artist, "name");
                    if (!string.IsNullOrEmpty(name))
                    {
                        artists.Add(name);
                    }
                }
            }
        }

        if (artists.Count == 0)
        {
            var fallback = GetString(track, "artist");
            if (!string.IsNullOrEmpty(fallback))
            {
                artists.Add(fallback);
            }
        }

        return artists;
    }

    private static JsonElement? ReadArray(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Array
            ? element
            : null;

    private static double ReadPosition(JsonElement root)
        => ReadNumeric(root, "progress");

    private static double ReadDuration(JsonElement track)
    {
        var dt = ReadNumeric(track, "dt");
        var duration = ReadNumeric(track, "duration");
        return dt != 0 ? dt : duration;
    }

    private static double ReadNumeric(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element))
        {
            return 0;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDouble(out var numeric) ? numeric : 0,
            JsonValueKind.String => double.TryParse(
                element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0,
        };
    }

    private static JsonElement? GetObject(JsonElement parent, string propertyName)
    {
        if (parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Object)
        {
            return element;
        }

        return null;
    }

    private static string? GetString(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;
}
