using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public sealed class RoomMapService : IRoomMapService
{
    private const int LayerBlobSize = 2402;

    public IReadOnlyDictionary<short, RoomLayerMap> LoadLayerMaps(
        IRomAccessor rom,
        GameProfile profile,
        IReadOnlyList<RoomLayerReferences> refs)
    {
        var maps = new Dictionary<short, RoomLayerMap>();

        for (var i = 0; i < refs.Count; i++)
        {
            TryLoadLayerMap(refs[i].Layer1Index, rom, profile, maps);
            TryLoadLayerMap(refs[i].Layer2Index, rom, profile, maps);
            TryLoadLayerMap(refs[i].Layer3Index, rom, profile, maps);
        }

        return maps;
    }

    public void SaveLayerMaps(IRomAccessor rom, IReadOnlyDictionary<short, RoomLayerMap> layerMaps)
    {
        foreach (var map in layerMaps.Values)
        {
            var encoded = map.EncodeRawBytes();
            if (encoded.Length == 0)
            {
                throw new InvalidDataException($"Layer {map.LayerIndex} has an empty data allocation.");
            }

            if (map.DataOffset < 0 || map.DataOffset + encoded.Length > rom.Length)
            {
                throw new InvalidDataException($"Layer {map.LayerIndex} write is outside ROM bounds.");
            }

            encoded.AsSpan().CopyTo(rom.AsSpan().Slice(map.DataOffset, encoded.Length));
        }
    }

    private static void TryLoadLayerMap(
        short layerIndex,
        IRomAccessor rom,
        GameProfile profile,
        Dictionary<short, RoomLayerMap> maps)
    {
        if (layerIndex < 0 || maps.ContainsKey(layerIndex))
        {
            return;
        }

        var pointerOffset = profile.LayerDataPointerTableOffset + (layerIndex * 4);
        if (pointerOffset < 0 || pointerOffset + 4 > rom.Length)
        {
            return;
        }

        var rel = rom.ReadInt32(pointerOffset);
        var dataOffset = profile.LayerDataPointerTableOffset + rel;
        if (dataOffset < 0 || dataOffset >= rom.Length)
        {
            return;
        }

        var available = Math.Min(LayerBlobSize, rom.Length - dataOffset);
        if (available != LayerBlobSize)
        {
            return;
        }

        var raw = new byte[LayerBlobSize];
        rom.AsReadOnlySpan().Slice(dataOffset, available).CopyTo(raw);

        var widthScreens = raw[0];
        var heightScreens = raw[1];
        var cells = DecodeLayerCells(raw, widthScreens, heightScreens);

        maps[layerIndex] = RoomLayerMap.Create(layerIndex, dataOffset, widthScreens, heightScreens, raw, cells);
    }

    private static ushort[] DecodeLayerCells(ReadOnlySpan<byte> raw, byte widthScreens, byte heightScreens)
    {
        var widthTiles = widthScreens * 15;
        var heightTiles = heightScreens * 10;
        if (widthTiles <= 0 || heightTiles <= 0)
        {
            return [];
        }

        var cells = new ushort[widthTiles * heightTiles];
        var groupsPerRow = (widthTiles + 3) / 4;
        var pos = 2;

        for (var row = 0; row < heightTiles; row++)
        {
            for (var group = 0; group < groupsPerRow; group++)
            {
                if (pos >= raw.Length)
                {
                    throw new InvalidDataException("Layer data is truncated before a group header.");
                }

                var packed = raw[pos++];
                for (var lane = 0; lane < 4; lane++)
                {
                    if (pos >= raw.Length)
                    {
                        throw new InvalidDataException("Layer data is truncated inside a tile group.");
                    }

                    var low = raw[pos++];
                    var col = (group * 4) + lane;
                    if (col >= widthTiles)
                    {
                        continue;
                    }

                    var high = (packed >> ((3 - lane) * 2)) & 0x3;
                    cells[(row * widthTiles) + col] = (ushort)((high << 8) | low);
                }
            }
        }

        return cells;
    }
}
