using System.Buffers.Binary;
using MlssStudio.Core.Codecs;
using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;

namespace MlssStudio.Core.Rendering;

public sealed class RoomRenderService : IRoomRenderService
{
    private const int ChunkLength = 8192;

    private readonly IRoomCodec _codec;

    private readonly Dictionary<int, byte[]> _compressedChunkCache = [];
    private readonly Dictionary<int, ushort[]> _tilesetDataCache = [];
    private readonly Dictionary<int, ushort[]> _extraTilesCache = [];
    private readonly Dictionary<int, ushort[]> _paletteCache = [];
    private readonly Dictionary<(int RoomIndex, int Flags, int TileViewerSlot, int FocusedChannel, byte UnfocusedVisibleAlpha), FrameCacheEntry> _frameCache = [];

    public RoomRenderService(IRoomCodec codec)
    {
        _codec = codec;
    }

    public RoomRenderFrame RenderRoom(
        IRomAccessor rom,
        GameProfile profile,
        RoomModuleState state,
        int roomIndex,
        RoomRenderOptions options)
    {
        if (roomIndex < 0 || roomIndex >= state.Rooms.Count)
        {
            return EmptyFrame();
        }

        var flags = (options.ShowLayer1 ? 1 : 0) |
                    (options.ShowLayer2 ? 2 : 0) |
                    (options.ShowLayer3 ? 4 : 0) |
                    (options.ShowWarps ? 8 : 0) |
                    (options.ShowSolidity ? 16 : 0);
        var focusedChannel = options.FocusedChannel.HasValue ? (int)options.FocusedChannel.Value : 0;
        var cacheKey = (roomIndex, flags, options.TileViewerSlot, focusedChannel, options.UnfocusedVisibleAlpha);

        if (_frameCache.TryGetValue(cacheKey, out var cached))
        {
            return cached.Frame;
        }

        var room = state.Rooms[roomIndex];
        var refs = state.LayerReferences[roomIndex];

        var paletteDataIndex = ResolvePaletteDataIndex(rom, profile, room.PaletteIndex);
        var palette = LoadPalette(rom, profile, paletteDataIndex);
        var compressedSlots = LoadCompressedSlots(rom, profile, room.CollisionTypeIndex);
        var (tileset1Index, tileset2Index) = LoadTilesetGroup(rom, profile, room.TileSetIndex);
        var tileset1Data = LoadTilesetData(rom, profile, tileset1Index);
        var tileset2Data = LoadTilesetData(rom, profile, tileset2Index);

        var mergedTileData = new ushort[4096];
        tileset1Data.AsSpan().CopyTo(mergedTileData.AsSpan(0, 2048));
        tileset2Data.AsSpan().CopyTo(mergedTileData.AsSpan(2048, 2048));

        var tileset1Opaque = RenderTilesetAtlas(tileset1Data, compressedSlots, palette, transparentZero: false);
        var tileset2Opaque = RenderTilesetAtlas(tileset2Data, compressedSlots, palette, transparentZero: false);
        var tileset1Alpha = RenderTilesetAtlas(tileset1Data, compressedSlots, palette, transparentZero: true);
        var tileset2Alpha = RenderTilesetAtlas(tileset2Data, compressedSlots, palette, transparentZero: true);

        var tileModTilesetIndex = ResolveTileModTilesetIndex(rom, profile, room.TileModsIndex);
        var tileModTileset = RenderTileModsTileset(LoadExtraTiles(rom, profile, tileModTilesetIndex), compressedSlots, palette);

        state.LayerMaps.TryGetValue(refs.Layer1Index, out var layer1);
        state.LayerMaps.TryGetValue(refs.Layer2Index, out var layer2);
        state.LayerMaps.TryGetValue(refs.Layer3Index, out var layer3);

        state.RoomWarps.TryGetValue(roomIndex, out var warps);
        state.RoomSolidityMaps.TryGetValue(roomIndex, out var solidityMap);

        var map = RenderMapEditor(room, layer1, layer2, layer3, mergedTileData, compressedSlots, palette, warps ?? [], solidityMap, options);

        var tileViewer = options.TileViewerSlot == 2 ? tileset2Opaque : tileset1Opaque;
        var frame = new RoomRenderFrame
        {
            TileViewer = tileViewer,
            MapEditorTileset1 = tileset1Alpha,
            MapEditorTileset2 = tileset2Alpha,
            TileModsTileset = tileModTileset,
            MapEditorComposite = map.Image,
            MapWidthTiles = map.WidthTiles,
            MapHeightTiles = map.HeightTiles
        };

        _frameCache[cacheKey] = new FrameCacheEntry(
            frame,
            room.TileSetIndex,
            [refs.Layer1Index, refs.Layer2Index, refs.Layer3Index]);

        return frame;
    }

