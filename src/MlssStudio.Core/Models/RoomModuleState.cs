namespace MlssStudio.Core.Models;

public sealed class RoomModuleState
{
    public required IReadOnlyList<RoomRecord> Rooms { get; init; }

    public required IReadOnlyList<RoomNameEntry> RoomNames { get; init; }

    public required IReadOnlyList<MapLocation> MapLocations { get; init; }

    public required IReadOnlyList<RoomLayerReferences> LayerReferences { get; init; }

    public required IReadOnlyDictionary<int, IReadOnlyList<WarpEntry>> RoomWarps { get; init; }

    public required IReadOnlyDictionary<int, RoomSolidityMap> RoomSolidityMaps { get; init; }

    public required IReadOnlyDictionary<byte, TileModMetadataEntry> TileModMetadataByIndex { get; init; }

    public required IReadOnlyDictionary<short, RoomLayerMap> LayerMaps { get; init; }

    [Obsolete("Use RoomSolidityMaps. This alias is kept for compatibility.")]
    public IReadOnlyDictionary<int, RoomTileModMap> RoomTileMods => RoomSolidityMaps
        .ToDictionary(kvp => kvp.Key, kvp => RoomTileModMap.FromSolidityMap(kvp.Value));

    public RoomModuleState DeepClone()
    {
        return new RoomModuleState
        {
            Rooms = Rooms.Select(r => r.Clone()).ToList(),
            RoomNames = RoomNames.Select(r => r.Clone()).ToList(),
            MapLocations = MapLocations.Select(r => r.Clone()).ToList(),
            LayerReferences = LayerReferences.Select(r => r.Clone()).ToList(),
            RoomWarps = RoomWarps.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyList<WarpEntry>)kvp.Value.Select(w => w.Clone()).ToList()),
            RoomSolidityMaps = RoomSolidityMaps.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone()),
            TileModMetadataByIndex = TileModMetadataByIndex.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone()),
            LayerMaps = LayerMaps.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone())
        };
    }
}
