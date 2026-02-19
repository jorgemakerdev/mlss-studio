using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Rendering;
using MlssStudio.Core.Services;
using MlssStudio.Core.Undo;

namespace MlssStudio.Core.Workflows;

public sealed class RoomEditorWorkflowService : IRoomEditorWorkflowService
{
    private readonly IRoomSessionService _roomSessionService;
    private readonly IRoomRenderService _roomRenderService;
    private readonly IUndoManager _undoManager;

    private IRomAccessor? _renderAccessor;
    private MapGestureSnapshot? _currentGesture;
    private bool _mapPointerDown;

    public RoomEditorWorkflowService(IRoomSessionService roomSessionService, IRoomRenderService roomRenderService, IUndoManager? undoManager = null)
    {
        _roomSessionService = roomSessionService;
        _roomRenderService = roomRenderService;
        _undoManager = undoManager ?? new UndoManager(capacity: 200);
    }

    public RoomSession? CurrentSession { get; private set; }

    public bool IsDirty => CurrentSession is not null && !_undoManager.IsAtCheckpoint;

    public bool CanUndo => _undoManager.CanUndo;

    public bool CanRedo => _undoManager.CanRedo;

    public bool IsMapInteractionActive => _mapPointerDown && _currentGesture is not null;

    public RoomEditorOpenResult Open(string romPath)
    {
        var opened = _roomSessionService.Open(romPath);
        CurrentSession = opened;
        _renderAccessor = new RomAccessor(opened.Document.CloneOriginalBytes());
        _roomRenderService.Clear();
        _undoManager.Clear();
        _undoManager.MarkCheckpoint();
        _mapPointerDown = false;
        _currentGesture = null;

        return new RoomEditorOpenResult
        {
            Session = opened,
            StatusMessage = $"Loaded {opened.Profile.DisplayName} - {romPath}",
            LoadDiagnostics = BuildLoadDiagnostics(opened)
        };
    }
    public void Close()
    {
        CurrentSession = null;
        _renderAccessor = null;
        _roomRenderService.Clear();
        _undoManager.Clear();
        _undoManager.MarkCheckpoint();
        _mapPointerDown = false;
        _currentGesture = null;
    }
    public RoomEditorActionResult Save(string? outputPath = null, Action? persistAdditionalState = null)
    {
        if (CurrentSession is null)
        {
            return Noop("No ROM is loaded.");
        }

        _roomSessionService.Save(CurrentSession, outputPath);
        persistAdditionalState?.Invoke();
        _undoManager.MarkCheckpoint();

        return new RoomEditorActionResult
        {
            StatusMessage = "Saved changes successfully.",
            RefreshRender = false,
            RefreshRoomNames = false,
            RefreshScopedData = false
        };
    }

    public RoomEditorActionResult Undo()
    {
        if (IsMapInteractionActive)
        {
            return Noop("Finish the current map edit before undoing.");
        }

        if (!CanUndo)
        {
            return Noop("Nothing to undo.");
        }

        _undoManager.Undo();

        return new RoomEditorActionResult
        {
            StatusMessage = "Undo applied.",
            RefreshRender = true,
            RefreshRoomNames = true,
            RefreshScopedData = true
        };
    }

    public RoomEditorActionResult Redo()
    {
        if (IsMapInteractionActive)
        {
            return Noop("Finish the current map edit before redoing.");
        }

        if (!CanRedo)
        {
            return Noop("Nothing to redo.");
        }

        _undoManager.Redo();

        return new RoomEditorActionResult
        {
            StatusMessage = "Redo applied.",
            RefreshRender = true,
            RefreshRoomNames = true,
            RefreshScopedData = true
        };
    }

    public void RegisterMutation(Action undo, Action redo, string? coalesceKey = null)
    {
        _undoManager.Push(
            new DelegateUndoAction(
                undo: undo,
                redo: redo),
            coalesceKey);
    }

