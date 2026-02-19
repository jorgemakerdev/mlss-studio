using MlssStudio.App.Models;
using MlssStudio.Core.Models;

namespace MlssStudio.App.ViewModels;

public sealed class MapLocationEditorViewModel : BindableBase
{
    private readonly MapLocation _model;
    private readonly RegisterMutation _registerMutation;

    public MapLocationEditorViewModel(MapLocation model, RegisterMutation registerMutation)
    {
        _model = model;
        _registerMutation = registerMutation;
    }

    public MapLocation Model => _model;

    public int Index => _model.Index;

    public byte X
    {
        get => _model.X;
        set => SetValue(_model.X, value, v => _model.X = v, nameof(X), $"locx-{Index}");
    }

    public byte Y
    {
        get => _model.Y;
        set => SetValue(_model.Y, value, v => _model.Y = v, nameof(Y), $"locy-{Index}");
    }

    public short RoomNameIndex
    {
        get => _model.RoomNameIndex;
        set => SetValue(_model.RoomNameIndex, value, v => _model.RoomNameIndex = v, nameof(RoomNameIndex), $"locname-{Index}");
    }

    private void SetValue<T>(T oldValue, T newValue, Action<T> setter, string propertyName, string coalesce)
    {
        if (EqualityComparer<T>.Default.Equals(oldValue, newValue))
        {
            return;
        }

        setter(newValue);
        RaisePropertyChanged(propertyName);

        _registerMutation(
            undo: () =>
            {
                setter(oldValue);
                RaisePropertyChanged(propertyName);
            },
            redo: () =>
            {
                setter(newValue);
                RaisePropertyChanged(propertyName);
            },
            coalesce);
    }
}
