using System.Globalization;
using System.Text;
using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Repositories;

public sealed class RoomRepository : IRoomRepository
{
    private const int RoomRecordSize = 24;

    private static readonly HashSet<byte> TokensWithArgument =
    [
        0x01,
        0x0B,
        0x0C,
        0x0D,
        0x0E,
        0x0F,
        0x10,
        0x11
    ];

    public IReadOnlyList<RoomRecord> LoadRoomRecords(IRomAccessor rom, GameProfile profile)
    {
        var offset = profile.ToFileOffset(profile.RoomRecordsPointer);
        var list = new List<RoomRecord>(profile.RoomCount);

        for (var i = 0; i < profile.RoomCount; i++)
        {
            var baseOffset = offset + (i * RoomRecordSize);
            list.Add(new RoomRecord
            {
                Index = i,
                RoomNameIndex = rom.ReadByte(baseOffset + 0),
                MapLayoutIndex = rom.ReadByte(baseOffset + 1),
                UnderwaterFlags = rom.ReadByte(baseOffset + 2),
                CollisionTypeIndex = rom.ReadByte(baseOffset + 3),
                TileSetIndex = rom.ReadByte(baseOffset + 4),
                PaletteIndex = rom.ReadByte(baseOffset + 5),
                SolidityIndex = rom.ReadByte(baseOffset + 6),
                AnimatedTileIndex = rom.ReadByte(baseOffset + 7),
                Unknown1Index = rom.ReadByte(baseOffset + 8),
                LayerBlendIndex = rom.ReadByte(baseOffset + 9),
                TileModsIndex = rom.ReadByte(baseOffset + 10),
                Unknown2Index = rom.ReadByte(baseOffset + 11),
                LevelScript1Index = rom.ReadByte(baseOffset + 12),
                LevelScript2Index = rom.ReadByte(baseOffset + 13),
                MapScriptIndex = rom.ReadInt16(baseOffset + 14),
                NpcIndex = rom.ReadInt16(baseOffset + 16),
                LevelScript3Index = rom.ReadByte(baseOffset + 18),
                LevelScript4Index = rom.ReadByte(baseOffset + 19),
                SongIndex = rom.ReadByte(baseOffset + 20),
                Unknown3Index = rom.ReadByte(baseOffset + 21),
                ItemBlockIndex = rom.ReadInt16(baseOffset + 22)
            });
        }

        return list;
    }

    public IReadOnlyList<RoomNameEntry> LoadRoomNames(IRomAccessor rom, GameProfile profile)
    {
        var ptrTableOffset = profile.ToFileOffset(profile.RoomNamePointerTable);
        var startOffsets = new int[profile.RoomNameCount];
        Array.Fill(startOffsets, -1);

        for (var i = 0; i < profile.RoomNameCount; i++)
        {
            var ptrMemory = rom.ReadInt32(ptrTableOffset + (i * 4));
            startOffsets[i] = ResolveStringOffset(rom, profile, ptrMemory);
        }

        var sortedStarts = startOffsets.Where(s => s >= 0).Distinct().OrderBy(s => s).ToArray();
        var result = new List<RoomNameEntry>(profile.RoomNameCount);

        for (var i = 0; i < profile.RoomNameCount; i++)
        {
            var start = startOffsets[i];
            if (start < 0)
            {
                result.Add(new RoomNameEntry { Index = i, Text = string.Empty, TextOffset = 0, MaxLengthBytes = 0 });
                continue;
            }

            var currentIndexInSorted = Array.BinarySearch(sortedStarts, start);
            var nextStart = currentIndexInSorted >= 0 && currentIndexInSorted < sortedStarts.Length - 1
                ? sortedStarts[currentIndexInSorted + 1]
                : -1;

            var textLength = ReadNullTerminatedLength(rom, start, nextStart >= 0 ? nextStart - start : 256);
            var maxLength = nextStart > start ? nextStart - start : Math.Max(textLength + 1, 1);
            maxLength = Math.Min(maxLength, rom.Length - start);

            var textBytes = rom.AsReadOnlySpan().Slice(start, textLength).ToArray();
            result.Add(new RoomNameEntry
            {
                Index = i,
                Text = DecodeNameText(textBytes),
                TextOffset = start,
                MaxLengthBytes = maxLength
            });
        }

        return result;
    }

    public IReadOnlyList<MapLocation> LoadMapLocations(IRomAccessor rom, GameProfile profile)
    {
        var baseOffset = profile.ToFileOffset(profile.MapLocationPointer);
        var list = new List<MapLocation>(profile.MapLocationCount);

        for (var i = 0; i < profile.MapLocationCount; i++)
        {
            var offset = baseOffset + (i * 4);
            list.Add(new MapLocation
            {
                Index = i,
                X = rom.ReadByte(offset),
                Y = rom.ReadByte(offset + 1),
                RoomNameIndex = rom.ReadInt16(offset + 2)
            });
        }

        return list;
    }