    public RoomRenderFrame RenderRoom(int roomIndex, RoomRenderOptions options, bool invalidateCache = false)
    {
        if (CurrentSession is null || _renderAccessor is null)
        {
            return new RoomRenderFrame
            {
                TileViewer = RenderedImage.Empty,
                MapEditorTileset1 = RenderedImage.Empty,
                MapEditorTileset2 = RenderedImage.Empty,
                TileModsTileset = RenderedImage.Empty,
                MapEditorComposite = RenderedImage.Empty,
                MapWidthTiles = 0,
                MapHeightTiles = 0
            };
        }

        if (invalidateCache)
        {
            _roomRenderService.InvalidateRoom(roomIndex);
        }

        return _roomRenderService.RenderRoom(
            _renderAccessor,
            CurrentSession.Profile,
            CurrentSession.State,
            roomIndex,
            options);
    }

    public RoomEditorSelectionSnapshot SelectRoom(int roomIndex)
    {
        if (CurrentSession is null || roomIndex < 0 || roomIndex >= CurrentSession.State.Rooms.Count)
        {
            return new RoomEditorSelectionSnapshot
            {
                RoomIndex = roomIndex,
                LayerReferences = new RoomLayerReferences(),
                Warps = [],
                SolidityMap = null
            };
        }

        var refs = CurrentSession.State.LayerReferences[roomIndex];
        var warps = CurrentSession.State.RoomWarps.TryGetValue(roomIndex, out var roomWarps)
            ? roomWarps
            : [];
        CurrentSession.State.RoomSolidityMaps.TryGetValue(roomIndex, out var solidityMap);

        return new RoomEditorSelectionSnapshot
        {
            RoomIndex = roomIndex,
            LayerReferences = refs,
            Warps = warps,
            SolidityMap = solidityMap
        };
    }

    public RoomEditorActionResult ApplySolidityValue(int roomIndex, int x, int y, byte value)
    {
        if (CurrentSession is null)
        {
            return Noop("No ROM is loaded.");
        }

        if (!CurrentSession.State.RoomSolidityMaps.TryGetValue(roomIndex, out var map) || map.Width <= 0 || map.Height <= 0)
        {
            return Noop("Solidity map is not available for this room.");
        }

        var targetX = Math.Clamp(x, 0, map.Width - 1);
        var targetY = Math.Clamp(y, 0, map.Height - 1);
        var oldValue = map.Get(targetX, targetY);
        if (oldValue == value)
        {
            return Noop("Solidity value unchanged.");
        }

        map.Set(targetX, targetY, value);
        _roomRenderService.InvalidateRoom(roomIndex);

        RegisterMutation(
            undo: () =>
            {
                map.Set(targetX, targetY, oldValue);
                _roomRenderService.InvalidateRoom(roomIndex);
            },
            redo: () =>
            {
                map.Set(targetX, targetY, value);
                _roomRenderService.InvalidateRoom(roomIndex);
            },
            coalesceKey: $"solidity-{roomIndex}-{targetX}-{targetY}");

        return new RoomEditorActionResult
        {
            StatusMessage = "Applied solidity value.",
            RefreshRender = true,
            RefreshRoomNames = false,
            RefreshScopedData = true
        };
    }

    [Obsolete("Use ApplySolidityValue.")]
    public RoomEditorActionResult ApplyTileModValue(int roomIndex, int x, int y, byte value)
    {
        return ApplySolidityValue(roomIndex, x, y, value);
    }

