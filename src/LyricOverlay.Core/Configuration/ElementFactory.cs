namespace LyricOverlay.Core.Configuration;

using LyricOverlay.Core.Infrastructure;

/// <summary>
/// Creates new overlay element instances: unique ids per type, type-specific default
/// sizes and anchor positions, and a small stagger so stacked same-type instances do
/// not overlap exactly. The single source of defaults for both the startup seeding and
/// the "add instance" flow in the edit sidebar.
/// </summary>
public static class ElementFactory
{
    /// <summary>Offset applied per existing same-type instance so new ones land slightly apart.</summary>
    public const double StaggerPerInstance = 24;

    /// <summary>
    /// Builds a new element of the given type. Returns null for unknown types. The id is
    /// the type slug plus the next free suffix among <paramref name="existingIds"/>.
    /// </summary>
    public static ElementConfig? CreateElement(
        ElementType type,
        IEnumerable<string> existingIds,
        double boundsWidth,
        double boundsHeight)
    {
        var existing = existingIds.ToList();
        var anchor = AnchorFor(type, boundsWidth, boundsHeight);
        if (anchor is null)
        {
            return null;
        }

        var prefix = type.Slug() + "-";
        var stagger = StaggerPerInstance * existing.Count(id => id.StartsWith(prefix, StringComparison.Ordinal));
        var element = anchor;
        element.Id = AllocateId(type, existing);
        element.X = MathUtils.Clamp(element.X + stagger, 0, Math.Max(0, boundsWidth - 1));
        element.Y = MathUtils.Clamp(element.Y + stagger, 0, Math.Max(0, boundsHeight - 1));
        return element;
    }

    /// <summary>
    /// Builds a duplicate of an existing element for the editor's duplicate command: a
    /// deep clone with a fresh id, no custom name, and a one-step stagger so it does not
    /// sit exactly on the original.
    /// </summary>
    public static ElementConfig CreateDuplicate(
        ElementConfig source,
        IEnumerable<string> existingIds,
        double boundsWidth,
        double boundsHeight)
    {
        var clone = ConfigJson.CloneElement(source);
        if (source.Kind != ElementType.Unknown)
        {
            clone.Id = AllocateId(source.Kind, existingIds.ToList());
        }

        clone.Name = "";
        clone.X = MathUtils.Clamp(clone.X + StaggerPerInstance, 0, Math.Max(0, boundsWidth - 1));
        clone.Y = MathUtils.Clamp(clone.Y + StaggerPerInstance, 0, Math.Max(0, boundsHeight - 1));
        return clone;
    }

    /// <summary>
    /// Next free id for the given type: the type slug plus one past the highest numeric
    /// suffix among ids that start with that slug.
    /// </summary>
    private static string AllocateId(ElementType type, IEnumerable<string> existingIds)
    {
        var prefix = type.Slug() + "-";
        var max = 0;
        foreach (var id in existingIds)
        {
            if (!id.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (int.TryParse(id[prefix.Length..], out var suffix) && suffix > max)
            {
                max = suffix;
            }
        }

        return $"{prefix}{max + 1}";
    }

    private static ElementConfig? AnchorFor(ElementType type, double boundsWidth, double boundsHeight) => type switch
    {
        ElementType.Cover => new CoverConfig
        {
            Width = CoverConfig.DefaultCoverSize,
            Height = CoverConfig.DefaultCoverSize,
            X = boundsWidth - CoverConfig.DefaultCoverSize - 40,
            Y = 40,
        },
        ElementType.TitleArtist => new TitleArtistConfig
        {
            Width = TitleArtistConfig.DefaultTitleWidth,
            X = boundsWidth / 2,
            Y = boundsHeight * 0.72,
        },
        ElementType.Progress => new ProgressConfig
        {
            X = boundsWidth / 2 - ProgressConfig.DefaultBarWidth / 2,
            Y = boundsHeight * 0.82,
        },
        ElementType.VerticalLyrics => new VerticalLyricsConfig
        {
            X = boundsWidth / 2 - LyricsElementConfig.DefaultMaxWidth / 2,
            Y = boundsHeight * 0.42,
        },
        ElementType.KaraokeLine => new KaraokeLineConfig
        {
            X = boundsWidth / 2,
            Y = boundsHeight * 0.58,
        },
        ElementType.Volume => new VolumeConfig
        {
            X = boundsWidth / 2 - RatioDisplayConfig.DefaultBarWidth / 2,
            Y = boundsHeight * 0.82 + 40,
        },
        ElementType.Spectrum => new SpectrumConfig
        {
            X = boundsWidth / 2 - SpectrumConfig.DefaultWidth / 2,
            Y = boundsHeight - SpectrumConfig.DefaultHeight - 20,
        },
        _ => null,
    };
}