    public IReadOnlyList<RoomLayerReferences> LoadLayerReferences(IRomAccessor rom, GameProfile profile)
    {
        var list = new List<RoomLayerReferences>(profile.RoomCount);
        var offset = profile.LayerReferenceTableOffset;

        for (var i = 0; i < profile.RoomCount; i++)
        {
            var baseOffset = offset + (i * 8);
            list.Add(new RoomLayerReferences
            {
                RoomIndex = i,
                Layer1Index = rom.ReadInt16(baseOffset + 0),
                Layer2Index = rom.ReadInt16(baseOffset + 2),
                Layer3Index = rom.ReadInt16(baseOffset + 4),
                SolidityMapIndex = rom.ReadInt16(baseOffset + 6)
            });
        }

        return list;
    }

    public void SaveRoomRecords(IRomAccessor rom, GameProfile profile, IReadOnlyList<RoomRecord> rooms)
    {
        var baseOffset = profile.ToFileOffset(profile.RoomRecordsPointer);
        for (var i = 0; i < rooms.Count; i++)
        {
            var room = rooms[i];
            var offset = baseOffset + (i * RoomRecordSize);
            rom.WriteByte(offset + 0, room.RoomNameIndex);
            rom.WriteByte(offset + 1, room.MapLayoutIndex);
            rom.WriteByte(offset + 2, room.UnderwaterFlags);
            rom.WriteByte(offset + 3, room.CollisionTypeIndex);
            rom.WriteByte(offset + 4, room.TileSetIndex);
            rom.WriteByte(offset + 5, room.PaletteIndex);
            rom.WriteByte(offset + 6, room.SolidityIndex);
            rom.WriteByte(offset + 7, room.AnimatedTileIndex);
            rom.WriteByte(offset + 8, room.Unknown1Index);
            rom.WriteByte(offset + 9, room.LayerBlendIndex);
            rom.WriteByte(offset + 10, room.TileModsIndex);
            rom.WriteByte(offset + 11, room.Unknown2Index);
            rom.WriteByte(offset + 12, room.LevelScript1Index);
            rom.WriteByte(offset + 13, room.LevelScript2Index);
            rom.WriteInt16(offset + 14, room.MapScriptIndex);
            rom.WriteInt16(offset + 16, room.NpcIndex);
            rom.WriteByte(offset + 18, room.LevelScript3Index);
            rom.WriteByte(offset + 19, room.LevelScript4Index);
            rom.WriteByte(offset + 20, room.SongIndex);
            rom.WriteByte(offset + 21, room.Unknown3Index);
            rom.WriteInt16(offset + 22, room.ItemBlockIndex);
        }
    }

    public void SaveRoomNames(IRomAccessor rom, IReadOnlyList<RoomNameEntry> names)
    {
        foreach (var entry in names)
        {
            if (!entry.Writable)
            {
                continue;
            }

            var encoded = EncodeNameText(entry.Text);
            if (encoded.Length + 1 > entry.MaxLengthBytes)
            {
                throw new InvalidOperationException($"Room name {entry.Index} exceeds maximum length {entry.MaxLengthBytes - 1} bytes.");
            }

            var dest = rom.AsSpan().Slice(entry.TextOffset, entry.MaxLengthBytes);
            dest.Clear();
            encoded.CopyTo(dest);
            dest[encoded.Length] = 0;
        }
    }

    public void SaveMapLocations(IRomAccessor rom, GameProfile profile, IReadOnlyList<MapLocation> mapLocations)
    {
        var baseOffset = profile.ToFileOffset(profile.MapLocationPointer);

        for (var i = 0; i < mapLocations.Count; i++)
        {
            var location = mapLocations[i];
            var offset = baseOffset + (i * 4);
            rom.WriteByte(offset, location.X);
            rom.WriteByte(offset + 1, location.Y);
            rom.WriteInt16(offset + 2, location.RoomNameIndex);
        }
    }

    public void SaveLayerReferences(IRomAccessor rom, GameProfile profile, IReadOnlyList<RoomLayerReferences> refs)
    {
        var baseOffset = profile.LayerReferenceTableOffset;
        for (var i = 0; i < refs.Count; i++)
        {
            var item = refs[i];
            var offset = baseOffset + (i * 8);
            rom.WriteInt16(offset + 0, item.Layer1Index);
            rom.WriteInt16(offset + 2, item.Layer2Index);
            rom.WriteInt16(offset + 4, item.Layer3Index);
            rom.WriteInt16(offset + 6, item.SolidityMapIndex);
        }
    }