    public void InvalidateRoom(int roomIndex)
    {
        var keys = _frameCache.Keys.Where(k => k.RoomIndex == roomIndex).ToArray();
        foreach (var key in keys)
        {
            _frameCache.Remove(key);
        }
    }

    public void InvalidateLayer(short layerIndex)
    {
        var keys = _frameCache
            .Where(kvp => kvp.Value.LayerIndexes.Contains(layerIndex))
            .Select(kvp => kvp.Key)
            .ToArray();

        foreach (var key in keys)
        {
            _frameCache.Remove(key);
        }
    }

    public void InvalidateTilesetGroup(byte tilesetGroupIndex)
    {
        var keys = _frameCache
            .Where(kvp => kvp.Value.TilesetGroupIndex == tilesetGroupIndex)
            .Select(kvp => kvp.Key)
            .ToArray();

        foreach (var key in keys)
        {
            _frameCache.Remove(key);
        }
    }

    public void Clear()
    {
        _compressedChunkCache.Clear();
        _tilesetDataCache.Clear();
        _extraTilesCache.Clear();
        _paletteCache.Clear();
        _frameCache.Clear();
    }

    private static RoomRenderFrame EmptyFrame()
    {
        return new RoomRenderFrame
        {
            TileViewer = RenderedImage.Empty,
            MapEditorTileset1 = RenderedImage.Empty,
            MapEditorTileset2 = RenderedImage.Empty,
            TileModsTileset = RenderedImage.Empty,
            MapEditorComposite = RenderedImage.Empty,
            MapWidthTiles = 1,
            MapHeightTiles = 1
        };
    }

    private static RenderedImage RenderTileModsTileset(ushort[] tileEntries, byte[] compressedSlots, ushort[] palette)
    {
        var width = 512;
        var height = 128;
        var output = new byte[width * height * 4];

        var entryIndex = 0;
        for (var metaY = 0; metaY < 8; metaY++)
        {
            for (var metaX = 0; metaX < 32; metaX++)
            {
                DrawMetaTile(output, width, height, tileEntries, ref entryIndex, compressedSlots, palette, metaX * 16, metaY * 16, transparentZero: false);
            }
        }

        return new RenderedImage
        {
            Width = width,
            Height = height,
            PixelsBgra32 = output
        };
    }

    private static RenderedImage RenderTilesetAtlas(ReadOnlySpan<ushort> tileEntries, byte[] compressedSlots, ushort[] palette, bool transparentZero)
    {
        var width = 512;
        var height = 256;
        var output = new byte[width * height * 4];

        var entryIndex = 0;
        for (var metaY = 0; metaY < 16; metaY++)
        {
            for (var metaX = 0; metaX < 32; metaX++)
            {
                DrawMetaTile(output, width, height, tileEntries, ref entryIndex, compressedSlots, palette, metaX * 16, metaY * 16, transparentZero);
            }
        }

        return new RenderedImage
        {
            Width = width,
            Height = height,
            PixelsBgra32 = output
        };
    }

