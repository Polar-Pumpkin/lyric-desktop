using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Infrastructure;

/// <summary>
/// (de)serializes element configs to the legacy flat JSON shape: one object per element
/// whose "Type" field (the type's enum name) picks the concrete config class. Unknown or
/// missing type names fall back to the base class so hand-edited files never fail the
/// whole load — the element is preserved, just not rendered. Writes only the fields the
/// concrete type actually owns, so a saved element never carries parameters of other
/// types. Reads are order-agnostic, so files written before this refactor load as-is.
/// </summary>
public sealed class ElementConfigConverter : JsonConverter<ElementConfig>
{
    /// <summary>
    /// Options for deserializing the base fallback: the same options minus this converter,
    /// so an unrecognized-type element deserializes as a plain <see cref="ElementConfig"/>
    /// instead of re-entering this converter forever.
    /// </summary>
    private static readonly JsonSerializerOptions FallbackOptions = BuildFallbackOptions();

    public override ElementConfig? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        string? typeName = null;
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name.Equals("Type", StringComparison.OrdinalIgnoreCase))
            {
                typeName = property.Value.GetString();
                break;
            }
        }

        var target = TypeFor(typeName);
        return (ElementConfig?)root.Deserialize(
            target,
            target == typeof(ElementConfig) ? FallbackOptions : options);
    }

    public override void Write(Utf8JsonWriter writer, ElementConfig value, JsonSerializerOptions options)
    {
        var node = JsonSerializer.SerializeToNode(
                value,
                value.GetType(),
                value.GetType() == typeof(ElementConfig) ? FallbackOptions : options) as JsonObject
            ?? throw new InvalidOperationException(
                $"Cannot serialize element config {value.GetType().Name} as a JSON object.");
        var obj = new JsonObject { ["Type"] = JsonValue.Create(TypeNameFor(value)) };
        foreach (var property in node)
        {
            obj.Add(property.Key, property.Value?.DeepClone());
        }

        obj.WriteTo(writer);
    }

    private static Type TypeFor(string? typeName) => (typeName ?? "").ToLowerInvariant() switch
    {
        "cover" => typeof(CoverConfig),
        "titleartist" => typeof(TitleArtistConfig),
        "progress" => typeof(ProgressConfig),
        "verticallyrics" => typeof(VerticalLyricsConfig),
        "karaokeline" => typeof(KaraokeLineConfig),
        "volume" => typeof(VolumeConfig),
        "spectrum" => typeof(SpectrumConfig),
        _ => typeof(ElementConfig),
    };

    private static JsonSerializerOptions BuildFallbackOptions()
    {
        var copy = new JsonSerializerOptions(JsonDefaults.Options);
        for (var i = copy.Converters.Count - 1; i >= 0; i--)
        {
            if (copy.Converters[i] is ElementConfigConverter)
            {
                copy.Converters.RemoveAt(i);
            }
        }

        return copy;
    }

    private static string TypeNameFor(ElementConfig value) => value.Kind switch
    {
        ElementType.Cover => "Cover",
        ElementType.TitleArtist => "TitleArtist",
        ElementType.Progress => "Progress",
        ElementType.VerticalLyrics => "VerticalLyrics",
        ElementType.KaraokeLine => "KaraokeLine",
        ElementType.Volume => "Volume",
        ElementType.Spectrum => "Spectrum",
        _ => "Unknown",
    };
}
