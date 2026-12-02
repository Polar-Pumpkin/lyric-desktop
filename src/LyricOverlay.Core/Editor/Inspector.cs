using System.Text.Json;
using LyricOverlay.Core.Config;

namespace LyricOverlay.Core.Editor;

/// <summary>One inspector row: the spec plus the selection's value, or <see cref="Mixed"/> when elements disagree.</summary>
public sealed record InspectorField(ParamSpec Spec, object? Value, bool Mixed);

/// <summary>A labelled group of advanced rows, in schema order.</summary>
public sealed record InspectorGroup(string Name, IReadOnlyList<InspectorField> Fields);

/// <summary>What the inspector shows for a selection: the basic rows and the grouped advanced rows.</summary>
public sealed record InspectorPage(IReadOnlyList<InspectorField> Basic, IReadOnlyList<InspectorGroup> Advanced)
{
    public static readonly InspectorPage Empty = new([], []);

    public bool IsEmpty => Basic.Count == 0 && Advanced.Count == 0;
}

/// <summary>
/// Builds the inspector contents from <see cref="ParamSchema"/>. With several elements selected only the
/// parameters every element has (same path and editor, currently applicable) are shown. A search query
/// matches label, group or path and searches both tiers.
/// </summary>
public static class InspectorModel
{
    public static InspectorPage Build(IReadOnlyList<Element> elements, string? query = null)
    {
        if (elements.Count == 0)
        {
            return InspectorPage.Empty;
        }

        return Split(SharedSpecs(elements)
            .Where(spec => Matches(spec, query))
            .Select(spec => Field(spec, elements)));
    }

    /// <summary>The canvas/global page: <see cref="GlobalSchema"/> rows (connection, lyrics, dynamics, general) read from the config.</summary>
    public static InspectorPage BuildGlobal(AppConfig config, string? query = null)
        => Split(GlobalSchema.All
            .Where(spec => Matches(spec, query))
            .Select(spec => new InspectorField(spec, spec.GetValue(config), Mixed: false)));

    private static InspectorPage Split(IEnumerable<InspectorField> source)
    {
        var fields = source.ToList();
        var basic = fields.Where(f => f.Spec.Tier == ParamTier.Basic).ToList();
        var advanced = fields
            .Where(f => f.Spec.Tier == ParamTier.Advanced)
            .GroupBy(f => f.Spec.Group)
            .Select(g => new InspectorGroup(g.Key, g.ToList()))
            .ToList();
        return new InspectorPage(basic, advanced);
    }

    /// <summary>Specs (from the first element's schema, in its order) that apply to every element.</summary>
    public static IReadOnlyList<ParamSpec> SharedSpecs(IReadOnlyList<Element> elements)
    {
        if (elements.Count == 0)
        {
            return [];
        }

        return ParamSchema.For(elements[0].Type)
            .Where(spec => elements.All(e => SpecFor(e, spec.Path) is { } own && own.Editor == spec.Editor && own.AppliesTo(e)))
            .ToList();
    }

    /// <summary>The element's own spec for a path, or null when its type has no such parameter.</summary>
    public static ParamSpec? SpecFor(Element element, string path)
        => ParamSchema.For(element.Type).FirstOrDefault(s => s.Path == path);

    public static bool Matches(ParamSpec spec, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var q = query.Trim();
        return spec.Label.Contains(q, StringComparison.OrdinalIgnoreCase)
            || spec.Group.Contains(q, StringComparison.OrdinalIgnoreCase)
            || spec.Path.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Value equality for parameter values; lists and other objects compare by their JSON form.</summary>
    public static bool ValueEquals(object? a, object? b)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (IsNumber(a) && IsNumber(b))
        {
            return Convert.ToDouble(a) == Convert.ToDouble(b);
        }

        if (a.GetType().IsValueType || a is string)
        {
            return a.Equals(b);
        }

        return JsonSerializer.Serialize(a, a.GetType()) == JsonSerializer.Serialize(b, b.GetType());
    }

    private static bool IsNumber(object value) => value is int or long or float or double or decimal;

    /// <summary>A private copy of a reference-typed value so elements never share a mutable list.</summary>
    public static object? CloneValue(object? value)
    {
        if (value is null || value.GetType().IsValueType || value is string)
        {
            return value;
        }

        var type = value.GetType();
        return JsonSerializer.Deserialize(JsonSerializer.Serialize(value, type), type);
    }

    private static InspectorField Field(ParamSpec spec, IReadOnlyList<Element> elements)
    {
        var first = spec.GetValue(elements[0]);
        var mixed = elements.Skip(1).Any(e => !ValueEquals(first, SpecFor(e, spec.Path)!.GetValue(e)));
        return new InspectorField(spec, first, mixed);
    }
}
