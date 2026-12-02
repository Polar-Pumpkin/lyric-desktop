using LyricOverlay.Core.Config;
using LyricOverlay.Core.Layout;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Theming;

namespace LyricOverlay.Core.Editor;

/// <summary>
/// The editable state behind the canvas editor: selection, undo/redo, and the structural and
/// positional edits on the active layout. It has no UI types, so every rule is unit-testable.
/// Callers record an undo step with <see cref="Checkpoint"/> before each mutation or gesture.
/// </summary>
public sealed class EditorDocument
{
    /// <summary>Distance, in canvas DIPs, between a preset position and the screen edge.</summary>
    public const double PresetMargin = 40;

    private readonly Func<LayoutScheme?> _layout;
    private readonly UndoHistory<List<Element>> _history;
    private readonly List<string> _selection = new();

    public EditorDocument(Func<LayoutScheme?> layout, IClock clock)
    {
        _layout = layout;
        _history = new UndoHistory<List<Element>>(clock);
    }

    /// <summary>Raised when the selected set changes.</summary>
    public event Action? SelectionChanged;

    /// <summary>Raised after any change to the layout's elements; the host should re-apply the layout.</summary>
    public event Action? ContentChanged;

    public LayoutScheme? Layout => _layout();

    public IReadOnlyList<string> Selection => _selection;

    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    public bool IsSelected(string id) => _selection.Contains(id);

    public Element? Find(string id) => Layout?.Elements.FirstOrDefault(e => e.Id == id);

    public IEnumerable<Element> SelectedElements =>
        Layout?.Elements.Where(e => _selection.Contains(e.Id)) ?? Enumerable.Empty<Element>();

    // ---- selection ----

    public void SelectOnly(string id) => SetSelection(new[] { id });

    public void Toggle(string id)
    {
        var next = _selection.ToList();
        if (!next.Remove(id))
        {
            next.Add(id);
        }

        SetSelection(next);
    }

    public void SelectAll() => SetSelection(Layout?.Elements.Select(e => e.Id) ?? Enumerable.Empty<string>());

    public void ClearSelection() => SetSelection(Array.Empty<string>());

    public void SetSelection(IEnumerable<string> ids)
    {
        var existing = Layout?.Elements.Select(e => e.Id).ToHashSet() ?? new HashSet<string>();
        var next = ids.Where(existing.Contains).Distinct().ToList();
        if (next.Count == _selection.Count && next.All(_selection.Contains))
        {
            return;
        }

        _selection.Clear();
        _selection.AddRange(next);
        SelectionChanged?.Invoke();
    }

    // ---- history ----

    /// <summary>Records the current elements as an undo step. Steps with the same key within the window merge.</summary>
    public void Checkpoint(string? coalesceKey = null) => _history.Record(Snapshot(), coalesceKey);

    public bool Undo() => Restore(_history.Undo(Snapshot()));

    public bool Redo() => Restore(_history.Redo(Snapshot()));

    /// <summary>Forgets history and selection, for when the active layout changes.</summary>
    public void Reset()
    {
        _history.Clear();
        ClearSelection();
    }

    /// <summary>Tells the host the elements were edited outside the document's own methods.</summary>
    public void NotifyContentChanged() => ContentChanged?.Invoke();

    private List<Element> Snapshot() =>
        Layout?.Elements.Select(ConfigSerializer.CloneElement).ToList() ?? new List<Element>();

    private bool Restore(List<Element>? snapshot)
    {
        var layout = Layout;
        if (snapshot is null || layout is null)
        {
            return false;
        }

        layout.Elements.Clear();
        layout.Elements.AddRange(snapshot);
        SetSelection(_selection.ToList());
        ContentChanged?.Invoke();
        return true;
    }

    // ---- structure ----

    public Element? Add(ElementType type)
    {
        var layout = Layout;
        if (layout is null)
        {
            return null;
        }

        Checkpoint();
        var element = ElementCatalog.Create(type, layout.Elements.Select(e => e.Id));
        layout.Elements.Add(element);
        SelectOnly(element.Id);
        ContentChanged?.Invoke();
        return element;
    }

    public int DeleteSelected()
    {
        var layout = Layout;
        if (layout is null || _selection.Count == 0)
        {
            return 0;
        }

        Checkpoint();
        var removed = layout.Elements.RemoveAll(e => _selection.Contains(e.Id));
        ClearSelection();
        ContentChanged?.Invoke();
        return removed;
    }

