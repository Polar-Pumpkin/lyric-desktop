using System.Globalization;
using System.Reflection;

namespace LyricOverlay.Core.Config;

/// <summary>参数层级: basic parameters are always shown; advanced ones only when enabled.</summary>
public enum ParamTier
{
    Basic = 0,
    Advanced,
}

public enum ParamEditor
{
    Number,
    Slider,
    Toggle,
    Color,
    Font,
    Choice,
    Text,
    Parts,

    /// <summary>Ordered list of enum values (e.g. <c>List&lt;MediaButtonKind&gt;</c>).</summary>
    EnumList,

    /// <summary>HWiNFO 指标 list (<c>List&lt;HwinfoMetric&gt;</c>), each entry picked from the current readings.</summary>
    HwinfoList,
}

/// <summary>
/// Declarative description of one element parameter. A single list drives clamping
/// (<see cref="ConfigNormalizer"/>), the inspector UI and undo labels.
/// <see cref="Path"/> is a dotted property path from <see cref="RootType"/> (the <see cref="Element"/> unless
/// stated otherwise), e.g. <c>Props.FontSize</c>.
/// </summary>
public sealed class ParamSpec
{
    private PropertyInfo[]? _chain;

    public required string Path { get; init; }
    public required string Label { get; init; }
    public string Group { get; init; } = "常规";
    public ParamTier Tier { get; init; } = ParamTier.Basic;
    public ParamEditor Editor { get; init; } = ParamEditor.Number;
    public double? Min { get; init; }
    public double? Max { get; init; }
    public double? Step { get; init; }
    public string Unit { get; init; } = "";

    /// <summary>Type the <see cref="Path"/> starts from; <see cref="AppConfig"/> for global (canvas-wide) parameters.</summary>
    public Type RootType { get; init; } = typeof(Element);

    /// <summary>Concrete props type the <c>Props.*</c> path segments belong to.</summary>
    public Type PropsType { get; init; } = typeof(UnknownProps);

    /// <summary>Allowed values for numeric choice editors (e.g. FPS); other values snap to the nearest.</summary>
    public IReadOnlyList<double>? Allowed { get; init; }

    /// <summary>When set, the parameter only applies (and is only shown) if this returns true.</summary>
    public Func<Element, bool>? VisibleWhen { get; init; }

    public Type ValueType => ResolveChain()[^1].PropertyType;

    public bool AppliesTo(Element element) => VisibleWhen?.Invoke(element) ?? true;

    /// <summary>Reads the value from <paramref name="root"/>, an instance of <see cref="RootType"/>.</summary>
    public object? GetValue(object root)
    {
        object? target = root;
        foreach (var property in ResolveChain())
        {
            if (target is null)
            {
                return null;
            }

            target = property.GetValue(target);
        }

        return target;
    }

    /// <summary>Writes the value into <paramref name="root"/>, an instance of <see cref="RootType"/>.</summary>
    public void SetValue(object root, object? value)
    {
        var chain = ResolveChain();
        object? target = root;
        for (var i = 0; i < chain.Length - 1; i++)
        {
            target = chain[i].GetValue(target);
            if (target is null)
            {
                return;
            }
        }

        var last = chain[^1];
        last.SetValue(target, Coerce(value, last.PropertyType));
    }

    private static object? Coerce(object? value, Type type)
    {
        if (value is null || type.IsInstanceOfType(value))
        {
            return value;
        }

        if (type.IsEnum)
        {
            return value is string s ? Enum.Parse(type, s, ignoreCase: true) : Enum.ToObject(type, value);
        }

        return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }

    /// <summary>Property chain for the path; the <c>Props</c> segment resolves against <see cref="PropsType"/>.</summary>
    private PropertyInfo[] ResolveChain()
    {
        if (_chain is not null)
        {
            return _chain;
        }

        var segments = Path.Split('.');
        var chain = new PropertyInfo[segments.Length];
        var type = RootType;
        for (var i = 0; i < segments.Length; i++)
        {
            var property = type.GetProperty(segments[i], BindingFlags.Public | BindingFlags.Instance)
                ?? throw new InvalidOperationException($"参数路径无效: {Path}");
            chain[i] = property;
            type = property.PropertyType == typeof(ElementProps) ? PropsType : property.PropertyType;
        }

        return _chain = chain;
    }
}
