using System.Collections.Generic;

namespace MlssStudio.Core.Undo;

public sealed class UndoManager : IUndoManager
{
    private readonly List<HistoryEntry> _history = [];
    private int _cursor;
    private long _nextStateId = 1;
    private long _checkpointStateId;

    public UndoManager(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        Capacity = capacity;
    }

    public int Capacity { get; }

    public int Version { get; private set; }

    public bool IsAtCheckpoint => CurrentStateId == _checkpointStateId;

    public bool CanUndo => _cursor > 0;

    public bool CanRedo => _cursor < _history.Count;

    public void Push(IUndoAction action, string? coalesceKey = null)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (_cursor < _history.Count)
        {
            _history.RemoveRange(_cursor, _history.Count - _cursor);
        }

        if (coalesceKey is not null &&
            !IsAtCheckpoint &&
            _cursor > 0 &&
            _history[_cursor - 1].CoalesceKey == coalesceKey &&
            _history[_cursor - 1].Action.TryMerge(action))
        {
            var merged = _history[_cursor - 1];
            _history[_cursor - 1] = merged with { AfterStateId = _nextStateId++ };
            Version++;
            return;
        }

        _history.Add(new HistoryEntry(action, coalesceKey, CurrentStateId, _nextStateId++));
        _cursor++;

        if (_history.Count > Capacity)
        {
            _history.RemoveAt(0);
            _cursor--;
        }

        Version++;
    }

    public void Undo()
    {
        if (!CanUndo)
        {
            return;
        }

        var item = _history[_cursor - 1];
        item.Action.Undo();
        _cursor--;
        Version++;
    }

    public void Redo()
    {
        if (!CanRedo)
        {
            return;
        }

        var item = _history[_cursor];
        item.Action.Redo();
        _cursor++;
        Version++;
    }

    public void MarkCheckpoint()
    {
        _checkpointStateId = CurrentStateId;
    }

    public void Clear()
    {
        _history.Clear();
        _cursor = 0;
        _nextStateId = 1;
        _checkpointStateId = 0;
        Version++;
    }

    private long CurrentStateId => _cursor == 0 ? 0 : _history[_cursor - 1].AfterStateId;

    private sealed record HistoryEntry(
        IUndoAction Action,
        string? CoalesceKey,
        long BeforeStateId,
        long AfterStateId);
}
