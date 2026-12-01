namespace LyricOverlay.Core.Editor;

/// <summary>Which toolbar commands make sense right now.</summary>
public readonly record struct EditorCommandState(
    bool CanUndo,
    bool CanRedo,
    int SelectedCount,
    bool CanAlign,
    bool CanDistribute)
{
    /// <summary>Align needs two elements to compare; distribute needs three so one can sit between.</summary>
    public const int AlignMinimum = 2;

    public const int DistributeMinimum = 3;

    public bool HasSelection => SelectedCount > 0;

    public static EditorCommandState From(EditorDocument document) => new(
        document.CanUndo,
        document.CanRedo,
        document.Selection.Count,
        document.Selection.Count >= AlignMinimum,
        document.Selection.Count >= DistributeMinimum);
}