    public RoomEditorActionResult FillMapSingleTile(RoomMapEditContext context)
    {
        if (CurrentSession is null)
        {
            return Noop("No ROM is loaded.");
        }

        if (context.ToolMode == RoomMapEditToolMode.VisualTiles)
        {
            var layer = GetPaintLayerMap(context.RoomIndex, context.SelectedPaintLayer);
            if (layer is null)
            {
                return Noop("Selected paint layer is unavailable.");
            }

            var before = (ushort[])layer.CellIndices.Clone();
            var fillValue = (ushort)Math.Clamp(context.SelectedGraphicTileIndex, 0, 1023);
            var changed = false;

            for (var i = 0; i < layer.CellIndices.Length; i++)
            {
                if (layer.CellIndices[i] != fillValue)
                {
                    changed = true;
                }

                layer.CellIndices[i] = fillValue;
            }

            if (!changed)
            {
                return Noop("Map layer already uses this tile value.");
            }

            var after = (ushort[])layer.CellIndices.Clone();
            var layerIndex = layer.LayerIndex;
            var roomIndex = context.RoomIndex;
            _roomRenderService.InvalidateLayer(layerIndex);
            _roomRenderService.InvalidateRoom(roomIndex);

            RegisterMutation(
                undo: () =>
                {
                    layer.ReplaceCells((ushort[])before.Clone());
                    _roomRenderService.InvalidateLayer(layerIndex);
                    _roomRenderService.InvalidateRoom(roomIndex);
                },
                redo: () =>
                {
                    layer.ReplaceCells((ushort[])after.Clone());
                    _roomRenderService.InvalidateLayer(layerIndex);
                    _roomRenderService.InvalidateRoom(roomIndex);
                });

            return new RoomEditorActionResult
            {
                StatusMessage = "Filled selected map layer with current graphic tile.",
                RefreshRender = true,
                RefreshRoomNames = false,
                RefreshScopedData = false
            };
        }

        if (context.ToolMode == RoomMapEditToolMode.SolidityTiles)
        {
            if (!CurrentSession.State.RoomSolidityMaps.TryGetValue(context.RoomIndex, out var map))
            {
                return Noop("Solidity map is unavailable for this room.");
            }

            var before = (byte[])map.Values.Clone();
            var fillValue = (byte)Math.Clamp(context.SelectedSolidityPaintValue, 0, 255);
            var changed = false;

            for (var i = 0; i < map.Values.Length; i++)
            {
                if (map.Values[i] != fillValue)
                {
                    changed = true;
                }

                map.Values[i] = fillValue;
            }

            if (!changed)
            {
                return Noop("Solidity map already uses this value.");
            }

            var after = (byte[])map.Values.Clone();
            var roomIndex = context.RoomIndex;
            _roomRenderService.InvalidateRoom(roomIndex);

            RegisterMutation(
                undo: () =>
                {
                    before.AsSpan().CopyTo(map.Values);
                    _roomRenderService.InvalidateRoom(roomIndex);
                },
                redo: () =>
                {
                    after.AsSpan().CopyTo(map.Values);
                    _roomRenderService.InvalidateRoom(roomIndex);
                });

            return new RoomEditorActionResult
            {
                StatusMessage = "Filled solidity map with current value.",
                RefreshRender = true,
                RefreshRoomNames = false,
                RefreshScopedData = true
            };
        }

        return Noop("Fill Map (Single Tile) is available for Visual Tiles and Solidity Tiles tools.");
    }

    public RoomEditorActionResult BeginMapInteraction(RoomMapEditContext context, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles)
    {
        if (CurrentSession is null)
        {
            return Noop("No ROM is loaded.");
        }

        if (tileX < 0 || tileY < 0)
        {
            return Noop("Pointer is outside the map.");
        }

        _mapPointerDown = true;
        _currentGesture = null;

        switch (context.ToolMode)
        {
            case RoomMapEditToolMode.VisualTiles:
            {
                var layer = GetPaintLayerMap(context.RoomIndex, context.SelectedPaintLayer);
                if (layer is null)
                {
                    return Noop("Selected paint layer is unavailable.");
                }

                _currentGesture = new MapGestureSnapshot
                {
                    Tool = context.ToolMode,
                    RoomIndex = context.RoomIndex,
                    LayerIndex = layer.LayerIndex,
                    LayerBefore = (ushort[])layer.CellIndices.Clone(),
                    StartTileX = tileX,
                    StartTileY = tileY
                };
                ApplyGraphicTilePaint(context, tileX, tileY);
                return Changed("Map edit started.", refreshScopedData: false);
            }
            case RoomMapEditToolMode.SolidityTiles:
            {
                if (!CurrentSession.State.RoomSolidityMaps.TryGetValue(context.RoomIndex, out var solidityMap))
                {
                    return Noop("Solidity map is unavailable for this room.");
                }

                _currentGesture = new MapGestureSnapshot
                {
                    Tool = context.ToolMode,
                    RoomIndex = context.RoomIndex,
                    SolidityBefore = (byte[])solidityMap.Values.Clone()
                };
                ApplySolidityPaint(context.RoomIndex, context.SelectedSolidityPaintValue, tileX, tileY);
                return Changed("Map edit started.", refreshScopedData: true);
            }
            case RoomMapEditToolMode.Warps:
            {
                var warp = ResolveWarp(context.RoomIndex, context.SelectedWarpIndex);
                if (warp is null)
                {
                    return Noop("Select a warp before editing warp rectangles.");
                }

                var resize = Math.Abs(tileX - warp.X2) <= 1 && Math.Abs(tileY - warp.Y2) <= 1;
                _currentGesture = new MapGestureSnapshot
                {
                    Tool = context.ToolMode,
                    RoomIndex = context.RoomIndex,
                    WarpIndex = warp.Index,
                    WarpBefore = warp.Clone(),
                    WarpResize = resize,
                    MapWidthTiles = mapWidthTiles,
                    MapHeightTiles = mapHeightTiles
                };
                ApplyWarpPaint(context.RoomIndex, warp.Index, tileX, tileY, mapWidthTiles, mapHeightTiles, resize);
                return Changed("Warp edit started.", refreshScopedData: true);
            }
            default:
                return Noop("Unsupported map tool mode.");
        }
    }