    private static (RenderedImage Image, int WidthTiles, int HeightTiles) RenderMapEditor(
        RoomRecord room,
        RoomLayerMap? layer1,
        RoomLayerMap? layer2,
        RoomLayerMap? layer3,
        ReadOnlySpan<ushort> tsData,
        byte[] compressedSlots,
        ushort[] palette,
        IReadOnlyList<WarpEntry> warps,
        RoomSolidityMap? solidityMap,
        RoomRenderOptions options)
    {
        if (!TryResolveBaseMapSize(layer1, layer2, layer3, solidityMap, out var width, out var height))
        {
            return (RenderedImage.Empty, 1, 1);
        }

        var composited = new byte[width * height * 4];
        var orderSwap = ((room.UnderwaterFlags >> 5) & 0x1) == 1;

        var renderedLayers = new List<(RenderedImage Image, int Order, RoomRenderChannel Channel)>();
        if (layer1 is not null && options.ShowLayer1)
        {
            renderedLayers.Add((RenderLayer(layer1, tsData, compressedSlots, palette), 1, RoomRenderChannel.Layer1));
        }

        if (layer2 is not null && options.ShowLayer2)
        {
            renderedLayers.Add((RenderLayer(layer2, tsData, compressedSlots, palette), 2, RoomRenderChannel.Layer2));
        }

        if (layer3 is not null && options.ShowLayer3)
        {
            renderedLayers.Add((RenderLayer(layer3, tsData, compressedSlots, palette), 3, RoomRenderChannel.Layer3));
        }

        renderedLayers = orderSwap
            ? renderedLayers.OrderBy(l => l.Order == 1 ? 2 : l.Order == 2 ? 1 : l.Order).ToList()
            : renderedLayers.OrderBy(l => l.Order).ToList();

        foreach (var layer in renderedLayers)
        {
            AlphaComposite(layer.Image, composited, width, height, ResolveChannelOpacity(options, layer.Channel));
        }

        if (options.ShowSolidity && solidityMap is not null)
        {
            OverlaySolidityMap(composited, width, height, solidityMap, ResolveChannelOpacity(options, RoomRenderChannel.Solidity));
        }

        if (options.ShowWarps)
        {
            OverlayWarps(composited, width, height, warps, ResolveChannelOpacity(options, RoomRenderChannel.Warp));
        }

        var widthTiles = Math.Max(1, width / 16);
        var heightTiles = Math.Max(1, height / 16);
        return (new RenderedImage
        {
            Width = width,
            Height = height,
            PixelsBgra32 = composited
        }, widthTiles, heightTiles);
    }

    private static bool TryResolveBaseMapSize(
        RoomLayerMap? layer1,
        RoomLayerMap? layer2,
        RoomLayerMap? layer3,
        RoomSolidityMap? solidityMap,
        out int width,
        out int height)
    {
        if (layer1 is not null && layer1.WidthScreens > 0 && layer1.HeightScreens > 0)
        {
            width = layer1.WidthScreens * 240;
            height = layer1.HeightScreens * 160;
            return true;
        }

        if (layer2 is not null && layer2.WidthScreens > 0 && layer2.HeightScreens > 0)
        {
            width = layer2.WidthScreens * 240;
            height = layer2.HeightScreens * 160;
            return true;
        }

        if (layer3 is not null && layer3.WidthScreens > 0 && layer3.HeightScreens > 0)
        {
            width = layer3.WidthScreens * 240;
            height = layer3.HeightScreens * 160;
            return true;
        }

        if (solidityMap is not null && solidityMap.Width > 0 && solidityMap.Height > 0)
        {
            width = solidityMap.Width * 16;
            height = solidityMap.Height * 16;
            return true;
        }

        width = 0;
        height = 0;
        return false;
    }

