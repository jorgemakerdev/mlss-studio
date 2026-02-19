using MlssStudio.App.Models;
using MlssStudio.Core.Models;

namespace MlssStudio.App.ViewModels;

public sealed class WarpEntryEditorViewModel : BindableBase
{
    private readonly WarpEntry _model;
    private readonly RegisterMutation _registerMutation;

    public WarpEntryEditorViewModel(WarpEntry model, RegisterMutation registerMutation)
    {
        _model = model;
        _registerMutation = registerMutation;
    }

    public WarpEntry Model => _model;

    public int Index
    {
        get => _model.Index;
        set => SetValue(_model.Index, value, v => _model.Index = v, nameof(Index));
    }

    public byte X1
    {
        get => _model.X1;
        set => SetValue(_model.X1, value, v => _model.X1 = v, nameof(X1), $"warp-{Index}-x1");
    }

    public byte Y1
    {
        get => _model.Y1;
        set => SetValue(_model.Y1, value, v => _model.Y1 = v, nameof(Y1), $"warp-{Index}-y1");
    }

    public byte X2
    {
        get => _model.X2;
        set => SetValue(_model.X2, value, v => _model.X2 = v, nameof(X2), $"warp-{Index}-x2");
    }

    public byte Y2
    {
        get => _model.Y2;
        set => SetValue(_model.Y2, value, v => _model.Y2 = v, nameof(Y2), $"warp-{Index}-y2");
    }

    public int TriggerSide
    {
        get => _model.TriggerSide;
        set => SetValue(_model.TriggerSide, value, v => _model.TriggerSide = v, nameof(TriggerSide));
    }

    public int WarpFrom
    {
        get => _model.WarpFrom;
        set => SetValue(_model.WarpFrom, value, v => _model.WarpFrom = v, nameof(WarpFrom));
    }

    public int WarpTo
    {
        get => _model.WarpTo;
        set => SetValue(_model.WarpTo, value, v => _model.WarpTo = v, nameof(WarpTo));
    }

    public int WarpMode
    {
        get => _model.WarpMode;
        set => SetValue(_model.WarpMode, value, v => _model.WarpMode = v, nameof(WarpMode));
    }

    public int WarpFlags
    {
        get => _model.WarpFlags;
        set => SetValue(_model.WarpFlags, value, v => _model.WarpFlags = v, nameof(WarpFlags));
    }

    public int DestinationRoom
    {
        get => _model.DestinationRoom;
        set => SetValue(_model.DestinationRoom, value, v => _model.DestinationRoom = v, nameof(DestinationRoom));
    }

    public int DestinationX
    {
        get => _model.DestinationX;
        set => SetValue(_model.DestinationX, value, v => _model.DestinationX = v, nameof(DestinationX));
    }

    public int DestinationY
    {
        get => _model.DestinationY;
        set => SetValue(_model.DestinationY, value, v => _model.DestinationY = v, nameof(DestinationY));
    }

    public int DestinationZ
    {
        get => _model.DestinationZ;
        set => SetValue(_model.DestinationZ, value, v => _model.DestinationZ = v, nameof(DestinationZ));
    }

    public bool ExtraFlag
    {
        get => _model.ExtraFlag;
        set => SetValue(_model.ExtraFlag, value, v => _model.ExtraFlag = v, nameof(ExtraFlag));
    }

    public bool IsTerminator
    {
        get => _model.IsTerminator;
        set => SetValue(_model.IsTerminator, value, v => _model.IsTerminator = v, nameof(IsTerminator));
    }

    public int Data1Raw => _model.Data1Raw;

    public int Data2Raw => _model.Data2Raw;

    public void RefreshAll()
    {
        RaisePropertyChanged(nameof(Index));
        RaisePropertyChanged(nameof(X1));
        RaisePropertyChanged(nameof(Y1));
        RaisePropertyChanged(nameof(X2));
        RaisePropertyChanged(nameof(Y2));
        RaisePropertyChanged(nameof(TriggerSide));
        RaisePropertyChanged(nameof(WarpFrom));
        RaisePropertyChanged(nameof(WarpTo));
        RaisePropertyChanged(nameof(WarpMode));
        RaisePropertyChanged(nameof(WarpFlags));
        RaisePropertyChanged(nameof(DestinationRoom));
        RaisePropertyChanged(nameof(DestinationX));
        RaisePropertyChanged(nameof(DestinationY));
        RaisePropertyChanged(nameof(DestinationZ));
        RaisePropertyChanged(nameof(ExtraFlag));
        RaisePropertyChanged(nameof(IsTerminator));
        RaisePropertyChanged(nameof(Data1Raw));
        RaisePropertyChanged(nameof(Data2Raw));
    }

    private void SetValue<T>(T oldValue, T newValue, Action<T> setter, string propertyName, string? coalesce = null)
    {
        if (EqualityComparer<T>.Default.Equals(oldValue, newValue))
        {
            return;
        }

        setter(newValue);
        RaisePropertyChanged(propertyName);
        RaisePropertyChanged(nameof(Data1Raw));
        RaisePropertyChanged(nameof(Data2Raw));

        _registerMutation(
            undo: () =>
            {
                setter(oldValue);
                RaisePropertyChanged(propertyName);
                RaisePropertyChanged(nameof(Data1Raw));
                RaisePropertyChanged(nameof(Data2Raw));
            },
            redo: () =>
            {
                setter(newValue);
                RaisePropertyChanged(propertyName);
                RaisePropertyChanged(nameof(Data1Raw));
                RaisePropertyChanged(nameof(Data2Raw));
            },
            coalesce);
    }
}
