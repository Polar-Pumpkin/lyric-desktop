using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LyricOverlay.Core.Infrastructure;

namespace LyricOverlay.Core.Config;

/// <summary>JSON (de)serialization of the v3 config. Unknown enum values fall back to defaults;
/// elements of unknown type round-trip unchanged.</summary>
public static class ConfigSerializer
{
    public static readonly JsonSerializerOptions Options = CreateOptions(includeElementConverter: true);

    private static readonly JsonSerializerOptions PlainOptions = CreateOptions(includeElementConverter: false);

    public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, Options);

    /// <summary>Parses a v3 config. Throws <see cref="JsonException"/> on malformed JSON.</summary>
    public static AppConfig Deserialize(string json)
        => JsonSerializer.Deserialize<AppConfig>(json, Options) ?? throw new JsonException("配置文件为空");

    public static Element CloneElement(Element element)
        => JsonSerializer.Deserialize<Element>(JsonSerializer.Serialize(element, Options), Options)!;

    public static T Clone<T>(T value)
        => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options)!;

    private static JsonSerializerOptions CreateOptions(bool includeElementConverter)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new NullTolerantEnumConverterFactory());
        if (includeElementConverter)
        {
            options.Converters.Add(new ElementConverter());
        }

        return options;
    }

    /// <summary>Element JSON: common fields plus a <c>Props</c> object whose shape depends on <c>Type</c>.</summary>
    private sealed class ElementConverter : JsonConverter<Element>
    {
        public override Element? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var node = JsonNode.Parse(ref reader);
            if (node is not JsonObject obj)
            {
                return null;
            }

            var element = new Element();
            var typeNode = Get(obj, "Type");
            element.Type = typeNode is JsonValue tv && tv.TryGetValue<string>(out var typeName)
                && Enum.TryParse<ElementType>(typeName, ignoreCase: true, out var parsed)
                ? parsed
                : ElementType.Unknown;

            element.Id = Read<string>(obj, "Id") ?? "";
            element.Name = Read<string>(obj, "Name") ?? "";
            element.Visible = Read<bool?>(obj, "Visible") ?? true;
            element.Opacity = Read<double?>(obj, "Opacity") ?? 1.0;
            element.Frame = Read<Frame>(obj, "Frame") ?? new Frame();
            element.Dynamics = Read<ElementDynamics>(obj, "Dynamics") ?? new ElementDynamics();

            if (element.Type == ElementType.Unknown)
            {
                element.UnknownJson = obj;
                return element;
            }

            var propsType = ElementCatalog.PropsType(element.Type);
            var propsNode = Get(obj, "Props");
            element.Props = propsNode is JsonObject
                ? (ElementProps?)propsNode.Deserialize(propsType, PlainOptions) ?? ElementCatalog.CreateProps(element.Type)
                : ElementCatalog.CreateProps(element.Type);
            return element;
        }

        public override void Write(Utf8JsonWriter writer, Element value, JsonSerializerOptions options)
        {
            if (value.UnknownJson is not null)
            {
                // Keep everything we don't understand, but reflect edits to the common fields.
                var copy = (JsonObject)value.UnknownJson.DeepClone();
                copy["Id"] = value.Id;
                copy["Name"] = value.Name;
                copy["Visible"] = value.Visible;
                copy["Opacity"] = value.Opacity;
                copy["Frame"] = JsonSerializer.SerializeToNode(value.Frame, PlainOptions);
                copy["Dynamics"] = JsonSerializer.SerializeToNode(value.Dynamics, PlainOptions);
                copy.WriteTo(writer, options);
                return;
            }

            writer.WriteStartObject();
            writer.WriteString("Id", value.Id);
            writer.WriteString("Type", value.Type.ToString());
            writer.WriteString("Name", value.Name);
            writer.WriteBoolean("Visible", value.Visible);
            writer.WritePropertyName("Frame");
            JsonSerializer.Serialize(writer, value.Frame, PlainOptions);
            writer.WriteNumber("Opacity", value.Opacity);
            writer.WritePropertyName("Dynamics");
            JsonSerializer.Serialize(writer, value.Dynamics, PlainOptions);
            writer.WritePropertyName("Props");
            JsonSerializer.Serialize(writer, value.Props, value.Props.GetType(), PlainOptions);
            writer.WriteEndObject();
        }

        private static JsonNode? Get(JsonObject obj, string name)
        {
            foreach (var (key, val) in obj)
            {
                if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return val;
                }
            }

            return null;
        }

        private static T? Read<T>(JsonObject obj, string name)
        {
            var node = Get(obj, name);
            if (node is null)
            {
                return default;
            }

            try
            {
                return node.Deserialize<T>(PlainOptions);
            }
            catch (JsonException)
            {
                return default;
            }
            catch (InvalidOperationException)
            {
                return default;
            }
        }
    }
}
