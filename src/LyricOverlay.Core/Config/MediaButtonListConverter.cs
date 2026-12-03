using System.Text.Json;
using System.Text.Json.Serialization;

namespace LyricOverlay.Core.Config;

/// <summary>
/// Reads the 媒体按钮 list by name, case-insensitively, dropping entries this version does not know
/// (newer kinds, numbers, objects) instead of coercing them to <see cref="MediaButtonKind.Previous"/>
/// the way the general enum converter would. Order of the known entries is kept.
/// </summary>
public sealed class MediaButtonListConverter : JsonConverter<List<MediaButtonKind>>
{
    public override List<MediaButtonKind>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return new MediaControlsProps().Buttons;
        }

        var list = new List<MediaButtonKind>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var name = reader.GetString();
                if (name is not null && Enum.TryParse<MediaButtonKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind))
                {
                    list.Add(kind);
                }
            }
            else
            {
                reader.Skip();
            }
        }

        return list;
    }

    public override void Write(Utf8JsonWriter writer, List<MediaButtonKind> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var kind in value)
        {
            writer.WriteStringValue(kind.ToString());
        }

        writer.WriteEndArray();
    }
}
