using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public interface IRoomSolidityService
{
    IReadOnlyDictionary<int, RoomSolidityMap> LoadSolidityMaps(
        IRomAccessor rom,
        GameProfile profile,
        IReadOnlyList<RoomLayerReferences> refs);

    void SaveSolidityMaps(IRomAccessor rom, IReadOnlyDictionary<int, RoomSolidityMap> maps);

    SolidityMetadataLookupResult ResolveSolidityMetadataLookup(
        IRomAccessor rom,
        GameProfile profile,
        byte solidityIndex,
        int solidityValue);
}