    private static byte ResolveChannelOpacity(RoomRenderOptions options, RoomRenderChannel channel)
    {
        if (!options.FocusedChannel.HasValue)
        {
            return byte.MaxValue;
        }

        return options.FocusedChannel.Value == channel
            ? byte.MaxValue
            : options.UnfocusedVisibleAlpha;
    }

    private static void AlphaComposite(RenderedImage layer, byte[] dst, int dstWidth, int dstHeight, byte opacityScale)
    {
        if (opacityScale == 0)
        {
            return;
        }

        var src = layer.PixelsBgra32;
        var srcWidth = layer.Width;
        var srcHeight = layer.Height;

        for (var y = 0; y < srcHeight && y < dstHeight; y++)
        {
            for (var x = 0; x < srcWidth && x < dstWidth; x++)
            {
                var srcOffset = ((y * srcWidth) + x) * 4;
                var srcAlpha = src[srcOffset + 3];
                if (srcAlpha == 0)
                {
                    continue;
                }

                var effectiveAlpha = ScaleAlpha(srcAlpha, opacityScale);
                if (effectiveAlpha == 0)
                {
                    continue;
                }

                var dstOffset = ((y * dstWidth) + x) * 4;
                BlendPixel(dst, dstOffset, src[srcOffset + 2], src[srcOffset + 1], src[srcOffset + 0], effectiveAlpha);
            }
        }
    }

    private static void OverlayWarps(byte[] pixels, int width, int height, IReadOnlyList<WarpEntry> warps, byte opacityScale)
    {
        var warpAlpha = ScaleAlpha(255, opacityScale);
        if (warpAlpha == 0)
        {
            return;
        }

        var handleAlpha = ScaleAlpha(255, opacityScale);
        foreach (var warp in warps)
        {
            var left = Math.Min(warp.X1, warp.X2) * 16;
            var top = Math.Min(warp.Y1, warp.Y2) * 16;
            var right = ((Math.Max(warp.X1, warp.X2) + 1) * 16) - 1;
            var bottom = ((Math.Max(warp.Y1, warp.Y2) + 1) * 16) - 1;

            DrawRectOutline(pixels, width, height, left, top, right, bottom, 30, 130, 255, warpAlpha, 2);
            DrawRectOutline(pixels, width, height, right - 4, bottom - 4, right, bottom, 0, 0, 0, handleAlpha, 1);
        }
    }

    private static void OverlaySolidityMap(byte[] pixels, int width, int height, RoomSolidityMap solidityMap, byte opacityScale)
    {
        var overlayAlpha = ScaleAlpha(191, opacityScale);
        if (overlayAlpha == 0)
        {
            return;
        }

        var tileWidth = Math.Min(solidityMap.Width, width / 16);
        var tileHeight = Math.Min(solidityMap.Height, height / 16);

        for (var y = 0; y < tileHeight; y++)
        {
            for (var x = 0; x < tileWidth; x++)
            {
                var value = solidityMap.Get(x, y);
                var (r, g, b) = SolidityColorMapper.GetOriginalOverlayColor(value);

                FillRectAlpha(pixels, width, height, x * 16, y * 16, (x * 16) + 15, (y * 16) + 15, r, g, b, overlayAlpha);
            }
        }
    }

    private static void DrawRectOutline(byte[] pixels, int width, int height, int left, int top, int right, int bottom, byte r, byte g, byte b, byte a, int thickness)
    {
        for (var t = 0; t < thickness; t++)
        {
            DrawLine(pixels, width, height, left + t, top + t, right - t, top + t, r, g, b, a);
            DrawLine(pixels, width, height, left + t, bottom - t, right - t, bottom - t, r, g, b, a);
            DrawLine(pixels, width, height, left + t, top + t, left + t, bottom - t, r, g, b, a);
            DrawLine(pixels, width, height, right - t, top + t, right - t, bottom - t, r, g, b, a);
        }
    }

