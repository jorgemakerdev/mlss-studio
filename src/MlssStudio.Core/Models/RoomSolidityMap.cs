namespace MlssStudio.Core.Models;

public class RoomSolidityMap
{
    public int RoomIndex { get; init; }

    public int DataOffset { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public int AllocatedLength { get; init; } = int.MaxValue;

    public bool IsWriteSafe { get; init; } = true;

    public byte[] Values { get; init; } = [];

    public byte Get(int x, int y)
    {
        return Values[(y * Width) + x];
    }

    public void Set(int x, int y, byte value)
    {
        Values[(y * Width) + x] = value;
    }

    public virtual RoomSolidityMap Clone()
    {
        return new RoomSolidityMap
        {
            RoomIndex = RoomIndex,
            DataOffset = DataOffset,
            Width = Width,
            Height = Height,
            AllocatedLength = AllocatedLength,
            IsWriteSafe = IsWriteSafe,
            Values = (byte[])Values.Clone()
        };
    }
}
