using System.Text.Json;

namespace LyricOverlay.Core.Infrastructure;

/// <summary>
/// Tolerant JSON element readers shared by the API clients. Every read treats a
/// missing property, a wrong value kind, or an unparsable value the same way:
/// default / null — never throws.
/// </summary>
internal static class JsonHelpers
{
    public static string? GetString(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    public static bool GetBool(JsonElement parent, string propertyName)
        => parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.True;

    public static bool TryGetInt(JsonElement parent, string propertyName, out int value)
    {
        if (parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt32(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Reads a number that may also be a numeric string (0 when absent or unparsable).</summary>
    public static double ReadNumeric(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var element))
        {
            return 0;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDouble(out var numeric) ? numeric : 0,
            JsonValueKind.String => double.TryParse(
                element.GetString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0,
        };
    }

    public static JsonElement? GetObject(JsonElement parent, string propertyName)
    {
        if (parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Object)
        {
            return element;
        }

        return null;
    }

    public static JsonElement? GetArray(JsonElement parent, string propertyName)
    {
        if (parent.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Array)
        {
            return element;
        }

        return null;
    }
}
