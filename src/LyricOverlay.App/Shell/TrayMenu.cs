using LyricOverlay.Core.Config;

namespace LyricOverlay.App.Shell;

internal enum TrayCommand
{
    ToggleOverlay,
    ToggleEditor,
    SwitchLayout,
    ToggleAutoStart,
    OpenConfigFolder,
    Exit,
}

/// <summary>What the tray menu needs to know when it opens.</summary>
internal sealed record TrayMenuState(
    bool OverlayVisible,
    bool Editing,
    IReadOnlyList<(string Id, string Name)> Layouts,
    string ActiveLayoutId,
    bool AutoStart,
    HotkeyConfig Hotkeys);

/// <summary>One tray menu entry. A null <see cref="Command"/> is a separator or a submenu header.</summary>
internal sealed record TrayMenuItem(
    string Header,
    TrayCommand? Command = null,
    string? Argument = null,
    string? Glyph = null,
    string? Gesture = null,
    bool IsChecked = false,
    bool IsSeparator = false,
    IReadOnlyList<TrayMenuItem>? Children = null)
{
    public static readonly TrayMenuItem Separator = new("", IsSeparator: true);
}

/// <summary>Builds the tray menu from state; the WPF side only maps items to MenuItems.</summary>
internal static class TrayMenu
{
    // Segoe Fluent Icons code points.
    internal static readonly string GlyphView = Glyph(0xE890);
    internal static readonly string GlyphHide = Glyph(0xED1A);
    internal static readonly string GlyphEdit = Glyph(0xE70F);
    internal static readonly string GlyphLayout = Glyph(0xECA5);
    internal static readonly string GlyphPower = Glyph(0xE7E8);
    internal static readonly string GlyphFolder = Glyph(0xE838);
    internal static readonly string GlyphExit = Glyph(0xE8BB);

    private static string Glyph(int codePoint) => ((char)codePoint).ToString();

    public static IReadOnlyList<TrayMenuItem> Build(TrayMenuState state)
    {
        var layouts = state.Layouts
            .Select(l => new TrayMenuItem(
                string.IsNullOrWhiteSpace(l.Name) ? l.Id : l.Name,
                TrayCommand.SwitchLayout,
                l.Id,
                IsChecked: string.Equals(l.Id, state.ActiveLayoutId, StringComparison.Ordinal)))
            .ToList();

        return new[]
        {
            new TrayMenuItem(
                state.OverlayVisible ? "隐藏歌词" : "显示歌词",
                TrayCommand.ToggleOverlay,
                Glyph: state.OverlayVisible ? GlyphHide : GlyphView,
                Gesture: Gesture(state.Hotkeys.ToggleOverlay)),
            new TrayMenuItem(
                state.Editing ? "完成编辑" : "编辑布局",
                TrayCommand.ToggleEditor,
                Glyph: GlyphEdit,
                Gesture: Gesture(state.Hotkeys.ToggleEditor),
                IsChecked: state.Editing),
            new TrayMenuItem("布局方案", Glyph: GlyphLayout, Children: layouts),
            TrayMenuItem.Separator,
            new TrayMenuItem("开机自启", TrayCommand.ToggleAutoStart, Glyph: GlyphPower, IsChecked: state.AutoStart),
            new TrayMenuItem("打开配置文件夹", TrayCommand.OpenConfigFolder, Glyph: GlyphFolder),
            TrayMenuItem.Separator,
            new TrayMenuItem("退出", TrayCommand.Exit, Glyph: GlyphExit),
        };
    }

    private static string? Gesture(string? hotkey) => string.IsNullOrWhiteSpace(hotkey) ? null : hotkey;
}