    public RoomEditorActionResult UpdateMapInteraction(RoomMapEditContext context, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles)
    {
        if (!_mapPointerDown || _currentGesture is null)
        {
            return Noop("No active map edit gesture.");
        }

        if (tileX < 0 || tileY < 0)
        {
            return Noop("Pointer is outside the map.");
        }

        switch (_currentGesture.Tool)
        {
            case RoomMapEditToolMode.VisualTiles:
                ApplyGraphicTilePaint(context, tileX, tileY);
                return Changed("Painting tiles...", refreshScopedData: false);
            case RoomMapEditToolMode.SolidityTiles:
                ApplySolidityPaint(context.RoomIndex, context.SelectedSolidityPaintValue, tileX, tileY);
                return Changed("Painting solidity values...", refreshScopedData: true);
            case RoomMapEditToolMode.Warps:
                if (_currentGesture.WarpIndex.HasValue)
                {
                    ApplyWarpPaint(context.RoomIndex, _currentGesture.WarpIndex.Value, tileX, tileY, mapWidthTiles, mapHeightTiles, _currentGesture.WarpResize);
                    return Changed("Adjusting warp rectangle...", refreshScopedData: true);
                }

                return Noop("No warp selected.");
            default:
                return Noop("Unsupported map tool mode.");
        }
    }

    public RoomEditorActionResult EndMapInteraction()
    {
        if (!_mapPointerDown || _currentGesture is null || CurrentSession is null)
        {
            _mapPointerDown = false;
            _currentGesture = null;
            return Noop("No active map edit gesture.");
        }

        var snapshot = _currentGesture;
        _mapPointerDown = false;
        _currentGesture = null;

        if (snapshot.Tool == RoomMapEditToolMode.VisualTiles && snapshot.LayerIndex.HasValue && snapshot.LayerBefore is not null)
        {
            if (!CurrentSession.State.LayerMaps.TryGetValue(snapshot.LayerIndex.Value, out var layer))
            {
                return Noop("Layer is unavailable.");
            }

            var after = (ushort[])layer.CellIndices.Clone();
            if (snapshot.LayerBefore.AsSpan().SequenceEqual(after))
            {
                return Noop("Map edit unchanged.");
            }

            var before = snapshot.LayerBefore;
            var roomIndex = snapshot.RoomIndex;
            RegisterMutation(
                undo: () =>
                {
                    layer.ReplaceCells((ushort[])before.Clone());
                    _roomRenderService.InvalidateLayer(layer.LayerIndex);
                    _roomRenderService.InvalidateRoom(roomIndex);
                },
                redo: () =>
                {
                    layer.ReplaceCells((ushort[])after.Clone());
                    _roomRenderService.InvalidateLayer(layer.LayerIndex);
                    _roomRenderService.InvalidateRoom(roomIndex);
                });

            return Changed("Map edit applied.", refreshScopedData: false);
        }

        if (snapshot.Tool == RoomMapEditToolMode.SolidityTiles && snapshot.SolidityBefore is not null)
        {
            if (!CurrentSession.State.RoomSolidityMaps.TryGetValue(snapshot.RoomIndex, out var solidityMap))
            {
                return Noop("Solidity map is unavailable.");
            }

            var after = (byte[])solidityMap.Values.Clone();
            if (snapshot.SolidityBefore.AsSpan().SequenceEqual(after))
            {
                return Noop("Map edit unchanged.");
            }

            var before = snapshot.SolidityBefore;
            var roomIndex = snapshot.RoomIndex;
            RegisterMutation(
                undo: () =>
                {
                    before.AsSpan().CopyTo(solidityMap.Values);
                    _roomRenderService.InvalidateRoom(roomIndex);
                },
                redo: () =>
                {
                    after.AsSpan().CopyTo(solidityMap.Values);
                    _roomRenderService.InvalidateRoom(roomIndex);
                });

            return Changed("Solidity edit applied.", refreshScopedData: true);
        }

        if (snapshot.Tool == RoomMapEditToolMode.Warps && snapshot.WarpBefore is not null && snapshot.WarpIndex.HasValue)
        {
            var warp = ResolveWarp(snapshot.RoomIndex, snapshot.WarpIndex);
            if (warp is null)
            {
                return Noop("Warp is unavailable.");
            }

            var before = snapshot.WarpBefore;
            var after = warp.Clone();
            if (WarpEquals(before, after))
            {
                return Noop("Warp edit unchanged.");
            }

            var roomIndex = snapshot.RoomIndex;
            RegisterMutation(
                undo: () =>
                {
                    ApplyWarpModel(warp, before);
                    _roomRenderService.InvalidateRoom(roomIndex);
                },
                redo: () =>
                {
                    ApplyWarpModel(warp, after);
                    _roomRenderService.InvalidateRoom(roomIndex);
                });

            return Changed("Warp edit applied.", refreshScopedData: true);
        }

        return Noop("No changes captured from map gesture.");
    }

