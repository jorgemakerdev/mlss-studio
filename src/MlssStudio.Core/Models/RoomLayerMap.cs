namespace MlssStudio.Core.Models;

public sealed class RoomLayerMap
{
    public short LayerIndex { get; init; }

    public int DataOffset { get; init; }

    public byte WidthScreens { get; init; }

    public byte HeightScreens { get; init; }

    public byte[] RawBytes { get; private set; } = [];

    public ushort[] CellIndices { get; private set; } = [];

    public bool Dirty { get; private set; }

    public int WidthTiles => WidthScreens * 15;

    public int HeightTiles => HeightScreens * 10;

    public ushort GetCell(int x, int y)
    {
        return CellIndices[(y * WidthTiles) + x];
    }

    public void SetCell(int x, int y, ushort value)
    {
        var index = (y * WidthTiles) + x;
        if (CellIndices[index] == value)
        {
            return;
        }

        CellIndices[index] = value;
        Dirty = true;
    }

    public void ReplaceCells(ushort[] values)
    {
        if (values.Length != CellIndices.Length)
        {
            throw new ArgumentException("Layer cell buffer size mismatch.", nameof(values));
        }

        values.AsSpan().CopyTo(CellIndices);
        Dirty = true;
    }

    public byte[] EncodeRawBytes()
    {
        if (!Dirty)
        {
            return (byte[])RawBytes.Clone();
        }

        var encoded = (byte[])RawBytes.Clone();
        if (encoded.Length < 2)
        {
            throw new InvalidDataException($"Layer {LayerIndex} has no room for its dimensions header.");
        }

        var requiredLength = GetRequiredEncodedLength();
        if (requiredLength > encoded.Length)
        {
            throw new InvalidDataException($"Layer {LayerIndex} needs {requiredLength} bytes but its allocation is {encoded.Length} bytes.");
        }

        var widthTiles = WidthTiles;
        var heightTiles = HeightTiles;
        var groupsPerRow = (widthTiles + 3) / 4;
        var pos = 2;

        for (var row = 0; row < heightTiles; row++)
        {
            for (var group = 0; group < groupsPerRow; group++)
            {
                if (pos >= encoded.Length)
                {
                    throw new InvalidDataException($"Layer {LayerIndex} encoding exceeded its allocation.");
                }

                byte header = 0;
                byte low0 = 0;
                byte low1 = 0;
                byte low2 = 0;
                byte low3 = 0;

                for (var lane = 0; lane < 4; lane++)
                {
                    var col = (group * 4) + lane;
                    ushort cell = 0;
                    if (col < widthTiles)
                    {
                        cell = CellIndices[(row * widthTiles) + col];
                    }

                    header |= (byte)(((cell >> 8) & 0x3) << ((3 - lane) * 2));
                    var low = (byte)(cell & 0xFF);
                    switch (lane)
                    {
                        case 0:
                            low0 = low;
                            break;
                        case 1:
                            low1 = low;
                            break;
                        case 2:
                            low2 = low;
                            break;
                        default:
                            low3 = low;
                            break;
                    }
                }

                encoded[pos++] = header;
                if (pos < encoded.Length)
                {
                    encoded[pos++] = low0;
                }

                if (pos < encoded.Length)
                {
                    encoded[pos++] = low1;
                }

                if (pos < encoded.Length)
                {
                    encoded[pos++] = low2;
                }

                if (pos < encoded.Length)
                {
                    encoded[pos++] = low3;
                }
            }
        }

        return encoded;
    }

    public int GetRequiredEncodedLength()
    {
        var groupsPerRow = (WidthTiles + 3) / 4;
        return checked(2 + (HeightTiles * groupsPerRow * 5));
    }

    public void CommitSavedBytes(byte[] rawBytes)
    {
        RawBytes = (byte[])rawBytes.Clone();
        Dirty = false;
    }

    public void MarkClean()
    {
        Dirty = false;
    }

    public static RoomLayerMap Create(short layerIndex, int dataOffset, byte widthScreens, byte heightScreens, byte[] rawBytes, ushort[] cells)
    {
        return new RoomLayerMap
        {
            LayerIndex = layerIndex,
            DataOffset = dataOffset,
            WidthScreens = widthScreens,
            HeightScreens = heightScreens,
            RawBytes = rawBytes,
            CellIndices = cells
        };
    }

    public RoomLayerMap Clone()
    {
        var clone = new RoomLayerMap
        {
            LayerIndex = LayerIndex,
            DataOffset = DataOffset,
            WidthScreens = WidthScreens,
            HeightScreens = HeightScreens,
            RawBytes = (byte[])RawBytes.Clone(),
            CellIndices = (ushort[])CellIndices.Clone()
        };

        if (Dirty)
        {
            clone.Dirty = true;
        }

        return clone;
    }
}