    public int DuplicateSelected()
    {
        var layout = Layout;
        var sources = SelectedElements.ToList();
        if (layout is null || sources.Count == 0)
        {
            return 0;
        }

        Checkpoint();
        var copies = new List<Element>();
        foreach (var source in sources)
        {
            var copy = ElementCatalog.Duplicate(source, layout.Elements.Select(e => e.Id));
            layout.Elements.Add(copy);
            copies.Add(copy);
        }

        SetSelection(copies.Select(c => c.Id));
        ContentChanged?.Invoke();
        return copies.Count;
    }

    /// <summary>Moves the single selected element in the z-order. Later elements draw on top.</summary>
    public bool MoveLayer(LayerMove move)
    {
        var layout = Layout;
        if (layout is null || _selection.Count != 1)
        {
            return false;
        }

        var index = layout.Elements.FindIndex(e => e.Id == _selection[0]);
        if (index < 0)
        {
            return false;
        }

        // Probe on a copy first so a no-op move doesn't leave an empty undo step.
        var probe = layout.Elements.ToList();
        if (!LayerOrder.Move(probe, index, move))
        {
            return false;
        }

        Checkpoint();
        LayerOrder.Move(layout.Elements, index, move);
        ContentChanged?.Invoke();
        return true;
    }

    /// <summary>Moves one element to a drop slot in the z-order (layer panel drag). Returns whether it moved.</summary>
    public bool MoveLayerTo(string id, int toIndex)
    {
        var layout = Layout;
        var index = layout?.Elements.FindIndex(e => e.Id == id) ?? -1;
        if (layout is null || index < 0 || !LayerOrder.MoveTo(layout.Elements.ToList(), index, toIndex))
        {
            return false;
        }

        Checkpoint();
        LayerOrder.MoveTo(layout.Elements, index, toIndex);
        ContentChanged?.Invoke();
        return true;
    }

    // ---- parameters ----

    /// <summary>
    /// Sets one schema parameter on the selected elements, then re-clamps them through the schema. With
    /// <paramref name="coalesce"/>, repeated edits of the same parameter on the same selection inside the
    /// undo window (slider drags, typing) form one undo step. Returns whether any value changed.
    /// </summary>
    public bool SetParam(string path, object? value, bool coalesce = false)
        => SetParam(_selection, path, value, coalesce);

    /// <summary>Sets one schema parameter on the given elements. Elements without the parameter are skipped.</summary>
    public bool SetParam(IReadOnlyList<string> ids, string path, object? value, bool coalesce = false)
    {
        var targets = new List<(Element Element, ParamSpec Spec)>();
        foreach (var id in ids)
        {
            if (Find(id) is { } element
                && InspectorModel.SpecFor(element, path) is { } spec
                && !InspectorModel.ValueEquals(spec.GetValue(element), value))
            {
                targets.Add((element, spec));
            }
        }

        if (targets.Count == 0)
        {
            return false;
        }

        Checkpoint(coalesce ? $"param:{path}|{string.Join(",", ids)}" : null);
        foreach (var (element, spec) in targets)
        {
            spec.SetValue(element, InspectorModel.CloneValue(value));
            ConfigNormalizer.NormalizeElement(element);
        }

        ContentChanged?.Invoke();
        return true;
    }

    public bool Rename(string id, string name) => SetParam([id], "Name", name.Trim());

    public bool SetVisible(string id, bool visible) => SetParam([id], "Visible", visible);

    /// <summary>Applies a style preset to every selected element of the preset's type as one undo step.</summary>
    public bool ApplyStylePreset(StylePreset preset)
    {
        var targets = SelectedElements.Where(e => e.Type == preset.Type).ToList();
        if (targets.Count == 0)
        {
            return false;
        }

        Checkpoint();
        foreach (var element in targets)
        {
            preset.Apply(element);
            ConfigNormalizer.NormalizeElement(element);
        }

        ContentChanged?.Invoke();
        return true;
    }

    // ---- position ----

    /// <summary>Shifts the selection by whole DIPs. Repeated nudges within a second form one undo step.</summary>
    public void Nudge(double dxDips, double dyDips, double canvasWidth, double canvasHeight)
    {
        if (_selection.Count == 0 || canvasWidth <= 0 || canvasHeight <= 0)
        {
            return;
        }

        Checkpoint("nudge");
        foreach (var element in SelectedElements)
        {
            element.Frame.OffsetX += dxDips / canvasWidth;
            element.Frame.OffsetY += dyDips / canvasHeight;
        }

        ContentChanged?.Invoke();
    }

