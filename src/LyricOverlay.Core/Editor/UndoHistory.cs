using LyricOverlay.Core.Playback;

namespace LyricOverlay.Core.Editor;

/// <summary>
/// Snapshot undo/redo history. The caller passes a snapshot it will not mutate afterwards
/// (typically a deep clone); <see cref="Undo"/> and <see cref="Redo"/> hand snapshots back.
/// Consecutive <see cref="Record"/> calls with the same coalesce key inside the window collapse
/// into one entry, so a drag or a key-repeat nudge undoes as a single step.
/// </summary>
public sealed class UndoHistory<T> where T : class
{
    public const int DefaultCapacity = 100;

    /// <summary>How long two records with the same key count as one gesture, in ms.</summary>
    public const long DefaultCoalesceMs = 1000;

    private readonly IClock _clock;
    private readonly int _capacity;
    private readonly long _coalesceMs;
    private readonly List<Entry> _undo = new();
    private readonly List<T> _redo = new();

    private readonly record struct Entry(string? Key, long AtMs, T Snapshot);

    public UndoHistory(IClock clock, int capacity = DefaultCapacity, long coalesceMs = DefaultCoalesceMs)
    {
        _clock = clock;
        _capacity = capacity;
        _coalesceMs = coalesceMs;
    }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Records the state before a mutation and clears the redo list. When the key matches the
    /// previous entry inside the coalesce window, the earlier snapshot (the true pre-gesture
    /// state) is kept and only the window is extended.
    /// </summary>
    public void Record(T before, string? coalesceKey = null)
    {
        _redo.Clear();
        var now = _clock.MonotonicMs;
        if (coalesceKey is not null
            && _undo.Count > 0
            && _undo[^1].Key == coalesceKey
            && now - _undo[^1].AtMs <= _coalesceMs)
        {
            _undo[^1] = _undo[^1] with { AtMs = now };
            return;
        }

        _undo.Add(new Entry(coalesceKey, now, before));
        if (_undo.Count > _capacity)
        {
            _undo.RemoveAt(0);
        }
    }

    /// <summary>Returns the previous snapshot and remembers <paramref name="current"/> for redo; null when empty.</summary>
    public T? Undo(T current)
    {
        if (_undo.Count == 0)
        {
            return null;
        }

        var entry = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(current);
        return entry.Snapshot;
    }

    /// <summary>Returns the snapshot undone last and remembers <paramref name="current"/> for undo; null when empty.</summary>
    public T? Redo(T current)
    {
        if (_redo.Count == 0)
        {
            return null;
        }

        var snapshot = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        // A redo step is its own gesture: never coalesce it with an earlier burst.
        _undo.Add(new Entry(null, long.MinValue / 2, current));
        return snapshot;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