    private static void DrawLine(byte[] pixels, int width, int height, int x1, int y1, int x2, int y2, byte r, byte g, byte b, byte a)
    {
        if (a == 0)
        {
            return;
        }

        if (y1 == y2)
        {
            var y = y1;
            if (y < 0 || y >= height)
            {
                return;
            }

            var start = Math.Max(0, Math.Min(x1, x2));
            var end = Math.Min(width - 1, Math.Max(x1, x2));
            for (var x = start; x <= end; x++)
            {
                var offset = ((y * width) + x) * 4;
                BlendPixel(pixels, offset, r, g, b, a);
            }

            return;
        }

        if (x1 != x2)
        {
            return;
        }

        var xCol = x1;
        if (xCol < 0 || xCol >= width)
        {
            return;
        }

        var startY = Math.Max(0, Math.Min(y1, y2));
        var endY = Math.Min(height - 1, Math.Max(y1, y2));
        for (var y = startY; y <= endY; y++)
        {
            var offset = ((y * width) + xCol) * 4;
            BlendPixel(pixels, offset, r, g, b, a);
        }
    }

    private static void FillRectAlpha(byte[] pixels, int width, int height, int left, int top, int right, int bottom, byte r, byte g, byte b, byte alpha)
    {
        if (alpha == 0)
        {
            return;
        }

        var startX = Math.Max(0, left);
        var endX = Math.Min(width - 1, right);
        var startY = Math.Max(0, top);
        var endY = Math.Min(height - 1, bottom);

        for (var y = startY; y <= endY; y++)
        {
            for (var x = startX; x <= endX; x++)
            {
                var offset = ((y * width) + x) * 4;
                BlendPixel(pixels, offset, r, g, b, alpha);
            }
        }
    }

    private static byte ScaleAlpha(byte alpha, byte scale)
    {
        return (byte)((alpha * scale + 127) / 255);
    }

    private static void BlendPixel(byte[] pixels, int offset, byte r, byte g, byte b, byte alpha)
    {
        if (alpha == 0)
        {
            return;
        }

        var dstB = pixels[offset + 0];
        var dstG = pixels[offset + 1];
        var dstR = pixels[offset + 2];
        var dstA = pixels[offset + 3];

        var srcA = alpha;
        var outA = srcA + ((dstA * (255 - srcA) + 127) / 255);
        if (outA <= 0)
        {
            pixels[offset + 0] = 0;
            pixels[offset + 1] = 0;
            pixels[offset + 2] = 0;
            pixels[offset + 3] = 0;
            return;
        }

        var denom = outA * 255;
        var outB = ((b * srcA * 255) + (dstB * dstA * (255 - srcA)) + (denom / 2)) / denom;
        var outG = ((g * srcA * 255) + (dstG * dstA * (255 - srcA)) + (denom / 2)) / denom;
        var outR = ((r * srcA * 255) + (dstR * dstA * (255 - srcA)) + (denom / 2)) / denom;

        pixels[offset + 0] = (byte)Math.Clamp(outB, 0, 255);
        pixels[offset + 1] = (byte)Math.Clamp(outG, 0, 255);
        pixels[offset + 2] = (byte)Math.Clamp(outR, 0, 255);
        pixels[offset + 3] = (byte)Math.Clamp(outA, 0, 255);
    }

    private static RenderedImage RenderLayer(RoomLayerMap layer, ReadOnlySpan<ushort> tsData, byte[] compressedSlots, ushort[] palette)
    {
        var width = layer.WidthScreens * 240;
        var height = layer.HeightScreens * 160;
        if (width <= 0 || height <= 0)
        {
            return RenderedImage.Empty;
        }

        var output = new byte[width * height * 4];
        var widthTiles = layer.WidthTiles;
        var heightTiles = layer.HeightTiles;

        for (var tileY = 0; tileY < heightTiles; tileY++)
        {
            for (var tileX = 0; tileX < widthTiles; tileX++)
            {
                var mapCell = layer.GetCell(tileX, tileY);
                var tsBase = mapCell * 4;
                if (tsBase + 3 >= tsData.Length)
                {
                    continue;
                }

                DrawMetaTile(output, width, height, tsData, ref tsBase, compressedSlots, palette, tileX * 16, tileY * 16, transparentZero: true);
            }
        }

        return new RenderedImage
        {
            Width = width,
            Height = height,
            PixelsBgra32 = output
        };
    }

