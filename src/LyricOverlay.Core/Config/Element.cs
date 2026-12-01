using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace LyricOverlay.Core.Config;

/// <summary>
/// Element position and size. The offset is measured from <see cref="Anchor"/> on the work area
/// to the same anchor point on the element, as a fraction of the work-area width/height, so
/// layouts keep their relative placement across resolutions. Width/Height are DIPs at the
/// layout's design height; 0 means "size to content".
/// </summary>
public sealed class Frame
{
    public Anchor Anchor { get; set; } = Anchor.Center;
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public Frame Clone() => (Frame)MemberwiseClone();
}

public sealed class ElementDynamics
{
    public DynamicsMode Mode { get; set; } = DynamicsMode.FollowGlobal;
    public double Intensity { get; set; } = 1.0;
}

/// <summary>One element instance in a layout scheme: common parameters plus typed <see cref="Props"/>.</summary>
public sealed class Element
{
    public string Id { get; set; } = "";
    public ElementType Type { get; set; }
    public string Name { get; set; } = "";
    public bool Visible { get; set; } = true;
    public Frame Frame { get; set; } = new();
    public double Opacity { get; set; } = 1.0;
    public ElementDynamics Dynamics { get; set; } = new();
    public ElementProps Props { get; set; } = new UnknownProps();

    /// <summary>Original JSON of an element whose type this version does not know; written back unchanged.</summary>
    [JsonIgnore]
    public JsonObject? UnknownJson { get; set; }

    /// <summary>Display label: the custom name, or "类型（id）".</summary>
    [JsonIgnore]
    public string Label => string.IsNullOrWhiteSpace(Name) ? $"{Type.DisplayName()}（{Id}）" : Name;
}
