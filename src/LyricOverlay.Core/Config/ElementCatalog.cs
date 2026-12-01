namespace LyricOverlay.Core.Config;

/// <summary>Per-type metadata and factory for v3 elements.</summary>
public static class ElementCatalog
{
    public static readonly IReadOnlyList<ElementType> All = new[]
    {
        ElementType.Cover,
        ElementType.TitleArtist,
        ElementType.Progress,
        ElementType.Lyrics,
        ElementType.Karaoke,
        ElementType.Volume,
        ElementType.Spectrum,
    };

    public static string DisplayName(this ElementType type) => type switch
    {
        ElementType.Cover => "封面",
        ElementType.TitleArtist => "标题+作者",
        ElementType.Progress => "进度",
        ElementType.Lyrics => "多行歌词",
        ElementType.Karaoke => "卡拉 OK",
        ElementType.Volume => "音量",
        ElementType.Spectrum => "频谱",
        _ => "未知",
    };

    public static string Slug(this ElementType type) => type switch
    {
        ElementType.Cover => "cover",
        ElementType.TitleArtist => "title-artist",
        ElementType.Progress => "progress",
        ElementType.Lyrics => "lyrics",
        ElementType.Karaoke => "karaoke",
        ElementType.Volume => "volume",
        ElementType.Spectrum => "spectrum",
        _ => "unknown",
    };

    /// <summary>Segoe Fluent Icons glyph for the type.</summary>
    public static string Glyph(this ElementType type) => type switch
    {
        ElementType.Cover => "\uE8B9",
        ElementType.TitleArtist => "\uE8D2",
        ElementType.Progress => "\uE916",
        ElementType.Lyrics => "\uE8FD",
        ElementType.Karaoke => "\uE720",
        ElementType.Volume => "\uE767",
        ElementType.Spectrum => "\uE9D2",
        _ => "\uE897",
    };

    public static Type PropsType(ElementType type) => type switch
    {
        ElementType.Cover => typeof(CoverProps),
        ElementType.TitleArtist => typeof(TitleArtistProps),
        ElementType.Progress => typeof(ProgressProps),
        ElementType.Lyrics => typeof(LyricsProps),
        ElementType.Karaoke => typeof(KaraokeProps),
        ElementType.Volume => typeof(VolumeProps),
        ElementType.Spectrum => typeof(SpectrumProps),
        _ => typeof(UnknownProps),
    };

    public static ElementProps CreateProps(ElementType type) => (ElementProps)Activator.CreateInstance(PropsType(type))!;

    /// <summary>Default frame for a new element of the type (anchor, offset, design size).</summary>
    public static Frame DefaultFrame(ElementType type) => type switch
    {
        ElementType.Cover => new() { Anchor = Anchor.TopRight, OffsetX = -0.02, OffsetY = 0.04, Width = 220, Height = 220 },
        ElementType.TitleArtist => new() { Anchor = Anchor.Bottom, OffsetY = -0.24, Width = 800 },
        ElementType.Progress => new() { Anchor = Anchor.Bottom, OffsetY = -0.14, Width = 400 },
        ElementType.Lyrics => new() { Anchor = Anchor.Center, OffsetY = -0.08, Width = 1200, Height = 420 },
        ElementType.Karaoke => new() { Anchor = Anchor.Bottom, OffsetY = -0.32, Width = 1400 },
        ElementType.Volume => new() { Anchor = Anchor.Bottom, OffsetY = -0.09, Width = 200 },
        ElementType.Spectrum => new() { Anchor = Anchor.Bottom, OffsetY = -0.01, Width = 480, Height = 120 },
        _ => new(),
    };

    /// <summary>True when the type sizes its height from content (frame height is ignored).</summary>
    public static bool AutoHeight(ElementType type)
        => type is ElementType.TitleArtist or ElementType.Progress or ElementType.Karaoke or ElementType.Volume;

    public static Element Create(ElementType type, IEnumerable<string> existingIds)
    {
        var element = new Element
        {
            Type = type,
            Id = AllocateId(type, existingIds),
            Frame = DefaultFrame(type),
            Props = CreateProps(type),
        };
        if (type == ElementType.Spectrum)
        {
            element.Dynamics.Mode = DynamicsMode.Off;
        }

        return element;
    }

    /// <summary>Deep copy with a fresh id, no custom name, and a small offset so it does not cover the original.</summary>
    public static Element Duplicate(Element source, IEnumerable<string> existingIds)
    {
        var clone = ConfigSerializer.CloneElement(source);
        clone.Id = AllocateId(source.Type, existingIds);
        clone.Name = "";
        clone.Frame.OffsetX += 0.01;
        clone.Frame.OffsetY += 0.01;
        return clone;
    }

    public static string AllocateId(ElementType type, IEnumerable<string> existingIds)
    {
        var prefix = type.Slug() + "-";
        var max = 0;
        foreach (var id in existingIds)
        {
            if (id.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(id.AsSpan(prefix.Length), out var n)
                && n > max)
            {
                max = n;
            }
        }

        return prefix + (max + 1);
    }
}
