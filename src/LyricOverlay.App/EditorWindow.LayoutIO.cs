using System.IO;
using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Infrastructure;
using Microsoft.Win32;

namespace LyricOverlay.App;

/// <summary>
/// Layout plan management on the settings tab: export the whole configuration to a JSON
/// file, import one back (with undo support), or reset to the factory element set.
/// </summary>
public partial class EditorWindow
{
    private void ExportLayout_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "JSON 布局文件|*.json",
            FileName = $"lyric-overlay-layout-{DateTime.Now:yyyyMMdd-HHmmss}.json",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, ConfigJson.Serialize(_host.Config));
            LayoutIoStatus.Text = $"已导出到 {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LayoutIoStatus.Text = $"导出失败：{ex.Message}";
        }
    }

    private void ImportLayout_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "JSON 布局文件|*.json" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        AppConfig? imported;
        try
        {
            imported = ConfigJson.Deserialize(File.ReadAllText(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            LayoutIoStatus.Text = "导入失败：文件无法读取或格式不正确";
            return;
        }

        if (imported?.Elements is null)
        {
            LayoutIoStatus.Text = "导入失败：文件中没有元素布局数据";
            return;
        }

        var choice = MessageBox.Show(
            this,
            $"导入将替换当前全部 {imported.Elements.Count} 个元素的布局与参数，是否继续？",
            "导入布局",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (choice != MessageBoxResult.Yes)
        {
            return;
        }

        _host.PushUndoSnapshot();
        ConfigStore.Normalize(imported);
        DisplayLayout.MigrateElements(
            imported.Elements,
            imported.CanvasWidth, imported.CanvasHeight,
            _host.CurrentBounds.Width, _host.CurrentBounds.Height);
        _host.Config.Elements = imported.Elements;
        _host.Config.CanvasWidth = _host.CurrentBounds.Width;
        _host.Config.CanvasHeight = _host.CurrentBounds.Height;

        _host.RebuildAllVisuals();
        _host.SaveConfigNow();
        LayoutIoStatus.Text = $"已导入 {imported.Elements.Count} 个元素（可 Ctrl+Z 撤销）";
    }

    private void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        var choice = MessageBox.Show(
            this,
            "恢复默认将删除当前全部元素并重新放置一套初始元素，是否继续？",
            "恢复默认布局",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (choice != MessageBoxResult.Yes)
        {
            return;
        }

        _host.PushUndoSnapshot();
        _host.Config.Elements.Clear();
        _host.Config.Seeded = false;
        _host.ReSeedDefaultElements();
        _host.RebuildAllVisuals();
        _host.SaveConfigNow();
        LayoutIoStatus.Text = $"已恢复默认布局（{_host.Config.Elements.Count} 个元素，可 Ctrl+Z 撤销）";
    }
}
