namespace MlssStudio.Core.ReverseEngineering;

public static class SolidityReferenceCatalog
{
    public const int LayerReferenceTableOffset = 0x003AAE08;

    public const int SolidityMapPointerTableOffset = 0x008E08E0;

    public const int SolidityMetadataPointerTableOffset = 0x003AAA40;

    public const int TileModMetadataTableOffset = 0x003B7108;

    public static IReadOnlyList<SolidityFunctionReference> OriginalRoomPropertiesFunctions =>
    [
        new SolidityFunctionReference(
            MethodName: "NumericUpDown13_ValueChanged",
            Purpose: "Updates room-level solidind byte (room record +6).",
            Addresses: ["RoomRecord+0x06"]),
        new SolidityFunctionReference(
            MethodName: "MapLayer_Click",
            Purpose: "Writes per-cell Solidity value through LayerRef(+6) -> 0x008E08E0 pointer table.",
            Addresses: ["0x003AAE08", "0x008E08E0"]),
        new SolidityFunctionReference(
            MethodName: "PictureBox7_Paint",
            Purpose: "Reads and overlays per-cell Solidity bytes for the current room.",
            Addresses: ["0x003AAE08", "0x008E08E0"]),
        new SolidityFunctionReference(
            MethodName: "NumericUpDown30_ValueChanged",
            Purpose: "Resolves Solidity metadata pointer chain using solidind via 0x003AAA40.",
            Addresses: ["0x003AAA40"]),
        new SolidityFunctionReference(
            MethodName: "NumericUpDown17_ValueChanged",
            Purpose: "Reads Tile Mods metadata entry (+4) and drives legacy tileset selector, separate from Solidity editing.",
            Addresses: ["0x003B7108"]),
        new SolidityFunctionReference(
            MethodName: "loadtmods",
            Purpose: "Dead-read path: reads 0x003B7108+(index*8)+0 and does not consume the value.",
            Addresses: ["0x003B7108"])
    ];
}

public sealed record SolidityFunctionReference(string MethodName, string Purpose, IReadOnlyList<string> Addresses);