    public MapPatternSampleResult SampleMapGraphicPattern(int roomIndex, int paintLayer, int x0, int y0, int x1, int y1)
    {
        if (CurrentSession is null)
        {
            return new MapPatternSampleResult
            {
                Success = false,
                StatusMessage = "No ROM is loaded."
            };
        }

        var layer = GetPaintLayerMap(roomIndex, paintLayer);
        if (layer is null || layer.WidthTiles <= 0 || layer.HeightTiles <= 0)
        {
            return new MapPatternSampleResult
            {
                Success = false,
                StatusMessage = "Selected paint layer is unavailable."
            };
        }

        var minX = Math.Min(x0, x1);
        var minY = Math.Min(y0, y1);
        var maxX = Math.Max(x0, x1);
        var maxY = Math.Max(y0, y1);

        if (maxX < 0 || maxY < 0 || minX >= layer.WidthTiles || minY >= layer.HeightTiles)
        {
            return new MapPatternSampleResult
            {
                Success = false,
                StatusMessage = "Selection is outside map bounds."
            };
        }

        var clippedMinX = Math.Clamp(minX, 0, layer.WidthTiles - 1);
        var clippedMinY = Math.Clamp(minY, 0, layer.HeightTiles - 1);
        var clippedMaxX = Math.Clamp(maxX, 0, layer.WidthTiles - 1);
        var clippedMaxY = Math.Clamp(maxY, 0, layer.HeightTiles - 1);

        if (clippedMaxX < clippedMinX || clippedMaxY < clippedMinY)
        {
            return new MapPatternSampleResult
            {
                Success = false,
                StatusMessage = "Selection is outside map bounds."
            };
        }

        var width = (clippedMaxX - clippedMinX) + 1;
        var height = (clippedMaxY - clippedMinY) + 1;
        var tileIds = new int[width * height];
        var index = 0;

        for (var y = clippedMinY; y <= clippedMaxY; y++)
        {
            for (var x = clippedMinX; x <= clippedMaxX; x++)
            {
                tileIds[index++] = layer.GetCell(x, y);
            }
        }

        return new MapPatternSampleResult
        {
            Success = true,
            StatusMessage = $"Sampled map pattern {width}x{height}.",
            SourceMinX = clippedMinX,
            SourceMinY = clippedMinY,
            SourceMaxX = clippedMaxX,
            SourceMaxY = clippedMaxY,
            Width = width,
            Height = height,
            TileIds = tileIds
        };
    }

    public byte[] ComposeRomBytes()
    {
        if (CurrentSession is null)
        {
            return [];
        }

        return _roomSessionService.ComposeRomBytes(CurrentSession);
    }

