namespace LyricOverlay.Core.Configuration;

/// <summary>Z-order move of one element among its siblings, in editor terms.</summary>
public enum LayerMove
{
    ToBack,
    Backward,
    Forward,
    ToFront,
}

/// <summary>
/// Pure reordering of the element list, which defines the canvas z-order: the list order
/// maps to z-index, first = furthest back. The host applies the same move to both the
/// config list and its visual list so the two stay in sync.
/// </summary>
public static class LayerOrder
{
    /// <summary>
    /// Moves the item at <paramref name="index"/> as <paramref name="move"/> requests.
    /// Returns whether the list changed (already-front items moved forward are a no-op).
    /// </summary>
    public static bool Move<T>(IList<T> list, int index, LayerMove move)
    {
        if (index < 0 || index >= list.Count)
        {
            return false;
        }

        var target = move switch
        {
            LayerMove.ToBack => 0,
            LayerMove.Backward => index - 1,
            LayerMove.Forward => index + 1,
            LayerMove.ToFront => list.Count - 1,
            _ => index,
        };
        if (target == index)
        {
            return false;
        }

        var item = list[index];
        list.RemoveAt(index);
        list.Insert(target, item);
        return true;
    }

    /// <summary>
    /// Moves the item at <paramref name="fromIndex"/> to the slot at <paramref name="toIndex"/>
    /// (the drop-target index, as in "insert before this position"), clamped to the list.
    /// Returns whether the list changed.
    /// </summary>
    public static bool MoveTo<T>(IList<T> list, int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= list.Count || list.Count < 2)
        {
            return false;
        }

        toIndex = Math.Clamp(toIndex, 0, list.Count - 1);
        if (toIndex == fromIndex)
        {
            return false;
        }

        var item = list[fromIndex];
        list.RemoveAt(fromIndex);
        list.Insert(toIndex, item);
        return true;
    }
}
