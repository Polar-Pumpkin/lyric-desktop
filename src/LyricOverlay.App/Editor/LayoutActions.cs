using System.IO;
using LyricOverlay.Core.Config;
using LyricOverlay.Core.Editor;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.App.Editor;

/// <summary>The user interaction the layout and theme commands need; a window implementation in the app, a fake in tests.</summary>
internal interface ILayoutDialogs
{
    /// <summary>Asks for a line of text. Null when the user cancels.</summary>
    string? Prompt(string title, string label, string initial);

    bool Confirm(string message);

    /// <summary>The layout file to import, or null when the user cancels.</summary>
    string? ChooseImportFile();

    /// <summary>The path to export to, or null when the user cancels.</summary>
    string? ChooseExportFile(string suggestedFileName);

    void ShowError(string message);
}

/// <summary>
/// Layout scheme and theme commands behind the editor's 布局 / 主题 dropdowns and the theme editor.
/// Every command edits <see cref="AppConfig"/> through the Core helpers, makes the overlay show the result
/// (via the document's content-changed path), persists the config, and raises <see cref="Changed"/>.
/// All layout commands act on the active layout.
/// </summary>
internal sealed class LayoutActions
{
    private readonly AppConfig _config;
    private readonly EditorDocument _document;
    private readonly Action _save;
    private readonly ILayoutDialogs _dialogs;

    public LayoutActions(AppConfig config, EditorDocument document, Action save, ILayoutDialogs dialogs)
    {
        _config = config;
        _document = document;
        _save = save;
        _dialogs = dialogs;
    }

    /// <summary>Raised after any command changed layouts or themes, so open panels can re-read the config.</summary>
    public event Action? Changed;

    public AppConfig Config => _config;

    public LayoutScheme? Active => _config.ActiveLayout;

    public bool CanDelete => _config.Layouts.Count > 1;

    // ───────────────────────────── layouts ─────────────────────────────

    public void Switch(string id)
    {
        if (LayoutSchemes.Activate(_config, id))
        {
            ShowActiveLayout();
        }
    }

    /// <summary>Adds a blank layout named by the user and switches to it.</summary>
    public void New()
    {
        var name = _dialogs.Prompt("新建布局方案", "方案名称", LayoutSchemes.NewLayoutName);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var layout = LayoutSchemes.Create(_config, name);
        LayoutSchemes.Activate(_config, layout.Id);
        ShowActiveLayout();
    }

    /// <summary>Copies the active layout and switches to the copy.</summary>
    public void Duplicate()
    {
        if (Active is not { } active || LayoutSchemes.Duplicate(_config, active.Id) is not { } copy)
        {
            return;
        }

        LayoutSchemes.Activate(_config, copy.Id);
        ShowActiveLayout();
    }

    public void Rename()
    {
        if (Active is not { } active)
        {
            return;
        }

        var name = _dialogs.Prompt("重命名布局方案", "方案名称", active.Name);
        if (!string.IsNullOrWhiteSpace(name) && LayoutSchemes.Rename(_config, active.Id, name))
        {
            Persist(applyToOverlay: false);
        }
    }

    /// <summary>Deletes the active layout after confirmation; the neighbouring layout becomes active.</summary>
    public void Delete()
    {
        if (Active is not { } active || !CanDelete || !_dialogs.Confirm($"删除布局方案「{active.Name}」？此操作无法撤销。"))
        {
            return;
        }

        if (LayoutSchemes.Delete(_config, active.Id))
        {
            ShowActiveLayout();
        }
    }

    /// <summary>Reads a layout file into a new layout and switches to it. Problems are reported, never thrown.</summary>
    public void Import()
    {
        if (_dialogs.ChooseImportFile() is not { } path)
        {
            return;
        }

        LayoutScheme layout;
        try
        {
            layout = LayoutExchange.Import(_config, File.ReadAllText(path));
        }
        catch (LayoutImportException ex)
        {
            _dialogs.ShowError($"无法导入布局：{ex.Message}");
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError($"无法读取文件：{ex.Message}");
            return;
        }

        LayoutSchemes.Activate(_config, layout.Id);
        ShowActiveLayout();
    }

    /// <summary>Writes the active layout, with its theme, to a file the user picks.</summary>
    public void Export()
    {
        if (Active is not { } active || LayoutExchange.Export(_config, active.Id) is not { } json)
        {
            return;
        }

        if (_dialogs.ChooseExportFile(SuggestedFileName(active.Name)) is not { } path)
        {
            return;
        }

        try
        {
            ConfigStore.WriteAtomic(path, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError($"无法导出布局：{ex.Message}");
        }
    }

    /// <summary>A file name for the layout: invalid characters become underscores, plus the layout extension.</summary>
    internal static string SuggestedFileName(string layoutName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(layoutName.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return (name.Length == 0 ? "layout" : name) + LayoutExchange.FileExtension;
    }

    // ───────────────────────────── themes ─────────────────────────────

    /// <summary>Gives the active layout the theme.</summary>
    public void AssignTheme(string themeId)
    {
        if (Active is { } active && ThemeEditing.Assign(_config, active.Id, themeId))
        {
            Persist(applyToOverlay: true);
        }
    }

    /// <summary>Copies <paramref name="source"/> into a new user theme (named by the user) and applies it to the active layout.</summary>
    public Theme? SaveThemeAs(Theme source)
    {
        var suggestion = ThemeEditing.UniqueName(_config, $"{source.Name} 副本");
        var name = _dialogs.Prompt("另存为主题", "主题名称", suggestion);
        if (string.IsNullOrWhiteSpace(name) || Active is not { } active)
        {
            return null;
        }

        var copy = ThemeEditing.SaveAs(_config, source, name);
        ThemeEditing.Assign(_config, active.Id, copy.Id);
        Persist(applyToOverlay: true);
        return copy;
    }

    /// <summary>Sets one token of a user theme. Built-in themes are read-only and ignore this.</summary>
    public void SetThemeToken(string themeId, string token, string value)
    {
        if (ThemeEditing.SetToken(_config, themeId, token, value))
        {
            Persist(applyToOverlay: true);
        }
    }

    public void RenameTheme(string themeId)
    {
        if (ThemeEditing.FindUser(_config, themeId) is not { } theme)
        {
            return;
        }

        var name = _dialogs.Prompt("重命名主题", "主题名称", theme.Name);
        if (!string.IsNullOrWhiteSpace(name) && ThemeEditing.Rename(_config, themeId, name))
        {
            Persist(applyToOverlay: false);
        }
    }

    /// <summary>Deletes a user theme after confirmation; layouts using it fall back to the default theme.</summary>
    public void DeleteTheme(string themeId)
    {
        if (ThemeEditing.FindUser(_config, themeId) is not { } theme
            || !_dialogs.Confirm($"删除主题「{theme.Name}」？使用它的布局方案会改用默认主题。"))
        {
            return;
        }

        if (ThemeEditing.Delete(_config, themeId))
        {
            Persist(applyToOverlay: true);
        }
    }

    // ───────────────────────────── plumbing ─────────────────────────────

    /// <summary>The active layout changed: drop undo history and selection of the old one, then show the new one.</summary>
    private void ShowActiveLayout()
    {
        _document.Reset();
        Persist(applyToOverlay: true);
    }

    private void Persist(bool applyToOverlay)
    {
        if (applyToOverlay)
        {
            _document.NotifyContentChanged();
        }

        _save();
        Changed?.Invoke();
    }
}
