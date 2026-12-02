using System.Windows;
using Microsoft.Win32;

namespace LyricOverlay.App.Editor;

/// <summary>WPF implementation of <see cref="ILayoutDialogs"/>: prompt window, message boxes and file dialogs.</summary>
internal sealed class WpfLayoutDialogs : ILayoutDialogs
{
    private const string Filter = "布局方案 (*.lyriclayout.json)|*.lyriclayout.json|JSON 文件 (*.json)|*.json";

    private readonly Window? _owner;

    public WpfLayoutDialogs(Window? owner) => _owner = owner;

    public string? Prompt(string title, string label, string initial)
    {
        var window = new TextPromptWindow(_owner, title, label, initial);
        return window.ShowDialog() == true ? window.Result : null;
    }

    public bool Confirm(string message)
        => Show(message, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public string? ChooseImportFile()
    {
        var dialog = new OpenFileDialog { Title = "导入布局方案", Filter = Filter, CheckFileExists = true };
        return Run(dialog) ? dialog.FileName : null;
    }

    public string? ChooseExportFile(string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出布局方案",
            Filter = Filter,
            FileName = suggestedFileName,
            DefaultExt = "json",
            AddExtension = true,
            OverwritePrompt = true,
        };
        return Run(dialog) ? dialog.FileName : null;
    }

    public void ShowError(string message) => Show(message, MessageBoxButton.OK, MessageBoxImage.Warning);

    private bool Run(FileDialog dialog) => _owner is null ? dialog.ShowDialog() == true : dialog.ShowDialog(_owner) == true;

    private MessageBoxResult Show(string message, MessageBoxButton buttons, MessageBoxImage image)
        => _owner is null
            ? MessageBox.Show(message, "LyricOverlay", buttons, image)
            : MessageBox.Show(_owner, message, "LyricOverlay", buttons, image);
}
