namespace MlssStudio.Core.Undo;

public interface IUndoAction
{
    void Undo();

    void Redo();

    bool TryMerge(IUndoAction next);
}
