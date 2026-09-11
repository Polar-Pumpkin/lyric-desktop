using System.Text.Json;
using LyricOverlay.Core.Configuration;

namespace LyricOverlay.Core.Infrastructure;

/// <summary>
/// Public facade over the shared config JSON options: whole-config serialization for the
/// layout import/export files, and deep clone of single element configs for undo
/// snapshots and instance duplication. The polymorphic element converter keeps clones
/// concrete-typed, so a cloned progress element is a ProgressConfig, not a base fallback.
/// </summary>
public static class ConfigJson
{
    /// <summary>Serializes the whole config (indented JSON, legacy flat element shape).</summary>
    public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, JsonDefaults.Options);

    /// <summary>Deserializes a whole config; unknown fields and type names are tolerated as on file load.</summary>
    public static AppConfig? Deserialize(string json) => JsonSerializer.Deserialize<AppConfig>(json, JsonDefaults.Options);

    /// <summary>Deep clone of one element config, preserving its concrete type.</summary>
    public static ElementConfig CloneElement(ElementConfig element)
        => JsonSerializer.Deserialize<ElementConfig>(JsonSerializer.Serialize(element, JsonDefaults.Options), JsonDefaults.Options)
           ?? throw new InvalidOperationException($"Element config {element.GetType().Name} serialized to null.");
}
