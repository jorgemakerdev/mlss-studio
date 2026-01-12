namespace MlssStudio.Core.Profiles;

public sealed class MlssUsA88EProfile : GameProfile
{
    public static MlssUsA88EProfile Instance { get; } = new();

    private MlssUsA88EProfile()
    {
    }

    public override string Id => "MLSS_US_A88E";

    public override string DisplayName => "Mario & Luigi: Superstar Saga (USA, A88E)";

    public override int RoomCount => 529;

    public override int RoomRecordsPointer => 0x083A78D4;

    public override int RoomNamePointerTable => 0x083C03E8;

    public override int RoomNameCount => 101;

    public override int MapLocationPointer => 0x083BADD4;

    public override int MapLocationCount => 54;

    public override int CollisionTypeTablePointer => 0x083AAA6C;

    public override int TilesetGroupTableOffset => 0x003AAC4C;

    public override int PaletteGroupTableOffset => 0x003AAD68;

    public override int PaletteDataOffset => 0x008C88C8;

    public override int WarpPointerTableOffset => 0x003AF418;

    public override int LayerReferenceTableOffset => 0x003AAE08;

    public override int LayerDataPointerTableOffset => 0x00754D74;

    public override int SolidityMapPointerTableOffset => 0x008E08E0;

    public override int SolidityMetadataPointerTableOffset => 0x003AAA40;

    public override int TileModMetadataTableOffset => 0x003B7108;

    public override int TileSetPointerTableOffset => 0x006FFC20;

    public override int CompressedImagePointerTableOffset => 0x006527F4;

    public override int AnimatedTilePointerTableOffset => 0x00940C9C;

    public override int ExtraTilePointerTableOffset => 0x009744D0;

    public override bool IsSupportedRom(ReadOnlySpan<byte> romBytes)
    {
        return romBytes.Length >= 0x00980000 && base.IsSupportedRom(romBytes);
    }
}
