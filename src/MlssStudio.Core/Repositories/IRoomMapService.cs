using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public interface IRoomMapService
{
    IReadOnlyDictionary<short, RoomLayerMap> LoadLayerMaps(
        IRomAccessor rom,
        GameProfile profile,
        IReadOnlyList<RoomLayerReferences> refs);

    void SaveLayerMaps(IRomAccessor rom, IReadOnlyDictionary<short, RoomLayerMap> layerMaps);
}
