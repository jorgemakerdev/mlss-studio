using MlssStudio.App.Models;
using MlssStudio.Core.Models;

namespace MlssStudio.App.ViewModels;

public sealed class RoomRecordEditorViewModel : BindableBase
{
    private readonly RoomRecord _model;
    private readonly RegisterMutation _registerMutation;
    private string _resolvedRoomName = string.Empty;

    public RoomRecordEditorViewModel(RoomRecord model, RegisterMutation registerMutation)
    {
        _model = model;
        _registerMutation = registerMutation;
    }

    public RoomRecord Model => _model;

    public int Index => _model.Index;

    public string ResolvedRoomName
    {
        get => _resolvedRoomName;
        private set
        {
            if (!SetProperty(ref _resolvedRoomName, value))
            {
                return;
            }

            RaisePropertyChanged(nameof(DisplayLabel));
        }
    }

    public string DisplayLabel => $"{Index:000} - {ResolvedRoomName}";

    public byte RoomNameIndex
    {
        get => _model.RoomNameIndex;
        set => SetValue(_model.RoomNameIndex, value, v => _model.RoomNameIndex = v, nameof(RoomNameIndex));
    }

    public byte MapLayoutIndex
    {
        get => _model.MapLayoutIndex;
        set => SetValue(_model.MapLayoutIndex, value, v => _model.MapLayoutIndex = v, nameof(MapLayoutIndex));
    }

    public byte UnderwaterFlags
    {
        get => _model.UnderwaterFlags;
        set => SetValue(_model.UnderwaterFlags, value, v => _model.UnderwaterFlags = v, nameof(UnderwaterFlags));
    }

    public byte CollisionTypeIndex
    {
        get => _model.CollisionTypeIndex;
        set => SetValue(_model.CollisionTypeIndex, value, v => _model.CollisionTypeIndex = v, nameof(CollisionTypeIndex));
    }

    public byte TileSetIndex
    {
        get => _model.TileSetIndex;
        set => SetValue(_model.TileSetIndex, value, v => _model.TileSetIndex = v, nameof(TileSetIndex));
    }

    public byte PaletteIndex
    {
        get => _model.PaletteIndex;
        set => SetValue(_model.PaletteIndex, value, v => _model.PaletteIndex = v, nameof(PaletteIndex));
    }

    public byte SolidityIndex
    {
        get => _model.SolidityIndex;
        set => SetValue(_model.SolidityIndex, value, v => _model.SolidityIndex = v, nameof(SolidityIndex));
    }

    public byte AnimatedTileIndex
    {
        get => _model.AnimatedTileIndex;
        set => SetValue(_model.AnimatedTileIndex, value, v => _model.AnimatedTileIndex = v, nameof(AnimatedTileIndex));
    }

    public byte Unknown1Index
    {
        get => _model.Unknown1Index;
        set => SetValue(_model.Unknown1Index, value, v => _model.Unknown1Index = v, nameof(Unknown1Index));
    }

    public byte LayerBlendIndex
    {
        get => _model.LayerBlendIndex;
        set => SetValue(_model.LayerBlendIndex, value, v => _model.LayerBlendIndex = v, nameof(LayerBlendIndex));
    }

    public byte TileModsIndex
    {
        get => _model.TileModsIndex;
        set => SetValue(_model.TileModsIndex, value, v => _model.TileModsIndex = v, nameof(TileModsIndex));
    }

    public byte Unknown2Index
    {
        get => _model.Unknown2Index;
        set => SetValue(_model.Unknown2Index, value, v => _model.Unknown2Index = v, nameof(Unknown2Index));
    }

    public byte LevelScript1Index
    {
        get => _model.LevelScript1Index;
        set => SetValue(_model.LevelScript1Index, value, v => _model.LevelScript1Index = v, nameof(LevelScript1Index));
    }

    public byte LevelScript2Index
    {
        get => _model.LevelScript2Index;
        set => SetValue(_model.LevelScript2Index, value, v => _model.LevelScript2Index = v, nameof(LevelScript2Index));
    }

    public short MapScriptIndex
    {
        get => _model.MapScriptIndex;
        set => SetValue(_model.MapScriptIndex, value, v => _model.MapScriptIndex = v, nameof(MapScriptIndex));
    }

    public short NpcIndex
    {
        get => _model.NpcIndex;
        set => SetValue(_model.NpcIndex, value, v => _model.NpcIndex = v, nameof(NpcIndex));
    }

    public byte LevelScript3Index
    {
        get => _model.LevelScript3Index;
        set => SetValue(_model.LevelScript3Index, value, v => _model.LevelScript3Index = v, nameof(LevelScript3Index));
    }

    public byte LevelScript4Index
    {
        get => _model.LevelScript4Index;
        set => SetValue(_model.LevelScript4Index, value, v => _model.LevelScript4Index = v, nameof(LevelScript4Index));
    }

    public byte SongIndex
    {
        get => _model.SongIndex;
        set => SetValue(_model.SongIndex, value, v => _model.SongIndex = v, nameof(SongIndex));
    }

    public byte Unknown3Index
    {
        get => _model.Unknown3Index;
        set => SetValue(_model.Unknown3Index, value, v => _model.Unknown3Index = v, nameof(Unknown3Index));
    }

    public short ItemBlockIndex
    {
        get => _model.ItemBlockIndex;
        set => SetValue(_model.ItemBlockIndex, value, v => _model.ItemBlockIndex = v, nameof(ItemBlockIndex));
    }

    public void UpdateResolvedRoomName(string value)
    {
        ResolvedRoomName = string.IsNullOrWhiteSpace(value) ? "(unnamed)" : value;
    }

    private void SetValue<T>(T oldValue, T newValue, Action<T> setter, string propertyName)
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
            });
    }

    public override string ToString()
    {
        return DisplayLabel;
    }
}
