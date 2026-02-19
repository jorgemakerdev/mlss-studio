namespace MlssStudio.Core.Undo;

public sealed class DelegateUndoAction : IUndoAction
{
    private readonly Action _undo;
    private Action _redo;

    public DelegateUndoAction(Action undo, Action redo)
    {
        _undo = undo;
        _redo = redo;
    }

    public void Undo() => _undo();

    public void Redo() => _redo();

    public bool TryMerge(IUndoAction next)
    {
        if (next is not DelegateUndoAction delegateAction)
        {
            return false;
        }

        _redo = delegateAction._redo;
        return true;
    }
}
