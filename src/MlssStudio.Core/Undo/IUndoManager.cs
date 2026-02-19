namespace MlssStudio.Core.Undo;

public interface IUndoManager
{
    int Capacity { get; }

    int Version { get; }

    bool IsAtCheckpoint { get; }

    bool CanUndo { get; }

    bool CanRedo { get; }

    void Push(IUndoAction action, string? coalesceKey = null);

    void Undo();

    void Redo();

    void MarkCheckpoint();

    void Clear();
}
