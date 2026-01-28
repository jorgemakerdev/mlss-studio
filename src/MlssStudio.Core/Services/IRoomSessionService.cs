using MlssStudio.Core.Models;

namespace MlssStudio.Core.Services;

public interface IRoomSessionService
{
    RoomSession Open(string romPath);

    byte[] ComposeRomBytes(RoomSession session);

    bool IsDirty(RoomSession session);

    void Save(RoomSession session, string? outputPath = null);
}
