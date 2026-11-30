using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.YesPlayMusic.Mcp;

/// <summary>Where the YesPlayMusic 3.0 MCP server listens and how to authenticate.</summary>
/// <param name="Port">Listen port configured in YesPlayMusic 设置 → MCP (default 18888).</param>
/// <param name="Token">Bearer token, only needed when the server requires authentication.</param>
public sealed record McpConnectionSettings(int Port = 18888, string? Token = null)
{
    public Uri McpUri => new($"http://127.0.0.1:{Port}/mcp");

    public Uri HealthUri => new($"http://127.0.0.1:{Port}/health");
}

/// <summary>Result of a <c>tools/call</c> request, already unwrapped from MCP's text content.</summary>
public enum McpToolOutcome
{
    /// <summary>The tool ran and returned a JSON payload.</summary>
    Success,

    /// <summary>The server rejected the request with 401; configure a token.</summary>
    Unauthorized,

    /// <summary>The server is not running (connection refused, timeout, 404 for /health).</summary>
    Unavailable,

    /// <summary>The tool answered with <c>isError</c> (no music source, unknown tool, ...).</summary>
    ToolError,

    /// <summary>The response was not a valid JSON-RPC/MCP reply.</summary>
    ProtocolError,
}

/// <param name="Outcome">Transport/tool outcome.</param>
/// <param name="Payload">Parsed JSON returned by the tool; null on failure.</param>
/// <param name="Error">Server-provided error text, when any.</param>
public sealed record McpToolResult(McpToolOutcome Outcome, JsonElement? Payload, string? Error);

/// <summary>Health of the MCP HTTP endpoint, used to tell "old version" apart from "3.0 with MCP off".</summary>
public enum McpHealth
{
    /// <summary>GET /health returned the YesPlayMusic identity.</summary>
    Ok,

    /// <summary>Something answered, but not a YesPlayMusic MCP server.</summary>
    NotYesPlayMusic,

    /// <summary>Nothing is listening on the configured port.</summary>
    Unreachable,
}

/// <summary>
/// Minimal MCP Streamable HTTP client for YesPlayMusic 3.0. Implements the JSON-RPC
/// handshake (<c>initialize</c> + <c>Mcp-Session-Id</c>), re-initializes on the 404 the
/// server returns after a restart or a 30-minute idle expiry, and unwraps tool replies
/// (the payload arrives as a JSON string inside <c>content[0].text</c>). Requests carry
/// no Origin header, which the server accepts; a non-local Origin would be rejected.
/// </summary>
public sealed class YesPlayMusicMcpClient : IDisposable
{
    private const string ProtocolVersion = "2025-03-26";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(900);

    private readonly HttpClient _http;
    private readonly Func<McpConnectionSettings> _settings;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string? _sessionId;
    private bool _initialized;
    private McpConnectionSettings? _initializedWith;
    private int _nextRequestId;

    public YesPlayMusicMcpClient(HttpClient http, Func<McpConnectionSettings> settings)
    {
        _http = http;
        _settings = settings;
    }

    /// <summary>Whether this client currently holds a live, initialized MCP session.</summary>
    public bool IsConnected => _initialized && _sessionId is not null;

    /// <summary>GET /health. Unauthenticated by design, so it also works when a token is misconfigured.</summary>
    public async Task<McpHealth> ProbeHealthAsync(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(ProbeTimeout);
        try
        {
            using var response = await _http.GetAsync(_settings().HealthUri, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return McpHealth.Unreachable;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return JsonHelpers.GetBool(root, "ok") && JsonHelpers.GetString(root, "app") == "yesplaymusic"
                ? McpHealth.Ok
                : McpHealth.NotYesPlayMusic;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return McpHealth.Unreachable;
        }
        catch (HttpRequestException)
        {
            return McpHealth.Unreachable;
        }
        catch (JsonException)
        {
            return McpHealth.NotYesPlayMusic;
        }
    }

    /// <summary>
    /// Calls one MCP tool and returns its unwrapped JSON payload. Serialized internally:
    /// concurrent callers (poll loop and lyric resolution) share one session safely.
    /// </summary>
    public async Task<McpToolResult> CallToolAsync(
        string name,
        IReadOnlyDictionary<string, object?>? arguments,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Port/token edits in the editor take effect immediately; a session created for the
            // old endpoint must not be sent to the new one.
            if (_initialized && _initializedWith != _settings())
            {
                ResetSession();
            }

            var init = await EnsureInitializedAsync(cancellationToken);
            if (init is not null)
            {
                return init;
            }

            var result = await SendToolCallAsync(name, arguments, cancellationToken);
            if (result.Outcome != McpToolOutcome.Unavailable || _sessionId is null)
            {
                return result;
            }

            // A 404 is how the server reports a restarted app or an expired session.
            ResetSession();
            var reinit = await EnsureInitializedAsync(cancellationToken);
            return reinit ?? await SendToolCallAsync(name, arguments, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<McpToolResult?> EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return null;
        }

        var settings = _settings();
        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = NextId(),
            method = "initialize",
            @params = new
            {
                protocolVersion = ProtocolVersion,
                capabilities = new { },
                clientInfo = new { name = "LyricOverlay", version = "1.0" },
            },
        });

