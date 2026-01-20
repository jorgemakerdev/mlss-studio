using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public sealed class RoomSolidityService : IRoomSolidityService
{
    public IReadOnlyDictionary<int, RoomSolidityMap> LoadSolidityMaps(
        IRomAccessor rom,
        GameProfile profile,
        IReadOnlyList<RoomLayerReferences> refs)
    {
        var maps = new Dictionary<int, RoomSolidityMap>(refs.Count);

        for (var i = 0; i < refs.Count; i++)
        {
            var roomRef = refs[i];
            if (roomRef.SolidityMapIndex < 0)
            {
                continue;
            }

            var tableOffset = profile.SolidityMapPointerTableOffset;
            var entryOffset = tableOffset + (roomRef.SolidityMapIndex * 4);
            if (entryOffset + 4 > rom.Length)
            {
                continue;
            }

            var rel = rom.ReadInt32(entryOffset);
            var dataOffset = tableOffset + rel;
            if (dataOffset < 0 || dataOffset >= rom.Length)
            {
                continue;
            }

            var maxLen = EstimateSolidityMapLength(rom, tableOffset, roomRef.SolidityMapIndex, dataOffset);
            if (maxLen <= 0)
            {
                continue;
            }

            var (width, height, dimensionsVerified) = GuessDimensions(rom, profile, roomRef, maxLen);
            var required = width * height;
            if (required > maxLen)
            {
                height = Math.Max(1, maxLen / width);
                required = width * height;
            }

            if (required <= 0)
            {
                continue;
            }

            var values = rom.AsReadOnlySpan().Slice(dataOffset, required).ToArray();
            maps[i] = new RoomSolidityMap
            {
                RoomIndex = i,
                DataOffset = dataOffset,
                Width = width,
                Height = height,
                AllocatedLength = maxLen,
                IsWriteSafe = dimensionsVerified && required <= maxLen,
                Values = values
            };
        }

        return maps;
    }

    public void SaveSolidityMaps(IRomAccessor rom, IReadOnlyDictionary<int, RoomSolidityMap> maps)
    {
        foreach (var map in maps.Values)
        {
            if (!map.IsWriteSafe)
            {
                continue;
            }

            var len = map.Width * map.Height;
            if (len <= 0)
            {
                throw new InvalidDataException($"Room {map.RoomIndex} solidity dimensions are invalid.");
            }

            if (len > map.AllocatedLength || map.Values.Length < len || map.DataOffset < 0 || map.DataOffset + len > rom.Length)
            {
                throw new InvalidDataException($"Room {map.RoomIndex} solidity write exceeds its verified allocation.");
            }

            map.Values.AsSpan(0, len).CopyTo(rom.AsSpan().Slice(map.DataOffset, len));
        }
    }

    public SolidityMetadataLookupResult ResolveSolidityMetadataLookup(
        IRomAccessor rom,
        GameProfile profile,
        byte solidityIndex,
        int solidityValue)
    {
        if (profile.SolidityMetadataPointerTableOffset < 0)
        {
            return Failure("Solidity metadata pointer table is unavailable for this profile.");
        }

        var pointerAddress = profile.SolidityMetadataPointerTableOffset + (solidityIndex * 4);
        if (pointerAddress < 0 || pointerAddress + 4 > rom.Length)
        {
            return Failure("Solidity metadata pointer is out of ROM bounds.");
        }

        var pointerValue = rom.ReadInt32(pointerAddress);
        if (!TryResolvePointer(rom, profile, pointerValue, out var pointerFileOffset))
        {
            return Failure("Failed to resolve Solidity metadata pointer.");
        }

        var clampedValue = Math.Clamp(solidityValue, 0, 255);
        var valueOffset = pointerFileOffset + (clampedValue * 4);
        if (valueOffset < 0 || valueOffset + 4 > rom.Length)
        {
            return Failure("Requested Solidity value metadata is out of ROM bounds.");
        }

        var resolvedValue = rom.ReadInt32(valueOffset);

        return new SolidityMetadataLookupResult
        {
            Success = true,
            StatusMessage = "Resolved Solidity metadata pointer chain.",
            SolidityValuePointerAddress = pointerAddress + profile.BaseAddress,
            SolidityValuePointerFileOffset = pointerAddress,
            ResolvedMetadataAddress = pointerValue + (clampedValue * 4),
            ResolvedMetadataValue = resolvedValue
        };
    }

    private static (int width, int height, bool verified) GuessDimensions(
        IRomAccessor rom,
        GameProfile profile,
        RoomLayerReferences roomRef,
        int maxLen)
    {
        var layerIndex = roomRef.Layer1Index >= 0 ? roomRef.Layer1Index : roomRef.Layer3Index;
        if (layerIndex >= 0)
        {
            var pointerOffset = profile.LayerDataPointerTableOffset + (layerIndex * 4);
            if (pointerOffset + 4 <= rom.Length)
            {
                var rel = rom.ReadInt32(pointerOffset);
                var layerDataOffset = profile.LayerDataPointerTableOffset + rel;
                if (layerDataOffset + 2 <= rom.Length)
                {
                    var wRaw = rom.ReadByte(layerDataOffset);
                    var hRaw = rom.ReadByte(layerDataOffset + 1);
                    var w = Math.Clamp(wRaw * 15, 8, 256);
                    var h = Math.Clamp(hRaw * 10, 8, 256);
                    if (w * h <= maxLen)
                    {
                        return (w, h, true);
                    }
                }
            }
        }

        var fallbackWidth = 32;
        var fallbackHeight = Math.Max(1, Math.Min(32, maxLen / fallbackWidth));
        return (fallbackWidth, fallbackHeight, false);
    }

    private static int EstimateSolidityMapLength(IRomAccessor rom, int tableOffset, int solidityMapIndex, int currentDataOffset)
    {
        var nextEntryOffset = tableOffset + ((solidityMapIndex + 1) * 4);
        if (nextEntryOffset + 4 <= rom.Length)
        {
            var nextRel = rom.ReadInt32(nextEntryOffset);
            var nextDataOffset = tableOffset + nextRel;
            if (nextDataOffset > currentDataOffset && nextDataOffset <= rom.Length)
            {
                return nextDataOffset - currentDataOffset;
            }
        }

        return Math.Min(4096, rom.Length - currentDataOffset);
    }

    private static bool TryResolvePointer(IRomAccessor rom, GameProfile profile, int pointer, out int offset)
    {
        offset = -1;

        if (pointer <= 0)
        {
            return false;
        }

        if (pointer >= profile.BaseAddress)
        {
            var mapped = profile.ToFileOffset(pointer);
            if (mapped >= 0 && mapped < rom.Length)
            {
                offset = mapped;
                return true;
            }

            return false;
        }

        if (pointer < rom.Length)
        {
            offset = pointer;
            return true;
        }

        return false;
    }

    private static SolidityMetadataLookupResult Failure(string message)
    {
        return new SolidityMetadataLookupResult
        {
            Success = false,
            StatusMessage = message
        };
    }
}