    private static void DrawMetaTile(
        byte[] output,
        int outputWidth,
        int outputHeight,
        ReadOnlySpan<ushort> tileEntries,
        ref int entryIndex,
        byte[] compressedSlots,
        ushort[] palette,
        int dstX,
        int dstY,
        bool transparentZero)
    {
        for (var subY = 0; subY < 2; subY++)
        {
            for (var subX = 0; subX < 2; subX++)
            {
                if (entryIndex < 0 || entryIndex >= tileEntries.Length)
                {
                    entryIndex++;
                    continue;
                }

                var entry = tileEntries[entryIndex++];
                DrawSubTile(output, outputWidth, outputHeight, compressedSlots, palette, entry, dstX + (subX * 8), dstY + (subY * 8), transparentZero);
            }
        }
    }

    private static void DrawSubTile(
        byte[] output,
        int outputWidth,
        int outputHeight,
        ReadOnlySpan<byte> compressedSlots,
        ReadOnlySpan<ushort> palette,
        ushort tileEntry,
        int dstX,
        int dstY,
        bool transparentZero)
    {
        var sourceTile = tileEntry & 0x03FF;
        var hFlip = (tileEntry & 0x0400) != 0;
        var vFlip = (tileEntry & 0x0800) != 0;
        var paletteBank = (tileEntry >> 12) & 0xF;

        var sourceBase = sourceTile * 32;
        if (sourceBase + 31 >= compressedSlots.Length)
        {
            return;
        }

        for (var py = 0; py < 8; py++)
        {
            var srcY = vFlip ? (7 - py) : py;
            var srcRow = sourceBase + (srcY * 4);
            var dstRow = dstY + py;
            if (dstRow < 0 || dstRow >= outputHeight)
            {
                continue;
            }

            for (var pair = 0; pair < 4; pair++)
            {
                var packed = compressedSlots[srcRow + pair];

                for (var nibbleIndex = 0; nibbleIndex < 2; nibbleIndex++)
                {
                    var srcX = (pair * 2) + nibbleIndex;
                    var dstColOffset = hFlip ? (7 - srcX) : srcX;
                    var dstCol = dstX + dstColOffset;
                    if (dstCol < 0 || dstCol >= outputWidth)
                    {
                        continue;
                    }

                    var colorNibble = nibbleIndex == 0 ? (packed & 0x0F) : ((packed >> 4) & 0x0F);
                    if (transparentZero && colorNibble == 0)
                    {
                        continue;
                    }

                    var paletteIndex = (paletteBank * 16) + colorNibble;
                    if (paletteIndex < 0 || paletteIndex >= palette.Length)
                    {
                        continue;
                    }

                    var color = palette[paletteIndex];
                    var offset = ((dstRow * outputWidth) + dstCol) * 4;
                    WriteColor(output.AsSpan(offset, 4), color, transparentZero && colorNibble == 0 ? (byte)0 : (byte)255);
                }
            }
        }
    }

    private static void WriteColor(Span<byte> destination, ushort gbaColor, byte alpha)
    {
        var r = gbaColor & 0x1F;
        var g = (gbaColor >> 5) & 0x1F;
        var b = (gbaColor >> 10) & 0x1F;

        destination[0] = (byte)((b * 255) / 31);
        destination[1] = (byte)((g * 255) / 31);
        destination[2] = (byte)((r * 255) / 31);
        destination[3] = alpha;
    }

