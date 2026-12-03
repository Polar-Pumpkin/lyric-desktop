namespace LyricOverlay.Core.Config;

/// <summary>
/// Repairs a deserialized config in place: missing objects get defaults, numbers are clamped to
/// their <see cref="ParamSpec"/> ranges, undefined enum values reset, and ids made unique.
/// </summary>
public static class ConfigNormalizer
{
    public static AppConfig Normalize(AppConfig config)
    {
        config.Version = AppConfig.CurrentVersion;
        config.Layouts ??= new();
        config.Themes ??= new();
        config.Hotkeys ??= new();
        config.Visibility ??= new();
        config.Interaction ??= new();
        config.Connection ??= new();
        config.Lyrics ??= new();
        config.Dynamics ??= new();
        config.General ??= new();
        config.SystemStatus ??= new();

        config.Layouts.RemoveAll(l => l is null);
        if (config.Layouts.Count == 0)
        {
            config.Layouts.Add(DefaultConfig.CreateLayout());
        }

        var layoutIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var layout in config.Layouts)
        {
            if (string.IsNullOrWhiteSpace(layout.Id) || !layoutIds.Add(layout.Id))
            {
                layout.Id = UniqueId("layout", layoutIds);
                layoutIds.Add(layout.Id);
            }

            NormalizeLayout(layout);
        }

        if (!layoutIds.Contains(config.ActiveLayoutId ?? ""))
        {
            config.ActiveLayoutId = config.Layouts[0].Id;
        }

        config.Themes.RemoveAll(t => t is null || string.IsNullOrWhiteSpace(t.Id));
        foreach (var theme in config.Themes)
        {
            theme.Name ??= theme.Id;
            theme.Tokens = theme.Tokens is null
                ? new(StringComparer.OrdinalIgnoreCase)
                : new(theme.Tokens.Where(kv => kv.Value is not null), StringComparer.OrdinalIgnoreCase);
        }

        NormalizeHotkeys(config.Hotkeys);
        NormalizeVisibility(config.Visibility);
        config.Interaction.Mode = DefinedOr(config.Interaction.Mode, ClickMode.Hover);
        config.Interaction.Modifier = DefinedOr(config.Interaction.Modifier, ClickModifier.Ctrl);

        var c = config.Connection;
        c.Mode = DefinedOr(c.Mode, ConnectionMode.Auto);
        if (c.McpPort is < 1 or > 65535)
        {
            c.McpPort = 18888;
        }

        c.McpToken ??= "";

        config.Lyrics.OffsetMs = Math.Clamp(config.Lyrics.OffsetMs, -60_000, 60_000);

        var d = config.Dynamics;
        d.Intensity = Clamp(d.Intensity, DynamicsConfig.MinIntensity, DynamicsConfig.MaxIntensity, 1);
        d.BreathWeight = Clamp(d.BreathWeight, 0, 1, 0.6);
        d.PulseWeight = Clamp(d.PulseWeight, 0, 1, 1);

