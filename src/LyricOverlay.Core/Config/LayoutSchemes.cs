namespace LyricOverlay.Core.Config;

/// <summary>Create, duplicate, rename, delete and switch the layout schemes of a config.</summary>
public static class LayoutSchemes
{
    public const string NewLayoutName = "新方案";

    /// <summary>Appends a blank layout (no elements, default theme) and returns it. Does not activate it.</summary>
    public static LayoutScheme Create(AppConfig config, string? name = null)
    {
        var layout = new LayoutScheme
        {
            Id = UniqueId(config),
            Name = UniqueName(config, string.IsNullOrWhiteSpace(name) ? NewLayoutName : name.Trim()),
        };
        config.Layouts.Add(layout);
        return layout;
    }

    /// <summary>Appends a deep copy of a layout under a fresh id and name; null when the source is missing.</summary>
    public static LayoutScheme? Duplicate(AppConfig config, string id)
    {
        var source = Find(config, id);
        if (source is null)
        {
            return null;
        }

        var copy = ConfigSerializer.Clone(source);
        copy.Id = UniqueId(config);
        copy.Name = UniqueName(config, $"{source.Name} 副本");
        config.Layouts.Insert(config.Layouts.IndexOf(source) + 1, copy);
        return copy;
    }

    /// <summary>Renames a layout. Blank names are rejected; returns whether the name changed.</summary>
    public static bool Rename(AppConfig config, string id, string name)
    {
        name = name?.Trim() ?? "";
        var layout = Find(config, id);
        if (layout is null || name.Length == 0 || layout.Name == name)
        {
            return false;
        }

        layout.Name = name;
        return true;
    }

    /// <summary>
    /// Removes a layout. The last remaining layout cannot be deleted. When the active layout goes, the
    /// neighbour takes over; visibility rules that switched to the deleted layout lose their target.
    /// </summary>
    public static bool Delete(AppConfig config, string id)
    {
        var index = config.Layouts.FindIndex(l => l.Id == id);
        if (index < 0 || config.Layouts.Count <= 1)
        {
            return false;
        }

        config.Layouts.RemoveAt(index);
        if (config.ActiveLayoutId == id)
        {
            config.ActiveLayoutId = config.Layouts[Math.Min(index, config.Layouts.Count - 1)].Id;
        }

        var rules = config.Visibility;
        if (rules.FullscreenLayoutId == id)
        {
            rules.FullscreenLayoutId = "";
            if (rules.Fullscreen == FullscreenAction.SwitchLayout)
            {
                rules.Fullscreen = FullscreenAction.Hide;
            }
        }

        foreach (var rule in rules.Processes.Where(p => p.LayoutId == id))
        {
            rule.LayoutId = "";
            if (rule.Action == ProcessAction.SwitchLayout)
            {
                rule.Action = ProcessAction.Hide;
            }
        }

        return true;
    }

    /// <summary>Makes a layout the active one; false when it does not exist or already is.</summary>
    public static bool Activate(AppConfig config, string id)
    {
        if (config.ActiveLayoutId == id || Find(config, id) is null)
        {
            return false;
        }

        config.ActiveLayoutId = id;
        return true;
    }

    /// <summary>The layout after the active one in list order, wrapping around; null when there is only one layout.</summary>
    public static LayoutScheme? Next(AppConfig config)
    {
        if (config.Layouts.Count < 2)
        {
            return null;
        }

        var index = config.Layouts.FindIndex(l => l.Id == config.ActiveLayoutId);
        return config.Layouts[(index + 1) % config.Layouts.Count];
    }

    public static LayoutScheme? Find(AppConfig config, string id)
        => config.Layouts.FirstOrDefault(l => l.Id == id);

    public static string UniqueId(AppConfig config)
    {
        var taken = config.Layouts.Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = 1; ; i++)
        {
            var id = $"layout-{i}";
            if (!taken.Contains(id))
            {
                return id;
            }
        }
    }

    /// <summary>The name itself when free, else "name 2", "name 3"…</summary>
    public static string UniqueName(AppConfig config, string name)
    {
        var taken = config.Layouts.Select(l => l.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!taken.Contains(name))
        {
            return name;
        }

        for (var i = 2; ; i++)
        {
            var candidate = $"{name} {i}";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
