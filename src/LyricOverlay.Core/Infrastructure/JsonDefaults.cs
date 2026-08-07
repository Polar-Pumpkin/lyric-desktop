using System.Text.Json;

namespace LyricOverlay.Core.Infrastructure;

/// <summary>Shared JSON serializer options for persisted files (config and lyric cache).</summary>
internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new NullTolerantEnumConverterFactory(),
            new ElementConfigConverter(),
        },
    };
}
