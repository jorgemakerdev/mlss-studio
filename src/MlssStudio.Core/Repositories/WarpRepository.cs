using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public sealed class WarpRepository : IWarpRepository
{
    private const int WarpEntrySize = 12;

    public IReadOnlyDictionary<int, IReadOnlyList<WarpEntry>> LoadWarps(IRomAccessor rom, GameProfile profile, IReadOnlyList<RoomRecord> rooms)
    {
        var roomWarps = new Dictionary<int, IReadOnlyList<WarpEntry>>(rooms.Count);

        for (var roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
        {
            var pointerOffset = profile.WarpPointerTableOffset + (roomIndex * 4);
            var pointerMemory = rom.ReadInt32(pointerOffset);
            if (pointerMemory < profile.BaseAddress)
            {
                roomWarps[roomIndex] = [];
                continue;
            }

            var warpOffset = profile.ToFileOffset(pointerMemory);
            if (warpOffset < 0 || warpOffset >= rom.Length)
            {
                roomWarps[roomIndex] = [];
                continue;
            }

            var entries = new List<WarpEntry>();
            for (var i = 0; i < 64; i++)
            {
                var entryOffset = warpOffset + (i * WarpEntrySize);
                if (entryOffset + WarpEntrySize > rom.Length)
                {
                    break;
                }

                var entry = new WarpEntry
                {
                    Index = i,
                    X1 = rom.ReadByte(entryOffset + 0),
                    Y1 = rom.ReadByte(entryOffset + 1),
                    X2 = rom.ReadByte(entryOffset + 2),
                    Y2 = rom.ReadByte(entryOffset + 3),
                    Data1Raw = rom.ReadInt32(entryOffset + 4),
                    Data2Raw = rom.ReadInt32(entryOffset + 8)
                };
                entries.Add(entry);

                if (entry.IsTerminator)
                {
                    break;
                }
            }

            roomWarps[roomIndex] = entries;
        }

        return roomWarps;
    }

    public void SaveWarps(IRomAccessor rom, GameProfile profile, IReadOnlyDictionary<int, IReadOnlyList<WarpEntry>> roomWarps)
    {
        foreach (var kvp in roomWarps)
        {
            var roomIndex = kvp.Key;
            var pointerOffset = profile.WarpPointerTableOffset + (roomIndex * 4);
            if (pointerOffset < 0 || pointerOffset + 4 > rom.Length)
            {
                throw new InvalidDataException($"Room {roomIndex} warp pointer is outside ROM bounds.");
            }

            var pointerMemory = rom.ReadInt32(pointerOffset);
            if (pointerMemory < profile.BaseAddress)
            {
                if (kvp.Value.Count != 0)
                {
                    throw new InvalidDataException($"Room {roomIndex} has warp edits but no valid warp allocation.");
                }

                continue;
            }

            var warpOffset = profile.ToFileOffset(pointerMemory);
            if (warpOffset < 0 || warpOffset >= rom.Length)
            {
                throw new InvalidDataException($"Room {roomIndex} warp data is outside ROM bounds.");
            }

            var entries = kvp.Value;
            if (entries.Count > 64 || warpOffset + (Math.Max(1, entries.Count) * WarpEntrySize) > rom.Length)
            {
                throw new InvalidDataException($"Room {roomIndex} warp list exceeds its supported allocation.");
            }
            if (entries.Count == 0)
            {
                WriteEntry(rom, warpOffset, new WarpEntry
                {
                    Index = 0,
                    X1 = 0,
                    Y1 = 0,
                    X2 = 0,
                    Y2 = 0,
                    Data1Raw = 0,
                    Data2Raw = 1 << 17
                });
                continue;
            }

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i].Clone();
                entry.Index = i;
                if (i == entries.Count - 1)
                {
                    entry.IsTerminator = true;
                }

                WriteEntry(rom, warpOffset + (i * WarpEntrySize), entry);
            }
        }
    }

    private static void WriteEntry(IRomAccessor rom, int offset, WarpEntry entry)
    {
        rom.WriteByte(offset + 0, entry.X1);
        rom.WriteByte(offset + 1, entry.Y1);
        rom.WriteByte(offset + 2, entry.X2);
        rom.WriteByte(offset + 3, entry.Y2);
        rom.WriteInt32(offset + 4, entry.Data1Raw);
        rom.WriteInt32(offset + 8, entry.Data2Raw);
    }
}
