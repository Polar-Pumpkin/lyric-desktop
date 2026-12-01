using System.Text.Json;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Playback.Mcp;

namespace LyricOverlay.Core.Lyrics;

/// <summary>
/// Fetches synced lyrics through YesPlayMusic 3.0's <c>get_lyrics</c> MCP tool, which serves
/// the provider's own lyrics (or a translation) for the active track. Only applies to tracks
/// carrying a <see cref="LyricsTrack.Source"/> from MCP; legacy tracks get
/// <see cref="LyricsFetchStatus.NotApplicable"/> so they fall through to the old chain.
/// </summary>
public sealed class YesPlayMusicMcpLyricsClient : ILyricsClient
{
    private readonly YesPlayMusicMcpClient _client;

    public YesPlayMusicMcpLyricsClient(YesPlayMusicMcpClient client) => _client = client;

    public async Task<LyricsFetchResult> GetLyricsAsync(LyricsTrack track, CancellationToken cancellationToken)
    {
        if (track.Source is null)
        {
            return LyricsFetchResult.NotApplicable;
        }

        var arguments = new Dictionary<string, object?>
        {
            ["source"] = track.Source,
            ["id"] = track.TrackId,
            ["format"] = "lrc",
        };

        var result = await _client.CallToolAsync("get_lyrics", arguments, cancellationToken);
        switch (result.Outcome)
        {
            case McpToolOutcome.Success when result.Payload is { } payload:
                return Parse(payload);
            case McpToolOutcome.Unauthorized:
            case McpToolOutcome.Unavailable:
            case McpToolOutcome.ToolError:
            case McpToolOutcome.ProtocolError:
            default:
                return LyricsFetchResult.Failed;
        }
    }

    private static LyricsFetchResult Parse(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
        {
            return LyricsFetchResult.Failed;
        }

        // get_lyrics returns {source, id, lrc, translation?, romanization?} and has no "ok" field; only an
        // explicit false (some tools/add-ons use it) means "no lyrics".
        if (payload.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False)
        {
            return LyricsFetchResult.NoLyrics;
        }

        var lrc = JsonHelpers.GetString(payload, "lrc");
        if (string.IsNullOrEmpty(lrc))
        {
            return LyricsFetchResult.NoLyrics;
        }

        var translation = JsonHelpers.GetString(payload, "translation") ?? "";
        var romanization = JsonHelpers.GetString(payload, "romanization")
            ?? JsonHelpers.GetString(payload, "romalrc")
            ?? "";
        return LyricsFetchResult.Found(lrc, translation, romanization);
    }
}
