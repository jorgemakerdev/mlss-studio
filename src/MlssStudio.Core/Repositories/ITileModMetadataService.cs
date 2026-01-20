using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public interface ITileModMetadataService
{
    IReadOnlyDictionary<byte, TileModMetadataEntry> LoadTileModMetadataByIndex(
        IRomAccessor rom,
        GameProfile profile,
        IReadOnlyCollection<byte> indices);
}
