using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Configuration;

/// <summary>
/// Snapshot undo stack for the edit session: pushes a deep clone of the whole element
/// list before each mutation; undo pops the latest pre-mutation state. Consecutive pushes
/// sharing a coalescing key within the coalesce window collapse into one entry, so a
/// slider drag or a key-repeat nudge undoes as a single step instead of one entry per tick.
/// Restores are deep-cloned again on pop, so undoing past the same state twice works.
/// </summary>
public sealed class EditUndoStack
{
    /// <summary>Maximum remembered steps; the oldest entries drop off first.</summary>
    public const int DefaultCapacity = 100;

    /// <summary>How long two pushes with the same key count as one continuous gesture, in ms.</summary>
    public const long CoalesceWindowMs = 1000;

    private readonly int _capacity;
    private readonly long _coalesceWindowMs;
    private readonly IClock _clock;
    private readonly List<Entry> _entries = new();

    private readonly record struct Entry(string? Key, long AtMs, List<ElementConfig> Snapshot);

    public EditUndoStack(IClock clock, int capacity = DefaultCapacity, long coalesceWindowMs = CoalesceWindowMs)
    {
        _clock = clock;
        _capacity = capacity;
        _coalesceWindowMs = coalesceWindowMs;
    }

    /// <summary>Whether at least one restoreable state exists.</summary>
    public bool CanUndo => _entries.Count > 0;

    /// <summary>
    /// Records the pre-mutation state. When <paramref name="coalesceKey"/> matches the last
    /// entry's key within the coalesce window, the gesture window just extends: the stored
    /// snapshot stays the gesture's first (true pre-gesture) state, so one undo returns to
    /// before the whole drag/nudge burst.
    /// </summary>
    public void Push(IReadOnlyList<ElementConfig> elements, string? coalesceKey = null)
    {
        var now = _clock.MonotonicMs;
        if (coalesceKey is not null
            && _entries.Count > 0
            && _entries[^1].Key == coalesceKey
            && now - _entries[^1].AtMs <= _coalesceWindowMs)
        {
            _entries[^1] = _entries[^1] with { AtMs = now };
            return;
        }

        _entries.Add(new Entry(coalesceKey, now, Snapshot(elements)));
        if (_entries.Count > _capacity)
        {
            _entries.RemoveAt(0);
        }
    }

    /// <summary>Pops the latest pre-mutation state (fresh clones), or null when the stack is empty.</summary>
    public List<ElementConfig>? TryPop()
    {
        if (_entries.Count == 0)
        {
            return null;
        }

        var entry = _entries[^1];
        _entries.RemoveAt(_entries.Count - 1);
        return entry.Snapshot.Select(ConfigJson.CloneElement).ToList();
    }

    /// <summary>Drops all remembered states (e.g. when an external change invalidates them).</summary>
    public void Clear() => _entries.Clear();

    private static List<ElementConfig> Snapshot(IReadOnlyList<ElementConfig> elements)
        => elements.Select(ConfigJson.CloneElement).ToList();
}
