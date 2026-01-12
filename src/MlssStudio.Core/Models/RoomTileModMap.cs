namespace MlssStudio.Core.Models;

[Obsolete("RoomTileModMap is a legacy compatibility wrapper. Use RoomSolidityMap for Solidity map editing paths.")]
public sealed class RoomTileModMap : RoomSolidityMap
{
    public override RoomSolidityMap Clone()
    {
        return CloneLegacy();
    }

    public RoomTileModMap CloneLegacy()
    {
        return new RoomTileModMap
        {
            RoomIndex = RoomIndex,
            DataOffset = DataOffset,
            Width = Width,
            Height = Height,
            Values = (byte[])Values.Clone()
        };
    }

    public static RoomTileModMap FromSolidityMap(RoomSolidityMap map)
    {
        return new RoomTileModMap
        {
            RoomIndex = map.RoomIndex,
            DataOffset = map.DataOffset,
            Width = map.Width,
            Height = map.Height,
            Values = (byte[])map.Values.Clone()
        };
    }
}
