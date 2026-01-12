using System.Text;

namespace MlssStudio.Core.Profiles;

public abstract class GameProfile
{
    public abstract string Id { get; }

    public abstract string DisplayName { get; }

    public virtual int BaseAddress => 0x08000000;

    public abstract int RoomCount { get; }

    public abstract int RoomRecordsPointer { get; }

    public abstract int RoomNamePointerTable { get; }

    public abstract int RoomNameCount { get; }

    public abstract int MapLocationPointer { get; }

    public abstract int MapLocationCount { get; }

    public abstract int CollisionTypeTablePointer { get; }

    public abstract int TilesetGroupTableOffset { get; }

    public virtual int PaletteGroupTableOffset => -1;

    public abstract int PaletteDataOffset { get; }

    public abstract int WarpPointerTableOffset { get; }

    public abstract int LayerReferenceTableOffset { get; }

    public abstract int LayerDataPointerTableOffset { get; }

    public abstract int SolidityMapPointerTableOffset { get; }

    [Obsolete("Use SolidityMapPointerTableOffset.")]
    public virtual int TileModPointerTableOffset => SolidityMapPointerTableOffset;

    public virtual int SolidityMetadataPointerTableOffset => -1;

    public virtual int TileModMetadataTableOffset => -1;

    public abstract int TileSetPointerTableOffset { get; }

    public abstract int CompressedImagePointerTableOffset { get; }

    public abstract int AnimatedTilePointerTableOffset { get; }

    public abstract int ExtraTilePointerTableOffset { get; }

    public int ToFileOffset(int memoryPointer) => checked(memoryPointer - BaseAddress);

    public virtual bool IsSupportedRom(ReadOnlySpan<byte> romBytes)
    {
        if (romBytes.Length < 0xB0)
        {
            return false;
        }

        Span<byte> header = stackalloc byte[16];
        romBytes.Slice(0xA0, 16).CopyTo(header);
        var asText = Encoding.ASCII.GetString(header);
        return asText == "MARIO&LUIGIUA88E";
    }
}
