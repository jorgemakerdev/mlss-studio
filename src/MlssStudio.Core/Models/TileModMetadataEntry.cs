namespace MlssStudio.Core.Models;

public sealed class TileModMetadataEntry
{
    public byte Index { get; init; }

    public int DataOffset { get; init; }

    public short HeaderValue { get; init; }

    public short Unknown2 { get; init; }

    public short TileSetIndex { get; init; }

    public short Unknown6 { get; init; }

    public TileModMetadataEntry Clone()
    {
        return (TileModMetadataEntry)MemberwiseClone();
    }
}
