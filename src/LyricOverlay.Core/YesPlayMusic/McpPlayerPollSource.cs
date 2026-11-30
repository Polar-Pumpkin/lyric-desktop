using System.Text.Json;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.YesPlayMusic.Mcp;

namespace LyricOverlay.Core.YesPlayMusic;

/// <summary>
/// Polls YesPlayMusic 3.0 through its MCP server (<c>get_now_playing</c>). The snapshot is
/// richer than the legacy API: position and duration are already seconds, <c>playing</c> is
/// explicit, and tracks carry a <c>source</c> that must prefix the id (ids are only unique
/// within one provider). Stock 3.0.0 exposes no cover URL; <see cref="PlayerPoll.PicUrl"/> is
/// read opportunistically from <c>track.imageUrl</c> so an upstream addition needs no change here.
/// </summary>
public sealed class McpPlayerPollSource : IPlayerPollSource
{
    private readonly YesPlayMusicMcpClient _client;

    public McpPlayerPollSource(YesPlayMusicMcpClient client) => _client = client;

    /// <inheritdoc />
    public PlayerSourceStatus Status { get; private set; } = PlayerSourceStatus.NotRunning;

    /// <inheritdoc />
    public PlayerScales Scales => PlayerScales.Mcp;

    public async Task<PlayerPoll?> GetPlayerAsync(CancellationToken cancellationToken)
    {
        var result = await _client.CallToolAsync("get_now_playing", null, cancellationToken);
        switch (result.Outcome)
        {
            case McpToolOutcome.Unauthorized:
                Status = PlayerSourceStatus.Unauthorized;
                return null;
            case McpToolOutcome.Success when result.Payload is { } payload:
                Status = PlayerSourceStatus.Connected;
                return Map(payload);
            case McpToolOutcome.ToolError:
                Status = PlayerSourceStatus.Error;
                return null;
            default:
                Status = PlayerSourceStatus.NotRunning;
                return null;
        }
    }

    private static PlayerPoll Map(JsonElement snapshot)
    {
        var playing = JsonHelpers.GetBool(snapshot, "playing");
        var track = JsonHelpers.GetObject(snapshot, "track");
        if (track is not { } info)
        {
            return new PlayerPoll(null, "", Array.Empty<string>(), null, 0, 0, playing);
        }

        var id = ReadId(info, "id");
        // YesPlayMusic always serializes a track object; when nothing is playing it is empty
        // (no id), so treat a blank id as "no track" rather than an empty current track.
        if (string.IsNullOrWhiteSpace(id))
        {
            return new PlayerPoll(null, "", Array.Empty<string>(), null, 0, 0, playing);
        }

        var source = JsonHelpers.GetString(info, "source");
        if (string.IsNullOrWhiteSpace(source))
        {
            source = null;
        }

        var artist = JsonHelpers.GetString(info, "artist");
        var title = JsonHelpers.GetString(info, "title") ?? "";
        var duration = JsonHelpers.ReadNumeric(snapshot, "duration");
        if (duration <= 0)
        {
            duration = JsonHelpers.ReadNumeric(info, "duration");
        }

        var position = JsonHelpers.ReadNumeric(snapshot, "position");
        // 3.0.0 does not emit a cover URL yet (upstream PR pending); read it opportunistically
        // so a fork/server that adds "imageUrl" needs no client update.
        var picUrl = JsonHelpers.GetString(info, "imageUrl");
        return new PlayerPoll(
            id,
            title,
            string.IsNullOrWhiteSpace(artist) ? Array.Empty<string>() : new[] { artist },
            picUrl,
            position,
            duration,
            playing,
            source);
    }

    private static string? ReadId(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element))
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.ToString(),
            _ => null,
        };
    }
}