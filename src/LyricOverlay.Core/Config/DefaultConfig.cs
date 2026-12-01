namespace LyricOverlay.Core.Config;

/// <summary>Factory for the first-run configuration.</summary>
public static class DefaultConfig
{
    public const string DefaultLayoutId = "layout-1";

    public static AppConfig Create()
    {
        var layout = CreateLayout();
        return new AppConfig
        {
            ActiveLayoutId = layout.Id,
            Layouts = { layout },
        };
    }

    /// <summary>A starter layout: cover, title/artist, karaoke line and progress.</summary>
    public static LayoutScheme CreateLayout()
    {
        var layout = new LayoutScheme { Id = DefaultLayoutId, Name = "默认" };
        var ids = new List<string>();
        foreach (var type in new[] { ElementType.Cover, ElementType.TitleArtist, ElementType.Karaoke, ElementType.Progress })
        {
            var element = ElementCatalog.Create(type, ids);
            ids.Add(element.Id);
            layout.Elements.Add(element);
        }

        return layout;
    }
}