    private byte[] LoadCompressedSlots(IRomAccessor rom, GameProfile profile, byte collisionTypeIndex)
    {
        var baseOffset = profile.ToFileOffset(profile.CollisionTypeTablePointer);
        var entryOffset = baseOffset + (collisionTypeIndex * 4);

        var slot1 = entryOffset + 0 < rom.Length ? rom.ReadByte(entryOffset + 0) : (byte)0xFF;
        var slot2 = entryOffset + 1 < rom.Length ? rom.ReadByte(entryOffset + 1) : (byte)0xFF;
        var slot3 = entryOffset + 2 < rom.Length ? rom.ReadByte(entryOffset + 2) : (byte)0xFF;

        var output = new byte[ChunkLength * 3];
        CopyChunk(slot1, output.AsSpan(0, ChunkLength), rom, profile);
        CopyChunk(slot2, output.AsSpan(ChunkLength, ChunkLength), rom, profile);
        CopyChunk(slot3, output.AsSpan(ChunkLength * 2, ChunkLength), rom, profile);

        return output;
    }

    private void CopyChunk(byte chunkIndex, Span<byte> destination, IRomAccessor rom, GameProfile profile)
    {
        destination.Clear();
        if (chunkIndex == 0xFF)
        {
            return;
        }

        var chunk = LoadCompressedChunk(rom, profile, chunkIndex);
        chunk.AsSpan(0, Math.Min(destination.Length, chunk.Length)).CopyTo(destination);
    }

    private byte[] LoadCompressedChunk(IRomAccessor rom, GameProfile profile, int chunkIndex)
    {
        if (_compressedChunkCache.TryGetValue(chunkIndex, out var cached))
        {
            return cached;
        }

        var pointerOffset = profile.CompressedImagePointerTableOffset + (chunkIndex * 4);
        if (pointerOffset < 0 || pointerOffset + 4 > rom.Length)
        {
            return CacheChunk(chunkIndex, new byte[ChunkLength]);
        }

        var rel = rom.ReadInt32(pointerOffset);
        var streamOffset = profile.CompressedImagePointerTableOffset + rel;
        if (streamOffset < 0 || streamOffset >= rom.Length)
        {
            return CacheChunk(chunkIndex, new byte[ChunkLength]);
        }

        var decoded = _codec.DecompressRoomChunk(rom.AsReadOnlySpan().Slice(streamOffset));
        var output = new byte[ChunkLength];
        decoded.AsSpan(0, Math.Min(decoded.Length, ChunkLength)).CopyTo(output);

        return CacheChunk(chunkIndex, output);
    }

    private byte[] CacheChunk(int chunkIndex, byte[] chunk)
    {
        _compressedChunkCache[chunkIndex] = chunk;
        return chunk;
    }

    private static byte ResolvePaletteDataIndex(IRomAccessor rom, GameProfile profile, byte paletteGroupIndex)
    {
        if (profile.PaletteGroupTableOffset < 0)
        {
            return paletteGroupIndex;
        }

        var offset = profile.PaletteGroupTableOffset + paletteGroupIndex;
        if (offset < 0 || offset >= rom.Length)
        {
            return paletteGroupIndex;
        }

        return rom.ReadByte(offset);
    }

    private ushort[] LoadPalette(IRomAccessor rom, GameProfile profile, byte paletteIndex)
    {
        if (_paletteCache.TryGetValue(paletteIndex, out var cached))
        {
            return cached;
        }

        var colors = new ushort[256];
        var baseOffset = profile.PaletteDataOffset + (paletteIndex * 480);

        for (var i = 0; i < colors.Length; i++)
        {
            var offset = baseOffset + (i * 2);
            if (offset + 2 > rom.Length)
            {
                break;
            }

            colors[i] = unchecked((ushort)rom.ReadInt16(offset));
        }

        _paletteCache[paletteIndex] = colors;
        return colors;
    }
    private (short Tileset1, short Tileset2) LoadTilesetGroup(IRomAccessor rom, GameProfile profile, byte tilesetGroupIndex)
    {
        var offset = profile.TilesetGroupTableOffset + (tilesetGroupIndex * 4);
        if (offset + 3 >= rom.Length)
        {
            return (0, -1);
        }

        return (rom.ReadInt16(offset), rom.ReadInt16(offset + 2));
    }

