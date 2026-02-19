using MlssStudio.App.Models;
using MlssStudio.Core.Models;

namespace MlssStudio.App.ViewModels;

public sealed class TileModCellViewModel : BindableBase
{
    private readonly RoomSolidityMap _map;
    private readonly RegisterMutation _registerMutation;

    public TileModCellViewModel(RoomSolidityMap map, int x, int y, RegisterMutation registerMutation)
    {
        _map = map;
        X = x;
        Y = y;
        _registerMutation = registerMutation;
    }

    public int X { get; }

    public int Y { get; }

    public int Value
    {
        get => _map.Get(X, Y);
        set
        {
            var clamped = Math.Clamp(value, 0, 255);
            var old = _map.Get(X, Y);
            if (old == clamped)
            {
                return;
            }

            _map.Set(X, Y, (byte)clamped);
            RaisePropertyChanged();

            _registerMutation(
                undo: () =>
                {
                    _map.Set(X, Y, old);
                    RaisePropertyChanged(nameof(Value));
                },
                redo: () =>
                {
                    _map.Set(X, Y, (byte)clamped);
                    RaisePropertyChanged(nameof(Value));
                },
                coalesceKey: "solidity-drag");
        }
    }

    public void RefreshValue()
    {
        RaisePropertyChanged(nameof(Value));
    }
}