    private void ApplyGraphicTilePaint(RoomMapEditContext context, int tileX, int tileY)
    {
        var layer = GetPaintLayerMap(context.RoomIndex, context.SelectedPaintLayer);
        if (layer is null || layer.WidthTiles == 0 || layer.HeightTiles == 0)
        {
            return;
        }

        tileX = Math.Clamp(tileX, 0, layer.WidthTiles - 1);
        tileY = Math.Clamp(tileY, 0, layer.HeightTiles - 1);

        var stampWidth = Math.Clamp(context.SelectedGraphicPatternWidth, 1, 32);
        var stampHeight = Math.Clamp(context.SelectedGraphicPatternHeight, 1, 32);

        for (var dy = 0; dy < stampHeight; dy++)
        {
            var destY = tileY + dy;
            if (destY < 0 || destY >= layer.HeightTiles)
            {
                continue;
            }

            for (var dx = 0; dx < stampWidth; dx++)
            {
                var destX = tileX + dx;
                if (destX < 0 || destX >= layer.WidthTiles)
                {
                    continue;
                }

                layer.SetCell(destX, destY, ResolveGraphicPaintTileValue(context, destX, destY));
            }
        }

        _roomRenderService.InvalidateLayer(layer.LayerIndex);
        _roomRenderService.InvalidateRoom(context.RoomIndex);
    }

    private ushort ResolveGraphicPaintTileValue(RoomMapEditContext context, int tileX, int tileY)
    {
        var patternWidth = Math.Clamp(context.SelectedGraphicPatternWidth, 1, 32);
        var patternHeight = Math.Clamp(context.SelectedGraphicPatternHeight, 1, 32);
        var pattern = context.SelectedGraphicPatternTileIds;

        if (pattern is not null &&
            patternWidth > 0 &&
            patternHeight > 0 &&
            pattern.Length >= (patternWidth * patternHeight) &&
            _currentGesture is { Tool: RoomMapEditToolMode.VisualTiles } gesture)
        {
            var localX = PositiveModulo(tileX - gesture.StartTileX, patternWidth);
            var localY = PositiveModulo(tileY - gesture.StartTileY, patternHeight);
            var patternIndex = (localY * patternWidth) + localX;
            if (patternIndex >= 0 && patternIndex < pattern.Length)
            {
                return (ushort)Math.Clamp(pattern[patternIndex], 0, 1023);
            }
        }

        return (ushort)Math.Clamp(context.SelectedGraphicTileIndex, 0, 1023);
    }

    private static int PositiveModulo(int value, int modulo)
    {
        if (modulo <= 0)
        {
            return 0;
        }

        var remainder = value % modulo;
        return remainder < 0 ? remainder + modulo : remainder;
    }

    private void ApplySolidityPaint(int roomIndex, int selectedSolidityPaintValue, int tileX, int tileY)
    {
        if (CurrentSession is null || !CurrentSession.State.RoomSolidityMaps.TryGetValue(roomIndex, out var map))
        {
            return;
        }

        if (map.Width <= 0 || map.Height <= 0)
        {
            return;
        }

        tileX = Math.Clamp(tileX, 0, map.Width - 1);
        tileY = Math.Clamp(tileY, 0, map.Height - 1);
        map.Set(tileX, tileY, (byte)Math.Clamp(selectedSolidityPaintValue, 0, 255));
        _roomRenderService.InvalidateRoom(roomIndex);
    }

    private void ApplyWarpPaint(int roomIndex, int warpIndex, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles, bool resize)
    {
        var warp = ResolveWarp(roomIndex, warpIndex);
        if (warp is null)
        {
            return;
        }

        var maxX = Math.Max(0, mapWidthTiles - 1);
        var maxY = Math.Max(0, mapHeightTiles - 1);
        tileX = Math.Clamp(tileX, 0, maxX);
        tileY = Math.Clamp(tileY, 0, maxY);

        if (resize)
        {
            warp.X2 = (byte)Math.Clamp(tileX, warp.X1, maxX);
            warp.Y2 = (byte)Math.Clamp(tileY, warp.Y1, maxY);
        }
        else
        {
            var width = Math.Max(0, warp.X2 - warp.X1);
            var height = Math.Max(0, warp.Y2 - warp.Y1);
            var newX1 = Math.Clamp(tileX, 0, Math.Max(0, maxX - width));
            var newY1 = Math.Clamp(tileY, 0, Math.Max(0, maxY - height));

            warp.X1 = (byte)newX1;
            warp.Y1 = (byte)newY1;
            warp.X2 = (byte)(newX1 + width);
            warp.Y2 = (byte)(newY1 + height);
        }

        _roomRenderService.InvalidateRoom(roomIndex);
    }