    /// <summary>Sets offsets to the start frames plus a canvas-DIP delta. Used while dragging; does not checkpoint.</summary>
    public void MoveFrom(IReadOnlyDictionary<string, Frame> start, double dxDips, double dyDips, double canvasWidth, double canvasHeight)
    {
        if (canvasWidth <= 0 || canvasHeight <= 0)
        {
            return;
        }

        foreach (var element in SelectedElements)
        {
            if (start.TryGetValue(element.Id, out var origin))
            {
                element.Frame.OffsetX = origin.OffsetX + dxDips / canvasWidth;
                element.Frame.OffsetY = origin.OffsetY + dyDips / canvasHeight;
            }
        }

        ContentChanged?.Invoke();
    }

    /// <summary>
    /// Gives an element the on-screen rectangle (canvas DIPs) produced by a resize drag. Width and height are
    /// stored in design units; auto-height elements keep following their content.
    /// </summary>
    public void ResizeTo(string id, LayoutRect rect, double scale, double canvasWidth, double canvasHeight)
    {
        var element = Find(id);
        if (element is null || scale <= 0 || canvasWidth <= 0 || canvasHeight <= 0)
        {
            return;
        }

        var frame = element.Frame;
        frame.Width = rect.Width / scale;
        if (!ElementCatalog.AutoHeight(element.Type))
        {
            frame.Height = rect.Height / scale;
        }

        FrameMath.SetTopLeft(frame, rect.Left, rect.Top, rect.Width, rect.Height, canvasWidth, canvasHeight);
        ContentChanged?.Invoke();
    }

    /// <summary>Snaps the selection to one of nine screen positions, inset by <see cref="PresetMargin"/>.</summary>
    public void ApplyPreset(Anchor anchor, double canvasWidth, double canvasHeight)
    {
        if (_selection.Count == 0 || canvasWidth <= 0 || canvasHeight <= 0)
        {
            return;
        }

        Checkpoint();
        var (fx, fy) = FrameMath.Fractions(anchor);
        foreach (var element in SelectedElements)
        {
            element.Frame.Anchor = anchor;
            element.Frame.OffsetX = Inset(fx) * PresetMargin / canvasWidth;
            element.Frame.OffsetY = Inset(fy) * PresetMargin / canvasHeight;
        }

        ContentChanged?.Invoke();

        static double Inset(double fraction) => fraction < 0.25 ? 1 : fraction > 0.75 ? -1 : 0;
    }

    public bool Align(AlignMode mode, Func<string, LayoutRect?> boundsOf, double canvasWidth, double canvasHeight) =>
        Arrange(2, boundsOf, canvasWidth, canvasHeight, list => BatchLayout.Align(list, mode));

    public bool Distribute(bool horizontal, Func<string, LayoutRect?> boundsOf, double canvasWidth, double canvasHeight) =>
        Arrange(3, boundsOf, canvasWidth, canvasHeight, list => BatchLayout.Distribute(list, horizontal));

    private bool Arrange(
        int minimum,
        Func<string, LayoutRect?> boundsOf,
        double canvasWidth,
        double canvasHeight,
        Func<IReadOnlyList<ElementBounds>, (double Left, double Top)[]> compute)
    {
        var targets = new List<(Element Element, LayoutRect Rect)>();
        foreach (var element in SelectedElements)
        {
            if (boundsOf(element.Id) is { } rect)
            {
                targets.Add((element, rect));
            }
        }

        if (targets.Count < minimum || canvasWidth <= 0 || canvasHeight <= 0)
        {
            return false;
        }

        var positions = compute(targets.Select(t => new ElementBounds(t.Rect.Left, t.Rect.Top, t.Rect.Width, t.Rect.Height)).ToList());
        Checkpoint();
        for (var i = 0; i < targets.Count; i++)
        {
            var (element, rect) = targets[i];
            FrameMath.SetTopLeft(element.Frame, positions[i].Left, positions[i].Top, rect.Width, rect.Height, canvasWidth, canvasHeight);
        }

        ContentChanged?.Invoke();
        return true;
    }
}
