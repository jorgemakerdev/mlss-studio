using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public interface IWarpRepository
{
    IReadOnlyDictionary<int, IReadOnlyList<WarpEntry>> LoadWarps(IRomAccessor rom, GameProfile profile, IReadOnlyList<RoomRecord> rooms);

    void SaveWarps(IRomAccessor rom, GameProfile profile, IReadOnlyDictionary<int, IReadOnlyList<WarpEntry>> roomWarps);
}