    private RoomLayerMap? GetPaintLayerMap(int roomIndex, int selectedPaintLayer)
    {
        if (CurrentSession is null || roomIndex < 0 || roomIndex >= CurrentSession.State.LayerReferences.Count)
        {
            return null;
        }

        var refs = CurrentSession.State.LayerReferences[roomIndex];
        var layerIndex = selectedPaintLayer switch
        {
            1 => refs.Layer1Index,
            2 => refs.Layer2Index,
            3 => refs.Layer3Index,
            _ => refs.Layer1Index
        };

        return CurrentSession.State.LayerMaps.TryGetValue(layerIndex, out var layer) ? layer : null;
    }

    private WarpEntry? ResolveWarp(int roomIndex, int? selectedWarpIndex)
    {
        if (CurrentSession is null || selectedWarpIndex is null)
        {
            return null;
        }

        if (!CurrentSession.State.RoomWarps.TryGetValue(roomIndex, out var warps))
        {
            return null;
        }

        return warps.FirstOrDefault(w => w.Index == selectedWarpIndex.Value);
    }

    private static RoomEditorActionResult Changed(string status, bool refreshScopedData)
    {
        return new RoomEditorActionResult
        {
            StatusMessage = status,
            RefreshRender = true,
            RefreshRoomNames = false,
            RefreshScopedData = refreshScopedData
        };
    }

    private static RoomEditorActionResult Noop(string status)
    {
        return new RoomEditorActionResult
        {
            StatusMessage = status,
            RefreshRender = false,
            RefreshRoomNames = false,
            RefreshScopedData = false
        };
    }

    private static string BuildLoadDiagnostics(RoomSession opened)
    {
        var roomCount = opened.State.Rooms.Count;
        var nameCount = opened.State.RoomNames.Count;
        var nonEmptyNames = opened.State.RoomNames.Count(n => !string.IsNullOrWhiteSpace(n.Text));
        var locationCount = opened.State.MapLocations.Count;
        var warpCount = opened.State.RoomWarps.Sum(w => w.Value.Count);
        var solidityMaps = opened.State.RoomSolidityMaps.Count;

        return $"Load diagnostics: rooms={roomCount}, names={nameCount} (non-empty={nonEmptyNames}), mapLocations={locationCount}, warps={warpCount}, solidityMaps={solidityMaps}";
    }

    private static void ApplyWarpModel(WarpEntry target, WarpEntry source)
    {
        target.X1 = source.X1;
        target.Y1 = source.Y1;
        target.X2 = source.X2;
        target.Y2 = source.Y2;
        target.Data1Raw = source.Data1Raw;
        target.Data2Raw = source.Data2Raw;
        target.Index = source.Index;
    }

    private static bool WarpEquals(WarpEntry a, WarpEntry b)
    {
        return a.Index == b.Index &&
               a.X1 == b.X1 &&
               a.Y1 == b.Y1 &&
               a.X2 == b.X2 &&
               a.Y2 == b.Y2 &&
               a.Data1Raw == b.Data1Raw &&
               a.Data2Raw == b.Data2Raw;
    }

    private sealed class MapGestureSnapshot
    {
        public required RoomMapEditToolMode Tool { get; init; }

        public required int RoomIndex { get; init; }

        public short? LayerIndex { get; init; }

        public ushort[]? LayerBefore { get; init; }

        public byte[]? SolidityBefore { get; init; }

        public int? WarpIndex { get; init; }

        public WarpEntry? WarpBefore { get; init; }

        public bool WarpResize { get; init; }

        public int MapWidthTiles { get; init; }

        public int MapHeightTiles { get; init; }

        public int StartTileX { get; init; }

        public int StartTileY { get; init; }
    }
}