    private static int ResolveStringOffset(IRomAccessor rom, GameProfile profile, int pointerInMemory)
    {
        if (!TryResolvePointer(rom, profile, pointerInMemory, out var hop1Offset) || hop1Offset + 4 > rom.Length)
        {
            return -1;
        }

        var hop2Pointer = rom.ReadInt32(hop1Offset);
        if (!TryResolvePointer(rom, profile, hop2Pointer, out var hop2Offset) || hop2Offset + 4 > rom.Length)
        {
            return -1;
        }

        var textPointer = rom.ReadInt32(hop2Offset);
        if (TryResolvePointer(rom, profile, textPointer, out var textOffset))
        {
            return textOffset;
        }

        return -1;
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

        return false;
    }

    private static int ReadNullTerminatedLength(IRomAccessor rom, int startOffset, int maxLength)
    {
        var span = rom.AsReadOnlySpan();
        var safeMax = Math.Min(maxLength, span.Length - startOffset);

        var length = 0;
        while (length < safeMax)
        {
            if (span[startOffset + length] == 0)
            {
                return length;
            }

            length++;
        }

        return safeMax;
    }

    private static string DecodeNameText(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder(bytes.Length * 2);

        for (var i = 0; i < bytes.Length; i++)
        {
            var value = bytes[i];

            if (value == 0xFF && i + 1 < bytes.Length)
            {
                var token = bytes[++i];
                sb.Append('[');
                sb.Append(token.ToString("X2", CultureInfo.InvariantCulture));

                if (TokensWithArgument.Contains(token) && i + 1 < bytes.Length)
                {
                    var arg = bytes[++i];
                    sb.Append('=');
                    sb.Append(arg.ToString("X2", CultureInfo.InvariantCulture));
                }

                sb.Append(']');
                continue;
            }

            switch (value)
            {
                case 0x5C:
                    sb.Append("\\\\");
                    break;
                case 0x5B:
                    sb.Append("\\[");
                    break;
                case 0x7B:
                    sb.Append("\\{");
                    break;
                default:
                    if (value <= 0x1F)
                    {
                        sb.Append('{');
                        sb.Append(value.ToString("X2", CultureInfo.InvariantCulture));
                        sb.Append('}');
                    }
                    else
                    {
                        sb.Append((char)value);
                    }

                    break;
            }
        }

        return sb.ToString();
    }

    private static byte[] EncodeNameText(string text)
    {
        var bytes = new List<byte>(text.Length + 8);

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (c == '\\' && i + 1 < text.Length)
            {
                var escaped = text[i + 1];
                if (escaped is '\\' or '[' or '{')
                {
                    bytes.Add((byte)escaped);
                    i++;
                    continue;
                }
            }

            if (c == '[' && TryParseBracketToken(text, i, out var consumed, out var tokenBytes))
            {
                bytes.AddRange(tokenBytes);
                i += consumed - 1;
                continue;
            }

            if (c == '{' && TryParseCurlyToken(text, i, out consumed, out var value))
            {
                bytes.Add(value);
                i += consumed - 1;
                continue;
            }

            bytes.Add(c <= 0xFF ? (byte)c : (byte)'?');
        }

        return bytes.ToArray();
    }

    private static bool TryParseCurlyToken(string text, int startIndex, out int consumed, out byte value)
    {
        consumed = 0;
        value = 0;

        var end = text.IndexOf('}', startIndex + 1);
        if (end < 0)
        {
            return false;
        }

        var token = text.AsSpan(startIndex + 1, end - startIndex - 1).Trim();
        if (token.Length is < 1 or > 2)
        {
            return false;
        }

        if (!byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
        {
            return false;
        }

        consumed = (end - startIndex) + 1;
        return true;
    }

    private static bool TryParseBracketToken(string text, int startIndex, out int consumed, out IReadOnlyList<byte> tokenBytes)
    {
        consumed = 0;
        tokenBytes = Array.Empty<byte>();

        var end = text.IndexOf(']', startIndex + 1);
        if (end < 0)
        {
            return false;
        }

        var inner = text.AsSpan(startIndex + 1, end - startIndex - 1).Trim();
        if (inner.Length < 1)
        {
            return false;
        }

        var eq = inner.IndexOf('=');
        if (eq < 0)
        {
            if (!byte.TryParse(inner, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var token))
            {
                return false;
            }

            tokenBytes = [0xFF, token];
            consumed = (end - startIndex) + 1;
            return true;
        }

        var left = inner[..eq].Trim();
        var right = inner[(eq + 1)..].Trim();

        if (!byte.TryParse(left, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var tokenValue) ||
            !byte.TryParse(right, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var argValue))
        {
            return false;
        }

        tokenBytes = [0xFF, tokenValue, argValue];
        consumed = (end - startIndex) + 1;
        return true;
    }
}