    private ushort[] LoadTilesetData(IRomAccessor rom, GameProfile profile, int tilesetIndex)
    {
        if (tilesetIndex < 0)
        {
            return new ushort[2048];
        }

        if (_tilesetDataCache.TryGetValue(tilesetIndex, out var cached))
        {
            return cached;
        }

        var pointerOffset = profile.TileSetPointerTableOffset + (tilesetIndex * 4);
        if (pointerOffset < 0 || pointerOffset + 4 > rom.Length)
        {
            return CacheTileset(tilesetIndex, new ushort[2048]);
        }

        var rel = rom.ReadInt32(pointerOffset);
        var dataOffset = profile.TileSetPointerTableOffset + rel;
        if (dataOffset < 0 || dataOffset >= rom.Length)
        {
            return CacheTileset(tilesetIndex, new ushort[2048]);
        }

        var data = new ushort[2048];
        var bytesToRead = Math.Min(4096, rom.Length - dataOffset);
        var source = rom.AsReadOnlySpan().Slice(dataOffset, bytesToRead);

        for (var i = 0; i < data.Length && (i * 2) + 1 < source.Length; i++)
        {
            data[i] = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(i * 2, 2));
        }

        return CacheTileset(tilesetIndex, data);
    }

    private ushort[] CacheTileset(int tilesetIndex, ushort[] data)
    {
        _tilesetDataCache[tilesetIndex] = data;
        return data;
    }

    private short ResolveTileModTilesetIndex(IRomAccessor rom, GameProfile profile, byte tileModIndex)
    {
        if (profile.TileModMetadataTableOffset < 0)
        {
            return tileModIndex;
        }

        var offset = profile.TileModMetadataTableOffset + (tileModIndex * 8) + 4;
        if (offset + 2 > rom.Length)
        {
            return tileModIndex;
        }

        return rom.ReadInt16(offset);
    }

    private ushort[] LoadExtraTiles(IRomAccessor rom, GameProfile profile, short extraTilesetIndex)
    {
        if (extraTilesetIndex < 0)
        {
            return new ushort[1024];
        }

        if (_extraTilesCache.TryGetValue(extraTilesetIndex, out var cached))
        {
            return cached;
        }

        var pointerOffset = profile.ExtraTilePointerTableOffset + (extraTilesetIndex * 4);
        if (pointerOffset < 0 || pointerOffset + 4 > rom.Length)
        {
            return CacheExtraTiles(extraTilesetIndex, new ushort[1024]);
        }

        var rel = rom.ReadInt32(pointerOffset);
        var dataOffset = profile.ExtraTilePointerTableOffset + rel;
        if (dataOffset < 0 || dataOffset >= rom.Length)
        {
            return CacheExtraTiles(extraTilesetIndex, new ushort[1024]);
        }

        var data = new ushort[1024];
        var bytesToRead = Math.Min(2048, rom.Length - dataOffset);
        var source = rom.AsReadOnlySpan().Slice(dataOffset, bytesToRead);
        for (var i = 0; i < data.Length && (i * 2) + 1 < source.Length; i++)
        {
            data[i] = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(i * 2, 2));
        }

        return CacheExtraTiles(extraTilesetIndex, data);
    }

    private ushort[] CacheExtraTiles(short extraTilesetIndex, ushort[] data)
    {
        _extraTilesCache[extraTilesetIndex] = data;
        return data;
    }

    private sealed record FrameCacheEntry(RoomRenderFrame Frame, byte TilesetGroupIndex, short[] LayerIndexes);
}















