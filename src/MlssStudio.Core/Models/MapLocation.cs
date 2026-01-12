namespace MlssStudio.Core.Models;

public sealed class MapLocation
{
    public int Index { get; init; }

    public byte X { get; set; }

    public byte Y { get; set; }

    public short RoomNameIndex { get; set; }

    public MapLocation Clone()
    {
        return (MapLocation)MemberwiseClone();
    }
}
