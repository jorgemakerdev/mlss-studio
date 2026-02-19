using MlssStudio.App.Models;
using MlssStudio.Core.Models;

namespace MlssStudio.App.ViewModels;

public sealed class RoomNameEntryEditorViewModel : BindableBase
{
    private readonly RoomNameEntry _model;
    private readonly RegisterMutation _registerMutation;

    public RoomNameEntryEditorViewModel(RoomNameEntry model, RegisterMutation registerMutation)
    {
        _model = model;
        _registerMutation = registerMutation;
    }

    public RoomNameEntry Model => _model;

    public int Index => _model.Index;

    public bool Writable => _model.Writable;

    public int MaxLengthBytes => _model.MaxLengthBytes;

    public string Text
    {
        get => _model.Text;
        set
        {
            if (_model.Text == value)
            {
                return;
            }

            var old = _model.Text;
            _model.Text = value;
            RaisePropertyChanged();

            _registerMutation(
                undo: () =>
                {
                    _model.Text = old;
                    RaisePropertyChanged(nameof(Text));
                },
                redo: () =>
                {
                    _model.Text = value;
                    RaisePropertyChanged(nameof(Text));
                },
                coalesceKey: $"name-{Index}");
        }
    }

    public override string ToString() => $"{Index:X2} - {Text}";
}
