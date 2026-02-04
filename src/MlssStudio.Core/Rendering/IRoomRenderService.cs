using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Rendering;

public interface IRoomRenderService
{
    RoomRenderFrame RenderRoom(
        IRomAccessor rom,
        GameProfile profile,
        RoomModuleState state,
        int roomIndex,
        RoomRenderOptions options);

    void InvalidateRoom(int roomIndex);

    void InvalidateLayer(short layerIndex);

    void InvalidateTilesetGroup(byte tilesetGroupIndex);

    void Clear();
}