        var g = config.General;
        g.OutlineColor ??= "#FF000000";
        g.OutlineThickness = Clamp(g.OutlineThickness, 0, 20, 2);
        return config;
    }

    public static void NormalizeLayout(LayoutScheme layout)
    {
        layout.Name = string.IsNullOrWhiteSpace(layout.Name) ? "未命名方案" : layout.Name;
        layout.ThemeId = string.IsNullOrWhiteSpace(layout.ThemeId) ? Theme.DefaultId : layout.ThemeId;
        layout.Display ??= new();
        layout.Display.Mode = DefinedOr(layout.Display.Mode, DisplayMode.Primary);
        layout.Display.DeviceName ??= "";
        layout.DesignHeight = Clamp(layout.DesignHeight, 240, 8640, LayoutScheme.DefaultDesignHeight);
        layout.Elements ??= new();
        layout.Elements.RemoveAll(e => e is null);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in layout.Elements)
        {
            if (string.IsNullOrWhiteSpace(element.Id) || ids.Contains(element.Id))
            {
                element.Id = ElementCatalog.AllocateId(element.Type, ids);
            }

            ids.Add(element.Id);
            NormalizeElement(element);
        }
    }

    public static void NormalizeElement(Element element)
    {
        element.Name ??= "";
        element.Frame ??= new();
        element.Dynamics ??= new();
        if (element.Type == ElementType.Unknown)
        {
            return;
        }

        var propsType = ElementCatalog.PropsType(element.Type);
        if (element.Props is null || element.Props.GetType() != propsType)
        {
            element.Props = ElementCatalog.CreateProps(element.Type);
        }

        var defaults = ElementCatalog.CreateProps(element.Type);
        if (element.Props is RatioProps ratio)
        {
            ratio.Parts = ratio.Parts is null
                ? ((RatioProps)defaults).Parts
                : ratio.Parts.Where(p => p is not null && Enum.IsDefined(p.Kind) && Enum.IsDefined(p.Placement)).ToList();
        }

        if (element.Props is MediaControlsProps media)
        {
            // Unknown 媒体按钮 kinds (e.g. from a newer version) are dropped, order is kept.
            media.Buttons = media.Buttons is null
                ? ((MediaControlsProps)defaults).Buttons
                : media.Buttons.Where(b => Enum.IsDefined(b)).ToList();
        }

        if (element.Props is SystemStatusProps status)
        {
            // Unknown 系统指标 kinds are dropped (also by the converter), duplicates removed, order kept.
            status.Metrics = status.Metrics is null
                ? ((SystemStatusProps)defaults).Metrics
                : status.Metrics.Where(m => Enum.IsDefined(m)).Distinct().ToList();
            status.RefreshMs = double.IsFinite(status.RefreshMs)
                ? Math.Clamp(status.RefreshMs, SystemStatusProps.MinRefreshMs, SystemStatusProps.MaxRefreshMs)
                : ((SystemStatusProps)defaults).RefreshMs;
            status.Spacing = double.IsFinite(status.Spacing) ? Math.Clamp(status.Spacing, 0, 200) : ((SystemStatusProps)defaults).Spacing;
            status.LabelColor ??= ((SystemStatusProps)defaults).LabelColor;
            status.HwinfoMetrics = status.HwinfoMetrics is null
                ? new()
                : status.HwinfoMetrics.Where(m => m is not null).ToList();
            foreach (var metric in status.HwinfoMetrics)
            {
                metric.Match = metric.Match?.Trim() ?? "";
                metric.Label ??= "";
            }

            status.CpuLabel ??= "";
            status.MemoryLabel ??= "";
            status.GpuLoadLabel ??= "";
            status.GpuMemoryLabel ??= "";
            status.NetDownLabel ??= "";
            status.NetUpLabel ??= "";
        }

        var template = new Element { Type = element.Type, Props = defaults };
        foreach (var spec in ParamSchema.For(element.Type))
        {
            NormalizeValue(spec, element, template);
        }

        element.Frame.Anchor = DefinedOr(element.Frame.Anchor, Anchor.Center);
    }

    private static void NormalizeValue(ParamSpec spec, Element element, Element template)
    {
        var type = spec.ValueType;
        var value = spec.GetValue(element);
        var fallback = spec.GetValue(template);

        if (value is null && fallback is not null)
        {
            spec.SetValue(element, fallback);
            return;
        }

        if (type.IsEnum)
        {
            if (!Enum.IsDefined(type, value!))
            {
                spec.SetValue(element, fallback);
            }

            return;
        }

        if (type != typeof(double) && type != typeof(int))
        {
            return;
        }

        var number = Convert.ToDouble(value);
        var defaultNumber = Convert.ToDouble(fallback);
        if (double.IsNaN(number) || double.IsInfinity(number))
        {
            number = defaultNumber;
        }

        if (spec.Allowed is { Count: > 0 } allowed)
        {
            number = allowed.MinBy(a => Math.Abs(a - number));
        }

        number = Math.Clamp(number, spec.Min ?? double.MinValue, spec.Max ?? double.MaxValue);
        spec.SetValue(element, type == typeof(int) ? (int)Math.Round(number) : number);
    }

    private static void NormalizeHotkeys(HotkeyConfig h)
    {
        // Canonicalize ("ctrl + alt + l" -> "Ctrl+Alt+L"); text that does not parse is kept so the settings page can flag it.
        foreach (var action in HotkeyBindings.All)
        {
            HotkeyBindings.Set(h, action, HotkeyBindings.Get(h, action));
        }
    }

    private static void NormalizeVisibility(VisibilityRules v)
    {
        v.HoverOpacity = Clamp(v.HoverOpacity, 0, 1, 0.2);
        v.PausedFadeDelaySeconds = Clamp(v.PausedFadeDelaySeconds, 0, 600, 5);
        v.Fullscreen = DefinedOr(v.Fullscreen, FullscreenAction.Hide);
        v.FullscreenLayoutId ??= "";
        v.Processes ??= new();
        v.Processes.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.ProcessName));
        foreach (var rule in v.Processes)
        {
            rule.ProcessName = rule.ProcessName.Trim();
            rule.Action = DefinedOr(rule.Action, ProcessAction.Hide);
            rule.LayoutId ??= "";
        }
    }

    private static double Clamp(double value, double min, double max, double fallback)
        => double.IsNaN(value) || double.IsInfinity(value) ? fallback : Math.Clamp(value, min, max);

    private static T DefinedOr<T>(T value, T fallback) where T : struct, Enum
        => Enum.IsDefined(value) ? value : fallback;

    private static string UniqueId(string prefix, HashSet<string> taken)
    {
        for (var i = 1; ; i++)
        {
            var id = $"{prefix}-{i}";
            if (!taken.Contains(id))
            {
                return id;
            }
        }
    }
}