        using var request = CreateRequest(settings, body);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.SendAsync(request, cts.Token);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new McpToolResult(McpToolOutcome.Unauthorized, null, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new McpToolResult(McpToolOutcome.Unavailable, null, null);
            }

            if (response.Headers.TryGetValues("Mcp-Session-Id", out var values))
            {
                _sessionId = values.FirstOrDefault();
            }

            _initialized = true;
            _initializedWith = settings;
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new McpToolResult(McpToolOutcome.Unavailable, null, null);
        }
        catch (HttpRequestException)
        {
            return new McpToolResult(McpToolOutcome.Unavailable, null, null);
        }
    }

    private async Task<McpToolResult> SendToolCallAsync(
        string name,
        IReadOnlyDictionary<string, object?>? arguments,
        CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = NextId(),
            method = "tools/call",
            @params = new
            {
                name,
                arguments = arguments ?? new Dictionary<string, object?>(),
            },
        });

        using var request = CreateRequest(_settings(), body);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.SendAsync(request, cts.Token);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new McpToolResult(McpToolOutcome.Unauthorized, null, null);
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return new McpToolResult(McpToolOutcome.Unavailable, null, "session not found");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new McpToolResult(McpToolOutcome.Unavailable, null, null);
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            return Unwrap(json);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new McpToolResult(McpToolOutcome.Unavailable, null, null);
        }
        catch (HttpRequestException)
        {
            return new McpToolResult(McpToolOutcome.Unavailable, null, null);
        }
        catch (JsonException)
        {
            return new McpToolResult(McpToolOutcome.ProtocolError, null, null);
        }
    }

    private static McpToolResult Unwrap(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new McpToolResult(McpToolOutcome.ProtocolError, null, null);
        }

        if (JsonHelpers.GetObject(root, "error") is { } error)
        {
            return new McpToolResult(
                McpToolOutcome.ProtocolError, null, JsonHelpers.GetString(error, "message"));
        }

        if (JsonHelpers.GetObject(root, "result") is not { } result)
        {
            return new McpToolResult(McpToolOutcome.ProtocolError, null, null);
        }

        var isError = JsonHelpers.GetBool(result, "isError");
        var content = JsonHelpers.GetArray(result, "content");
        string? text = null;
        if (content is not null)
        {
            foreach (var item in content.Value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object && JsonHelpers.GetString(item, "text") is { } value)
                {
                    text = value;
                    break;
                }
            }
        }

        if (isError)
        {
            return new McpToolResult(McpToolOutcome.ToolError, null, text);
        }

        if (string.IsNullOrEmpty(text))
        {
            return new McpToolResult(McpToolOutcome.ProtocolError, null, null);
        }

        try
        {
            using var payload = JsonDocument.Parse(text);
            return new McpToolResult(McpToolOutcome.Success, payload.RootElement.Clone(), null);
        }
        catch (JsonException)
        {
            return new McpToolResult(McpToolOutcome.ProtocolError, null, text);
        }
    }

    private HttpRequestMessage CreateRequest(McpConnectionSettings settings, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, settings.McpUri)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrEmpty(_sessionId))
        {
            request.Headers.TryAddWithoutValidation("Mcp-Session-Id", _sessionId);
        }

        if (!string.IsNullOrWhiteSpace(settings.Token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token.Trim());
        }

        return request;
    }

    private int NextId() => Interlocked.Increment(ref _nextRequestId);

    private void ResetSession()
    {
        _sessionId = null;
        _initialized = false;
        _initializedWith = null;
    }

    public void Dispose() => _gate.Dispose();
}