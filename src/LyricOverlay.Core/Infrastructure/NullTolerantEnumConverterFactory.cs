using System.Text.Json;
using System.Text.Json.Serialization;

namespace LyricOverlay.Core.Infrastructure;

/// <summary>
/// Reads enum config values as their names, case-insensitively. A null token — written
/// by older versions for fields like Alignment — yields the enum's zero value instead of
/// failing the whole load, so legacy configs never reset to defaults wholesale.
/// </summary>
public sealed class NullTolerantEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
        => typeToConvert.IsEnum;

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        => (JsonConverter)Activator.CreateInstance(
            typeof(NullTolerantEnumConverter<>).MakeGenericType(typeToConvert))!;

    private sealed class NullTolerantEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return default;
            }

            var value = reader.GetString();
            return value is not null && Enum.TryParse<T>(value, ignoreCase: true, out var parsed)
                ? parsed
                : default;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.ToString());
    }
}
