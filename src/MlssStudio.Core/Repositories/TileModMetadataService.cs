using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public sealed class TileModMetadataService : ITileModMetadataService
{
    public IReadOnlyDictionary<byte, TileModMetadataEntry> LoadTileModMetadataByIndex(
        IRomAccessor rom,
        GameProfile profile,
        IReadOnlyCollection<byte> indices)
    {
        var result = new Dictionary<byte, TileModMetadataEntry>();
        if (profile.TileModMetadataTableOffset < 0)
        {
            return result;
        }

        foreach (var index in indices.Distinct())
        {
            var offset = profile.TileModMetadataTableOffset + (index * 8);
            if (offset < 0 || offset + 8 > rom.Length)
            {
                continue;
            }

            result[index] = new TileModMetadataEntry
            {
                Index = index,
                DataOffset = offset,
                HeaderValue = rom.ReadInt16(offset + 0),
                Unknown2 = rom.ReadInt16(offset + 2),
                TileSetIndex = rom.ReadInt16(offset + 4),
                Unknown6 = rom.ReadInt16(offset + 6)
            };
        }

        return result;
    }
}
