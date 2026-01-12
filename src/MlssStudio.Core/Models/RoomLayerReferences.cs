namespace MlssStudio.Core.Models;

public sealed class RoomLayerReferences
{
    private short _solidityMapIndex;

    public int RoomIndex { get; init; }

    public short Layer1Index { get; set; }

    public short Layer2Index { get; set; }

    public short Layer3Index { get; set; }

    public short SolidityMapIndex
    {
        get => _solidityMapIndex;
        set => _solidityMapIndex = value;
    }

    [Obsolete("Use SolidityMapIndex. This member is kept for compatibility while App bindings migrate.")]
    public short TileModIndex
    {
        get => _solidityMapIndex;
        set => _solidityMapIndex = value;
    }

    public RoomLayerReferences Clone()
    {
        return (RoomLayerReferences)MemberwiseClone();
    }
}
