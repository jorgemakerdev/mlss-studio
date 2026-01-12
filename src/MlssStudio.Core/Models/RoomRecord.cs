namespace MlssStudio.Core.Models;

public sealed class RoomRecord
{
    public int Index { get; init; }

    public byte RoomNameIndex { get; set; }

    public byte MapLayoutIndex { get; set; }

    public byte UnderwaterFlags { get; set; }

    public byte CollisionTypeIndex { get; set; }

    public byte TileSetIndex { get; set; }

    public byte PaletteIndex { get; set; }

    public byte SolidityIndex { get; set; }

    public byte AnimatedTileIndex { get; set; }

    public byte Unknown1Index { get; set; }

    public byte LayerBlendIndex { get; set; }

    public byte TileModsIndex { get; set; }

    public byte Unknown2Index { get; set; }

    public byte LevelScript1Index { get; set; }

    public byte LevelScript2Index { get; set; }

    public short MapScriptIndex { get; set; }

    public short NpcIndex { get; set; }

    public byte LevelScript3Index { get; set; }

    public byte LevelScript4Index { get; set; }

    public byte SongIndex { get; set; }

    public byte Unknown3Index { get; set; }

    public short ItemBlockIndex { get; set; }

    public RoomRecord Clone()
    {
        return (RoomRecord)MemberwiseClone();
    }
}
