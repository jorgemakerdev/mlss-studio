using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public interface IRoomRepository
{
    IReadOnlyList<RoomRecord> LoadRoomRecords(IRomAccessor rom, GameProfile profile);

    IReadOnlyList<RoomNameEntry> LoadRoomNames(IRomAccessor rom, GameProfile profile);

    IReadOnlyList<MapLocation> LoadMapLocations(IRomAccessor rom, GameProfile profile);

    IReadOnlyList<RoomLayerReferences> LoadLayerReferences(IRomAccessor rom, GameProfile profile);

    void SaveRoomRecords(IRomAccessor rom, GameProfile profile, IReadOnlyList<RoomRecord> rooms);

    void SaveRoomNames(IRomAccessor rom, IReadOnlyList<RoomNameEntry> names);

    void SaveMapLocations(IRomAccessor rom, GameProfile profile, IReadOnlyList<MapLocation> mapLocations);

    void SaveLayerReferences(IRomAccessor rom, GameProfile profile, IReadOnlyList<RoomLayerReferences> refs);
}
