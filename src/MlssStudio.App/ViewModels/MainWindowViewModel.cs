using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MlssStudio.App.Models;
using MlssStudio.App.Services;
using MlssStudio.Core.Models;
using MlssStudio.Core.Projects;
using MlssStudio.Core.Rendering;
using MlssStudio.Core.Workflows;
using Vector2 = System.Numerics.Vector2;

namespace MlssStudio.App.ViewModels;
public enum MapPaletteMode
{
    Preview,
    Tilemap,
    Solidmap,
    Warps
}

public enum MapPaintingTool
{
    Pencil
}

public enum EditorTab
{
    Map,
    Tileset
}

public enum DebugSpawnCharacter
{
    Mario,
    Luigi
}

public sealed class MainWindowViewModel : BindableBase
{
    private const string ProgramTitle = "MLSS Studio";
    private static readonly DebugMapPosition DefaultMarioDebugPosition = new() { X = 8, Y = 8 };
    private static readonly DebugMapPosition DefaultLuigiDebugPosition = new() { X = 24, Y = 8 };
    private readonly IRoomEditorWorkflowService _workflow;
    private readonly IEditorSettingsStore _settingsStore;
    private readonly IMlssProjectService _projectService;
    private readonly MapClipboardExporter _mapClipboardExporter = new();
    private readonly MgbaPlaytestCoordinator _mgbaPlaytest;

    private RoomSession? _session;
    private EditorAppSettings _appSettings;
    private MlssProject? _project;
    private string _statusMessage = "Create or open an MLSS Studio project to start.";
    private string _loadDiagnostics = string.Empty;
    private string _romPath = string.Empty;
    private string _roomSearchText = string.Empty;
    private RoomRecordEditorViewModel? _selectedRoom;
    private WarpEntryEditorViewModel? _selectedWarp;
    private bool _isBusy;
    private readonly Dictionary<RoomRenderChannel, LayerPanelItemViewModel> _layerItemsByChannel = [];
    private int _tileViewerSlot = 1;
    private static readonly double[] ZoomSteps = [0.5, 1.0, 2.0, 3.0, 4.0];
    private double _mapZoom = 1.0;
    private int _mapZoomStepIndex = 1;
    private int _mapWidthTiles;
    private int _mapHeightTiles;
    private RoomMapEditToolMode _selectedMapTool = RoomMapEditToolMode.VisualTiles;
    private MapPaletteMode _selectedPaletteMode = MapPaletteMode.Preview;
    private MapPaintingTool _selectedPaintingTool = MapPaintingTool.Pencil;
    private EditorTab _selectedEditorTab = EditorTab.Map;
    private int _selectedPaintLayer = 1;
    private int _selectedGraphicTileIndex;
    private WriteableBitmap? _tileViewerImage;
    private WriteableBitmap? _mapEditorImage;
    private WriteableBitmap? _tileset1Image;
    private WriteableBitmap? _tileset2Image;
    private WriteableBitmap? _tilesetBackgroundImage;
    private WriteableBitmap? _mapBackgroundImage;
    private byte[] _solidityOverlayValues = [];
    private int _solidityOverlayWidthTiles;
    private int _solidityOverlayHeightTiles;
    private int? _hoverTileId;
    private int? _hoverTilesetId;
    private int? _mapHoverTileX;
    private int? _mapHoverTileY;
    private int? _mapHoverTileId;
    private int _tilesetSelectionAnchorTileX;
    private int _tilesetSelectionAnchorTileY;
    private int _tilesetSelectionCurrentTileX;
    private int _tilesetSelectionCurrentTileY;
    private bool _isTilesetSelectionDragging;
    private int _selectedPatternWidth = 1;
    private int _selectedPatternHeight = 1;
    private int[] _selectedGraphicPatternTileIds = [0];
    private bool _isMapRightSelecting;
    private int _mapRightSelectionAnchorTileX;
    private int _mapRightSelectionAnchorTileY;
    private int _mapRightSelectionCurrentTileX;
    private int _mapRightSelectionCurrentTileY;
    private readonly MapViewportState _mapViewport = new();
    private Vector _mapScrollOffset = new(0, 0);
    private int _pendingScrollFeedbackSuppressions;
    private readonly Dictionary<short, List<int>> _visualPointerUsageIndex = [];
    private readonly Dictionary<short, List<int>> _solidityPointerUsageIndex = [];
    private DebugSpawnCharacter? _draggedDebugSpawnCharacter;
    private DebugMapPosition? _debugSpawnDragOriginalPosition;
    private DebugMapPosition? _draggedDebugSpawnPosition;
    private Vector2 _debugSpawnPointerOffset;

    public MainWindowViewModel(
        IRoomEditorWorkflowService workflow,
        IEditorSettingsStore settingsStore,
        IMgbaLaunchService mgbaLaunchService,
        IMgbaGdbClient mgbaGdbClient,
        IMlssProjectService? projectService = null)
    {
        _workflow = workflow;
        _settingsStore = settingsStore;
        _projectService = projectService ?? new MlssProjectService();
        _mgbaPlaytest = new MgbaPlaytestCoordinator(_settingsStore, mgbaLaunchService, mgbaGdbClient);
        _appSettings = _settingsStore.Load();
        _appSettings.RecentProjectPaths = RecentProjectHistory.Normalize(_appSettings.RecentProjectPaths);

        OpenRomPathCommand = new RelayCommand(() => { }, () => true);
        SaveCommand = new RelayCommand(Save, () => CanSave);
        UndoCommand = new RelayCommand(Undo, () => CanUndo);
        RedoCommand = new RelayCommand(Redo, () => CanRedo);

        SelectPreviewModeCommand = new RelayCommand(() => SelectPaletteMode(MapPaletteMode.Preview));
        SelectTilemapModeCommand = new RelayCommand(() => SelectPaletteMode(MapPaletteMode.Tilemap));
        SelectSolidmapModeCommand = new RelayCommand(() => SelectPaletteMode(MapPaletteMode.Solidmap));
        SelectWarpsModeCommand = new RelayCommand(() => SelectPaletteMode(MapPaletteMode.Warps));
        SelectLayer1Command = new RelayCommand(() => SelectLayer(1));
        SelectLayer2Command = new RelayCommand(() => SelectLayer(2));
        SelectLayer3Command = new RelayCommand(() => SelectLayer(3));

        SelectPencilCommand = new RelayCommand(() => SelectedPaintingTool = MapPaintingTool.Pencil);
        SelectMapTabCommand = new RelayCommand(() => SelectEditorTab(EditorTab.Map));
        SelectTilesetTabCommand = new RelayCommand(() => SelectEditorTab(EditorTab.Tileset));

        _tilesetBackgroundImage = CreateCheckerboardBackground(512, 512, 16, 0);
        InitializeLayerPanelItems();
        ApplyVisualizationPreset(MapPaletteMode.Preview, refreshRender: false);
        UpdateSelectionDerivedState();
    }

    public ObservableCollection<RoomRecordEditorViewModel> Rooms { get; } = [];

    public ObservableCollection<RoomRecordEditorViewModel> FilteredRooms { get; } = [];

    public ObservableCollection<RoomNameEntryEditorViewModel> RoomNames { get; } = [];

    public ObservableCollection<MapLocationEditorViewModel> MapLocations { get; } = [];

    public ObservableCollection<WarpEntryEditorViewModel> CurrentWarps { get; } = [];

    public ObservableCollection<LayerPanelItemViewModel> LayerPanelItems { get; } = [];

    public ObservableCollection<LayerPointerInfoViewModel> LayerPointerItems { get; } = [];

    public bool IsLayerSectionVisible => SelectedPaletteMode == MapPaletteMode.Tilemap;

    public bool IsPaintingSectionVisible => SelectedPaletteMode == MapPaletteMode.Tilemap;

    public bool IsModePreviewSelected => SelectedPaletteMode == MapPaletteMode.Preview;

    public bool IsModeTilemapSelected => SelectedPaletteMode == MapPaletteMode.Tilemap;

    public bool IsModeSolidmapSelected => SelectedPaletteMode == MapPaletteMode.Solidmap;

    public bool IsModeWarpsSelected => SelectedPaletteMode == MapPaletteMode.Warps;

    public bool IsLayer1Selected => SelectedPaintLayer == 1;

    public bool IsLayer2Selected => SelectedPaintLayer == 2;

    public bool IsLayer3Selected => SelectedPaintLayer == 3;

    public bool IsPaintPencilSelected => SelectedPaintingTool == MapPaintingTool.Pencil;

    public bool IsMapTabSelected => SelectedEditorTab == EditorTab.Map;

    public bool IsTilesetTabSelected => SelectedEditorTab == EditorTab.Tileset;

    public ICommand OpenRomPathCommand { get; }

    public RelayCommand SaveCommand { get; }

    public RelayCommand UndoCommand { get; }

    public RelayCommand RedoCommand { get; }

    public RelayCommand SelectPreviewModeCommand { get; }

    public RelayCommand SelectTilemapModeCommand { get; }

    public RelayCommand SelectSolidmapModeCommand { get; }

    public RelayCommand SelectWarpsModeCommand { get; }

    public RelayCommand SelectLayer1Command { get; }

    public RelayCommand SelectLayer2Command { get; }

    public RelayCommand SelectLayer3Command { get; }

    public RelayCommand SelectPencilCommand { get; }

    public RelayCommand SelectMapTabCommand { get; }

    public RelayCommand SelectTilesetTabCommand { get; }

    public EditorTab SelectedEditorTab
    {
        get => _selectedEditorTab;
        private set
        {
            if (!SetProperty(ref _selectedEditorTab, value))
            {
                return;
            }

            RaisePropertyChanged(nameof(IsMapTabSelected));
            RaisePropertyChanged(nameof(IsTilesetTabSelected));
        }
    }

    public RoomRecordEditorViewModel? SelectedRoom
    {
        get => _selectedRoom;
        set
        {
            if (!SetProperty(ref _selectedRoom, value))
            {
                return;
            }

            CancelDebugSpawnDrag();
            LoadRoomScopedData();
            RefreshRenderArtifacts(invalidateCache: true);
            RaiseWorkspacePresentationProperties();
            RaiseDebugSpawnProperties();
            RaiseCommandStates();
        }
    }

    public WarpEntryEditorViewModel? SelectedWarp
    {
        get => _selectedWarp;
        set => SetProperty(ref _selectedWarp, value);
    }
    public string RomPath
    {
        get => _romPath;
        private set
        {
            if (!SetProperty(ref _romPath, value))
            {
                return;
            }

            RaisePropertyChanged(nameof(WindowTitle));
        }
    }

    public string WindowTitle
    {
        get
        {
            var romBaseName = _project is not null
                ? Path.GetFileName(_project.RootDirectory)
                : string.IsNullOrWhiteSpace(RomPath)
                ? string.Empty
                : Path.GetFileNameWithoutExtension(RomPath);

            return string.IsNullOrWhiteSpace(romBaseName)
                ? ProgramTitle
                : $"{romBaseName} - {ProgramTitle}";
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string LoadDiagnostics
    {
        get => _loadDiagnostics;
        private set => SetProperty(ref _loadDiagnostics, value);
    }

    public string RoomSearchText
    {
        get => _roomSearchText;
        set
        {
            if (!SetProperty(ref _roomSearchText, value))
            {
                return;
            }

            ApplyRoomFilter();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public bool IsDirty => _workflow.IsDirty;

    public string DirtyStateText => IsDirty ? "Unsaved Changes" : "Saved";

    public string WorkspaceTitle => SelectedPaletteMode switch
    {
        MapPaletteMode.Preview => "Preview",
        MapPaletteMode.Tilemap => "Tilemap",
        MapPaletteMode.Solidmap => "SolidMap",
        MapPaletteMode.Warps => "Warps",
        _ => "Map"
    };

    public string WorkspaceSubtitle => SelectedPaletteMode switch
    {
        MapPaletteMode.Tilemap => $"Layer #{SelectedPaintLayer}",
        MapPaletteMode.Solidmap => "Collision overlay",
        MapPaletteMode.Warps => "Warp editing",
        _ => "Read only"
    };

    public string WorkspaceRoomText => SelectedRoom is null
        ? "No room selected"
        : $"{SelectedRoom.Index:000} - {SelectedRoom.ResolvedRoomName} ({MapWidthTiles}x{MapHeightTiles})";

    public bool HasRoomSelection => SelectedRoom is not null;

    public bool CanUndo => _workflow.CanUndo && !_workflow.IsMapInteractionActive;

    public bool CanRedo => _workflow.CanRedo && !_workflow.IsMapInteractionActive;

    public bool CanSave => _session is not null && IsDirty;

    public bool CanCopySelectedMap => _session is not null && SelectedRoom is not null;

    public bool CanLaunchMgba => _session is not null && SelectedRoom is not null && !IsDirty;

    public bool HasOpenSession => _session is not null;

    public bool HasOpenProject => _project is not null;

    public string ProjectPath => _project?.ManifestPath ?? string.Empty;

    public string? ConfiguredBaseRomPath => _appSettings.BaseRomPath;

    public IReadOnlyList<string> RecentProjectPaths => _appSettings.RecentProjectPaths;

    public RomCompatibilityResult InspectBaseRom(string path) => _projectService.InspectBaseRom(path);

    public bool CanDragDebugSpawns =>
        _project is not null && SelectedRoom is not null && SelectedPaletteMode == MapPaletteMode.Preview;

    public bool IsDebugSpawnDragActive => _draggedDebugSpawnCharacter.HasValue;

    public int MarioDebugX => GetEffectiveDebugPosition(DebugSpawnCharacter.Mario).X;

    public int MarioDebugY => GetEffectiveDebugPosition(DebugSpawnCharacter.Mario).Y;

    public int LuigiDebugX => GetEffectiveDebugPosition(DebugSpawnCharacter.Luigi).X;

    public int LuigiDebugY => GetEffectiveDebugPosition(DebugSpawnCharacter.Luigi).Y;

    public string MarioDebugPositionText => SelectedRoom is null ? "-" : $"({MarioDebugX}, {MarioDebugY})";

    public string LuigiDebugPositionText => SelectedRoom is null ? "-" : $"({LuigiDebugX}, {LuigiDebugY})";

    public bool HasMarioDebugPosition => SelectedRoom is not null;

    public bool HasLuigiDebugPosition => SelectedRoom is not null;

    public double MarioDebugCanvasX => (MarioDebugX * MapZoom) - 9;

    public double MarioDebugCanvasY => (MarioDebugY * MapZoom) - 9;

    public double LuigiDebugCanvasX => (LuigiDebugX * MapZoom) - 9;

    public double LuigiDebugCanvasY => (LuigiDebugY * MapZoom) - 9;

    public bool IsSavedState => !IsDirty;

    public string SelectedRoomLayerReferences
    {
        get
        {
            if (_session is null || SelectedRoom is null || SelectedRoom.Index < 0 || SelectedRoom.Index >= _session.State.LayerReferences.Count)
            {
                return "Layer refs: n/a";
            }

            var refs = _session.State.LayerReferences[SelectedRoom.Index];
            return $"Layer refs: L1={refs.Layer1Index}, L2={refs.Layer2Index}, L3={refs.Layer3Index}, Solidity={refs.SolidityMapIndex}";
        }
    }

    public bool ShowLayer1
    {
        get => IsLayerVisible(RoomRenderChannel.Layer1);
        set => SetLayerVisibility(RoomRenderChannel.Layer1, value, refreshRender: true);
    }

    public bool ShowLayer2
    {
        get => IsLayerVisible(RoomRenderChannel.Layer2);
        set => SetLayerVisibility(RoomRenderChannel.Layer2, value, refreshRender: true);
    }

    public bool ShowLayer3
    {
        get => IsLayerVisible(RoomRenderChannel.Layer3);
        set => SetLayerVisibility(RoomRenderChannel.Layer3, value, refreshRender: true);
    }

    public bool ShowWarpsOverlay
    {
        get => IsLayerVisible(RoomRenderChannel.Warp);
        set => SetLayerVisibility(RoomRenderChannel.Warp, value, refreshRender: true);
    }

    public bool ShowTileModsOverlay
    {
        get => IsLayerVisible(RoomRenderChannel.Solidity);
        set => SetLayerVisibility(RoomRenderChannel.Solidity, value, refreshRender: true);
    }

    private void InitializeLayerPanelItems()
    {
        LayerPanelItems.Clear();
        _layerItemsByChannel.Clear();

        AddLayerPanelItem(RoomRenderChannel.Layer1, "Layer #1");
        AddLayerPanelItem(RoomRenderChannel.Layer2, "Layer #2");
        AddLayerPanelItem(RoomRenderChannel.Layer3, "Layer #3");
        AddLayerPanelItem(RoomRenderChannel.Solidity, "SolidMap");
        AddLayerPanelItem(RoomRenderChannel.Warp, "Warps");
    }

    private void AddLayerPanelItem(RoomRenderChannel channel, string name)
    {
        var item = new LayerPanelItemViewModel(
            channel,
            name,
            toggleVisibility: ToggleLayerItemVisibility,
            toggleFocus: ToggleLayerItemFocus,
            isVisible: true);

        LayerPanelItems.Add(item);
        _layerItemsByChannel[channel] = item;
    }
    private void SelectPaletteMode(MapPaletteMode mode)
    {
        if (SelectedPaletteMode == mode)
        {
            ApplyVisualizationPreset(mode, refreshRender: true);
            return;
        }

        SelectedPaletteMode = mode;
    }

    private void SelectLayer(int layer)
    {
        SelectedPaintLayer = layer;
    }

    private void SelectEditorTab(EditorTab tab)
    {
        SelectedEditorTab = tab;
    }

    public MgbaLaunchResult BeginLaunchMgba()
    {
        var result = _mgbaPlaytest.BeginLaunch(
            _appSettings,
            RomPath,
            _session is not null,
            SelectedRoom?.Index,
            IsDirty);
        StatusMessage = result.StatusMessage;
        return result;
    }

    public MgbaLaunchResult SetMgbaExecutablePathAndLaunch(string mgbaPath)
    {
        if (!_mgbaPlaytest.TrySetExecutablePath(_appSettings, mgbaPath))
        {
            return SetLaunchStatus(MgbaLaunchOutcome.Failed, "The selected mGBA executable path is invalid.");
        }

        return BeginLaunchMgba();
    }

    public MgbaLaunchResult SetMgbaSaveStatePathAndLaunch(string saveStatePath)
    {
        if (!_mgbaPlaytest.TrySetSaveStatePath(_appSettings, saveStatePath))
        {
            return SetLaunchStatus(MgbaLaunchOutcome.Failed, "The selected mGBA save state path is invalid.");
        }

        return BeginLaunchMgba();
    }

    public void CancelMgbaExecutableSelection()
    {
        StatusMessage = "mGBA launch cancelled.";
    }

    public void CancelMgbaSaveStateSelection()
    {
        StatusMessage = "mGBA launch cancelled.";
    }

    public MapClipboardExportResult BuildSelectedMapClipboardPayload()
    {
        if (_session is null)
        {
            return SetMapClipboardStatus(false, "Load a ROM before copying map data.");
        }

        if (SelectedRoom is null)
        {
            return SetMapClipboardStatus(false, "Select a room before copying map data.");
        }

        var result = _mapClipboardExporter.Export(
            _session,
            SelectedRoom.Index,
            SelectedRoom.ResolvedRoomName);
        if (!result.Success)
        {
            StatusMessage = result.StatusMessage;
        }

        return result;
    }

    public void ReportStatus(string statusMessage)
    {
        StatusMessage = statusMessage;
    }

    public async Task<MgbaGdbCommandResult> WriteSelectedRoomToMgbaAndContinueAsync(CancellationToken ct = default)
    {
        if (_session is null)
        {
            return SetGdbStatus(false, "Load a ROM before sending a room to mGBA.");
        }

        if (SelectedRoom is null)
        {
            return SetGdbStatus(false, "Select a room before sending it to mGBA.");
        }

        var mario = GetEffectiveDebugPosition(DebugSpawnCharacter.Mario);
        var luigi = GetEffectiveDebugPosition(DebugSpawnCharacter.Luigi);
        var result = await _mgbaPlaytest.WriteDebugSpawnAndContinueAsync(
            new MgbaDebugSpawnRequest
            {
                RoomId = (ushort)SelectedRoom.Index,
                MarioX = mario.X,
                MarioY = mario.Y,
                LuigiX = luigi.X,
                LuigiY = luigi.Y
            },
            ct);
        StatusMessage = result.StatusMessage;
        return result;
    }

    private bool IsMapEditingEnabled =>
        SelectedPaletteMode is MapPaletteMode.Tilemap or MapPaletteMode.Warps;

    private void RaisePaletteSelectionProperties()
    {
        RaisePropertyChanged(nameof(IsLayerSectionVisible));
        RaisePropertyChanged(nameof(IsPaintingSectionVisible));

        RaisePropertyChanged(nameof(IsModePreviewSelected));
        RaisePropertyChanged(nameof(IsModeTilemapSelected));
        RaisePropertyChanged(nameof(IsModeSolidmapSelected));
        RaisePropertyChanged(nameof(IsModeWarpsSelected));
        RaisePropertyChanged(nameof(CanDragDebugSpawns));

        RaisePropertyChanged(nameof(IsLayer1Selected));
        RaisePropertyChanged(nameof(IsLayer2Selected));
        RaisePropertyChanged(nameof(IsLayer3Selected));

        RaisePropertyChanged(nameof(IsPaintPencilSelected));
    }

    private void RaiseWorkspacePresentationProperties()
    {
        RaisePropertyChanged(nameof(WorkspaceTitle));
        RaisePropertyChanged(nameof(WorkspaceSubtitle));
        RaisePropertyChanged(nameof(WorkspaceRoomText));
        RaisePropertyChanged(nameof(HasRoomSelection));
    }

    private bool IsLayerVisible(RoomRenderChannel channel)
    {
        return _layerItemsByChannel.TryGetValue(channel, out var item) && item.IsVisible;
    }

    private RoomRenderChannel? GetFocusedLayerChannel()
    {
        foreach (var item in LayerPanelItems)
        {
            if (item.IsFocused)
            {
                return item.Channel;
            }
        }

        return null;
    }

    private void ToggleLayerItemVisibility(LayerPanelItemViewModel item)
    {
        var changed = SetLayerVisibility(item.Channel, !item.IsVisible, refreshRender: false);
        if (changed)
        {
            OnLayerPanelRenderStateChanged();
        }
    }

    private void ToggleLayerItemFocus(LayerPanelItemViewModel item)
    {
        var changed = false;
        if (item.IsFocused)
        {
            item.SetFocused(false);
            changed = true;
        }
        else
        {
            if (!item.IsVisible)
            {
                item.SetVisible(true);
                changed = true;
            }

            foreach (var layerItem in LayerPanelItems)
            {
                var shouldFocus = ReferenceEquals(layerItem, item);
                if (layerItem.IsFocused != shouldFocus)
                {
                    layerItem.SetFocused(shouldFocus);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            OnLayerPanelRenderStateChanged();
        }
    }

    private bool SetLayerVisibility(RoomRenderChannel channel, bool visible, bool refreshRender)
    {
        if (!_layerItemsByChannel.TryGetValue(channel, out var item))
        {
            return false;
        }

        var changed = false;
        if (item.IsVisible != visible)
        {
            item.SetVisible(visible);
            changed = true;
        }

        if (!visible && item.IsFocused)
        {
            item.SetFocused(false);
            changed = true;
        }

        if (changed && refreshRender)
        {
            OnLayerPanelRenderStateChanged();
        }

        return changed;
    }

    private void OnLayerPanelRenderStateChanged()
    {
        RaiseLayerCompatibilityPropertyChanges();
        RaisePropertyChanged(nameof(ShowSolidityHexOverlay));
        RefreshRenderArtifacts(invalidateCache: false);
    }

    private void ApplyVisualizationPreset(MapPaletteMode mode, bool refreshRender)
    {
        var focusedChannel = mode switch
        {
            MapPaletteMode.Tilemap => SelectedPaintLayer switch
            {
                2 => RoomRenderChannel.Layer2,
                3 => RoomRenderChannel.Layer3,
                _ => RoomRenderChannel.Layer1
            },
            MapPaletteMode.Solidmap => RoomRenderChannel.Solidity,
            MapPaletteMode.Warps => RoomRenderChannel.Warp,
            _ => (RoomRenderChannel?)null
        };

        var changed = false;
        foreach (var item in LayerPanelItems)
        {
            var shouldBeVisible = item.Channel switch
            {
                RoomRenderChannel.Layer1 or RoomRenderChannel.Layer2 or RoomRenderChannel.Layer3 => true,
                RoomRenderChannel.Solidity => mode == MapPaletteMode.Solidmap,
                RoomRenderChannel.Warp => mode == MapPaletteMode.Warps,
                _ => false
            };
            var shouldBeFocused = item.Channel == focusedChannel;

            if (item.IsVisible != shouldBeVisible)
            {
                item.SetVisible(shouldBeVisible);
                changed = true;
            }

            if (item.IsFocused != shouldBeFocused)
            {
                item.SetFocused(shouldBeFocused);
                changed = true;
            }
        }

        if (changed && refreshRender)
        {
            OnLayerPanelRenderStateChanged();
        }
        else if (changed)
        {
            RaiseLayerCompatibilityPropertyChanges();
            RaisePropertyChanged(nameof(ShowSolidityHexOverlay));
        }
    }

    private void RaiseLayerCompatibilityPropertyChanges()
    {
        RaisePropertyChanged(nameof(ShowLayer1));
        RaisePropertyChanged(nameof(ShowLayer2));
        RaisePropertyChanged(nameof(ShowLayer3));
        RaisePropertyChanged(nameof(ShowWarpsOverlay));
        RaisePropertyChanged(nameof(ShowTileModsOverlay));
    }

    private void RebuildLayerPointerUsageIndex()
    {
        _visualPointerUsageIndex.Clear();
        _solidityPointerUsageIndex.Clear();

        if (_session is null)
        {
            return;
        }

        for (var roomIndex = 0; roomIndex < _session.State.LayerReferences.Count; roomIndex++)
        {
            var refs = _session.State.LayerReferences[roomIndex];
            AddPointerUsage(_visualPointerUsageIndex, refs.Layer1Index, roomIndex);
            AddPointerUsage(_visualPointerUsageIndex, refs.Layer2Index, roomIndex);
            AddPointerUsage(_visualPointerUsageIndex, refs.Layer3Index, roomIndex);
            AddPointerUsage(_solidityPointerUsageIndex, refs.SolidityMapIndex, roomIndex);
        }
    }

    private static void AddPointerUsage(Dictionary<short, List<int>> usageIndex, short pointerId, int roomIndex)
    {
        if (pointerId < 0)
        {
            return;
        }

        if (!usageIndex.TryGetValue(pointerId, out var list))
        {
            list = [];
            usageIndex[pointerId] = list;
        }

        list.Add(roomIndex);
    }

    private void RefreshLayerPointerPanel(bool rebuildUsageIndex)
    {
        if (rebuildUsageIndex)
        {
            RebuildLayerPointerUsageIndex();
        }

        LayerPointerItems.Clear();
        if (_session is null || SelectedRoom is null)
        {
            return;
        }

        if (SelectedRoom.Index < 0 || SelectedRoom.Index >= _session.State.LayerReferences.Count)
        {
            return;
        }

        var refs = _session.State.LayerReferences[SelectedRoom.Index];
        LayerPointerItems.Add(CreateLayerPointerInfo("Layer #1", refs.Layer1Index, _visualPointerUsageIndex, SelectedRoom.Index));
        LayerPointerItems.Add(CreateLayerPointerInfo("Layer #2", refs.Layer2Index, _visualPointerUsageIndex, SelectedRoom.Index));
        LayerPointerItems.Add(CreateLayerPointerInfo("Layer #3", refs.Layer3Index, _visualPointerUsageIndex, SelectedRoom.Index));
        LayerPointerItems.Add(CreateLayerPointerInfo("SolidMap", refs.SolidityMapIndex, _solidityPointerUsageIndex, SelectedRoom.Index));
    }

    private static LayerPointerInfoViewModel CreateLayerPointerInfo(
        string slot,
        short pointerId,
        Dictionary<short, List<int>> usageIndex,
        int selectedRoomIndex)
    {
        if (pointerId >= 0 && usageIndex.TryGetValue(pointerId, out var roomsUsingPointer))
        {
            var others = roomsUsingPointer.Where(roomId => roomId != selectedRoomIndex).Distinct().OrderBy(roomId => roomId).ToArray();
            return new LayerPointerInfoViewModel(slot, pointerId, others);
        }

        return new LayerPointerInfoViewModel(slot, pointerId, Array.Empty<int>());
    }

    public int TileViewerSlot
    {
        get => _tileViewerSlot;
        set
        {
            var normalized = value == 2 ? 2 : 1;
            if (!SetProperty(ref _tileViewerSlot, normalized))
            {
                return;
            }

            RaisePropertyChanged(nameof(ShowSolidityHexOverlay));
            RefreshRenderArtifacts(invalidateCache: false);
        }
    }

    public IReadOnlyList<double> MapZoomSteps { get; } = ZoomSteps;

    public int MapZoomStepIndex
    {
        get => _mapZoomStepIndex;
        set => ApplyZoomStep(value, anchorInViewport: null);
    }

    public double MapZoom
    {
        get => _mapZoom;
        set
        {
            var snapped = SnapZoom(value);
            var index = Array.IndexOf(ZoomSteps, snapped);
            if (index < 0)
            {
                return;
            }

            ApplyZoomStep(index, anchorInViewport: null);
        }
    }

    public string MapZoomText => $"{MapZoom:0.0}x";

    public double MapBasePixelWidth => MapWidthTiles * 16.0;

    public double MapBasePixelHeight => MapHeightTiles * 16.0;

    public double MapProjectedWidth => _mapViewport.ProjectedCanvasPx.X;

    public double MapProjectedHeight => _mapViewport.ProjectedCanvasPx.Y;

    public double MapPaddingLeft => _mapViewport.PaddingPx.X;

    public double MapPaddingTop => _mapViewport.PaddingPx.Y;

    public double MapVirtualWidth => _mapViewport.ScrollableSizePx.X;

    public double MapVirtualHeight => _mapViewport.ScrollableSizePx.Y;

    public double MapDisplayWidth => MapProjectedWidth;

    public double MapDisplayHeight => MapProjectedHeight;

    public Vector MapScrollOffset
    {
        get => _mapScrollOffset;
        private set => SetProperty(ref _mapScrollOffset, value);
    }

    public int MapWidthTiles
    {
        get => _mapWidthTiles;
        private set
        {
            if (!SetProperty(ref _mapWidthTiles, value))
            {
                return;
            }

            RaisePropertyChanged(nameof(WorkspaceRoomText));
        }
    }

    public int MapHeightTiles
    {
        get => _mapHeightTiles;
        private set
        {
            if (!SetProperty(ref _mapHeightTiles, value))
            {
                return;
            }

            RaisePropertyChanged(nameof(WorkspaceRoomText));
        }
    }


    public MapPaletteMode SelectedPaletteMode
    {
        get => _selectedPaletteMode;
        set
        {
            if (!SetProperty(ref _selectedPaletteMode, value))
            {
                return;
            }

            switch (value)
            {
                case MapPaletteMode.Tilemap:
                    SelectedMapTool = RoomMapEditToolMode.VisualTiles;
                    break;
                case MapPaletteMode.Solidmap:
                    SelectedMapTool = RoomMapEditToolMode.SolidityTiles;
                    break;
                case MapPaletteMode.Warps:
                    SelectedMapTool = RoomMapEditToolMode.Warps;
                    break;
                case MapPaletteMode.Preview:
                    StatusMessage = "Preview mode: editing is disabled.";
                    break;
            }

            if (value != MapPaletteMode.Tilemap && _isMapRightSelecting)
            {
                _isMapRightSelecting = false;
                RaisePropertyChanged(nameof(MapHoverSelectionVisible));
            }

            if (value != MapPaletteMode.Preview)
            {
                CancelDebugSpawnDrag();
            }

            ApplyVisualizationPreset(value, refreshRender: true);
            RaisePaletteSelectionProperties();
            RaiseWorkspacePresentationProperties();
            RaisePropertyChanged(nameof(MapHoverSelectionRect));
        }
    }

    public MapPaintingTool SelectedPaintingTool
    {
        get => _selectedPaintingTool;
        set
        {
            if (!SetProperty(ref _selectedPaintingTool, value))
            {
                return;
            }

            RaisePropertyChanged(nameof(IsPaintPencilSelected));
        }
    }

    public RoomMapEditToolMode SelectedMapTool
    {
        get => _selectedMapTool;
        set
        {
            if (!SetProperty(ref _selectedMapTool, value))
            {
                return;
            }

            if (value != RoomMapEditToolMode.VisualTiles && _isMapRightSelecting)
            {
                _isMapRightSelecting = false;
                RaisePropertyChanged(nameof(MapHoverSelectionVisible));
            }

            RaisePropertyChanged(nameof(MapHoverSelectionRect));
            RaisePropertyChanged(nameof(MapHoverSelectionVisible));
        }
    }

    public int SelectedPaintLayer
    {
        get => _selectedPaintLayer;
        set
        {
            var clamped = IsLayerSectionVisible ? Math.Clamp(value, 1, 3) : 1;
            if (!SetProperty(ref _selectedPaintLayer, clamped))
            {
                return;
            }

            RaisePropertyChanged(nameof(IsLayer1Selected));
            RaisePropertyChanged(nameof(IsLayer2Selected));
            RaisePropertyChanged(nameof(IsLayer3Selected));
            RaisePropertyChanged(nameof(WorkspaceSubtitle));
            RefreshMapHoverTileInfo(forceNotify: true);
            if (SelectedPaletteMode == MapPaletteMode.Tilemap)
            {
                ApplyVisualizationPreset(MapPaletteMode.Tilemap, refreshRender: true);
            }
        }
    }

    public int SelectedGraphicTileIndex
    {
        get => _selectedGraphicTileIndex;
        set
        {
            var clamped = Math.Clamp(value, 0, 1023);
            if (!SetProperty(ref _selectedGraphicTileIndex, clamped))
            {
                return;
            }

            _tilesetSelectionAnchorTileX = clamped % 32;
            _tilesetSelectionAnchorTileY = clamped / 32;
            _tilesetSelectionCurrentTileX = _tilesetSelectionAnchorTileX;
            _tilesetSelectionCurrentTileY = _tilesetSelectionAnchorTileY;
            UpdateSelectionDerivedState();
        }
    }
    public WriteableBitmap? TileViewerImage
    {
        get => _tileViewerImage;
        private set => SetProperty(ref _tileViewerImage, value);
    }

    public WriteableBitmap? MapEditorImage
    {
        get => _mapEditorImage;
        private set => SetProperty(ref _mapEditorImage, value);
    }

    public WriteableBitmap? Tileset1Image
    {
        get => _tileset1Image;
        private set => SetProperty(ref _tileset1Image, value);
    }

    public WriteableBitmap? Tileset2Image
    {
        get => _tileset2Image;
        private set => SetProperty(ref _tileset2Image, value);
    }
    public WriteableBitmap? TilesetBackgroundImage => _tilesetBackgroundImage;

    public WriteableBitmap? MapBackgroundImage => _mapBackgroundImage;

    public byte[] SolidityOverlayValues => _solidityOverlayValues;

    public int SolidityOverlayWidthTiles => _solidityOverlayWidthTiles;

    public int SolidityOverlayHeightTiles => _solidityOverlayHeightTiles;

    public bool ShowSolidityHexOverlay =>
        ShowTileModsOverlay &&
        MapZoom >= 1.0 &&
        _solidityOverlayValues.Length > 0 &&
        _solidityOverlayWidthTiles > 0 &&
        _solidityOverlayHeightTiles > 0;

    public string HoverTileText => _hoverTileId.HasValue && _hoverTilesetId.HasValue
        ? $"Tile #{_hoverTileId.Value} (tileset #{_hoverTilesetId.Value})"
        : $"Tile #{SelectedGraphicTileIndex} (tileset #{((SelectedGraphicTileIndex / 512) + 1)})";

    public string MapHoverInfoText
    {
        get
        {
            var mapSection = SelectedRoom is not null
                ? $"{SelectedRoom.Index:X3}:{SelectedRoom.ResolvedRoomName} ({MapWidthTiles}x{MapHeightTiles})"
                : "---:- (0x0)";

            return _mapHoverTileX.HasValue && _mapHoverTileY.HasValue && _mapHoverTileId.HasValue
                ? $"{mapSection} | Tile #{_mapHoverTileId.Value} ({_mapHoverTileX.Value}, {_mapHoverTileY.Value})"
                : mapSection;
        }
    }

    public bool IsMapRightSelecting => _isMapRightSelecting;

    public bool TilesetSelectionVisible => true;

    public Rect TilesetSelectionRect
    {
        get
        {
            var minX = Math.Min(_tilesetSelectionAnchorTileX, _tilesetSelectionCurrentTileX);
            var minY = Math.Min(_tilesetSelectionAnchorTileY, _tilesetSelectionCurrentTileY);
            return new Rect(minX * 16.0, minY * 16.0, _selectedPatternWidth * 16.0, _selectedPatternHeight * 16.0);
        }
    }

    public int SelectedPatternWidth => _selectedPatternWidth;

    public int SelectedPatternHeight => _selectedPatternHeight;

    public bool MapHoverSelectionVisible
    {
        get
        {
            if (_isMapRightSelecting)
            {
                return MapWidthTiles > 0 && MapHeightTiles > 0;
            }

            return IsMapEditingEnabled && _mapHoverTileX.HasValue && _mapHoverTileY.HasValue;
        }
    }

    public Rect MapHoverSelectionRect
    {
        get
        {
            if (!MapHoverSelectionVisible || MapWidthTiles <= 0 || MapHeightTiles <= 0 || MapDisplayWidth <= 0 || MapDisplayHeight <= 0)
            {
                return default;
            }

            var tileWidth = MapDisplayWidth / MapWidthTiles;
            var tileHeight = MapDisplayHeight / MapHeightTiles;

            int originTileX;
            int originTileY;
            int widthTiles;
            int heightTiles;

            if (_isMapRightSelecting)
            {
                var minX = Math.Min(_mapRightSelectionAnchorTileX, _mapRightSelectionCurrentTileX);
                var minY = Math.Min(_mapRightSelectionAnchorTileY, _mapRightSelectionCurrentTileY);
                var maxX = Math.Max(_mapRightSelectionAnchorTileX, _mapRightSelectionCurrentTileX);
                var maxY = Math.Max(_mapRightSelectionAnchorTileY, _mapRightSelectionCurrentTileY);

                originTileX = minX;
                originTileY = minY;
                widthTiles = (maxX - minX) + 1;
                heightTiles = (maxY - minY) + 1;
            }
            else
            {
                if (!_mapHoverTileX.HasValue || !_mapHoverTileY.HasValue)
                {
                    return default;
                }

                originTileX = _mapHoverTileX.Value;
                originTileY = _mapHoverTileY.Value;
                widthTiles = SelectedPaletteMode == MapPaletteMode.Tilemap
                    ? Math.Max(1, _selectedPatternWidth)
                    : 1;
                heightTiles = SelectedPaletteMode == MapPaletteMode.Tilemap
                    ? Math.Max(1, _selectedPatternHeight)
                    : 1;
            }

            originTileX = Math.Clamp(originTileX, 0, Math.Max(0, MapWidthTiles - 1));
            originTileY = Math.Clamp(originTileY, 0, Math.Max(0, MapHeightTiles - 1));

            var visibleWidthTiles = Math.Max(1, Math.Min(widthTiles, MapWidthTiles - originTileX));
            var visibleHeightTiles = Math.Max(1, Math.Min(heightTiles, MapHeightTiles - originTileY));

            return new Rect(
                originTileX * tileWidth,
                originTileY * tileHeight,
                visibleWidthTiles * tileWidth,
                visibleHeightTiles * tileHeight);
        }
    }

    public void CreateProject(string baseRomPath, string projectDirectory, bool allowHashMismatch)
    {
        try
        {
            IsBusy = true;
            var project = _projectService.Create(baseRomPath, projectDirectory, allowHashMismatch);
            OpenProjectCore(project);
            _appSettings.BaseRomPath = Path.GetFullPath(baseRomPath);
            _appSettings.BaseRomMd5 = project.Manifest.BaseRomMd5;
            _appSettings.BaseRomSha256 = project.Manifest.BaseRomSha256;
            var settingsWarning = RememberRecentProject(project.ManifestPath);
            StatusMessage = settingsWarning is null
                ? $"Created project at {project.RootDirectory}."
                : $"Created project at {project.RootDirectory}. {settingsWarning}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to create project: {ex.Message}";
            throw;
        }
        finally
        {
            IsBusy = false;
            RaiseCommandStates();
        }
    }

    public void OpenProject(string manifestPath)
    {
        try
        {
            IsBusy = true;
            var project = _projectService.Open(manifestPath);
            OpenProjectCore(project);
            var settingsWarning = RememberRecentProject(project.ManifestPath);
            StatusMessage = settingsWarning is null
                ? $"Opened project {Path.GetFileName(project.RootDirectory)}."
                : $"Opened project {Path.GetFileName(project.RootDirectory)}. {settingsWarning}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to open project: {ex.Message}";
            throw;
        }
        finally
        {
            IsBusy = false;
            RaiseCommandStates();
        }
    }

    public void RemoveRecentProject(string manifestPath)
    {
        _appSettings.RecentProjectPaths = RecentProjectHistory.Remove(
            _appSettings.RecentProjectPaths,
            manifestPath);
        RaisePropertyChanged(nameof(RecentProjectPaths));

        try
        {
            _settingsStore.Save(_appSettings);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not update recent projects: {ex.Message}";
        }
    }

    private string? RememberRecentProject(string manifestPath)
    {
        _appSettings.RecentProjectPaths = RecentProjectHistory.Add(
            _appSettings.RecentProjectPaths,
            manifestPath);
        RaisePropertyChanged(nameof(RecentProjectPaths));

        try
        {
            _settingsStore.Save(_appSettings);
            return null;
        }
        catch (Exception ex)
        {
            return $"Could not update recent projects: {ex.Message}";
        }
    }

    public void OpenRom(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusMessage = "Failed to open ROM: file path is empty.";
            return;
        }

        var normalizedPath = Path.GetFullPath(path);
        if (!File.Exists(normalizedPath))
        {
            StatusMessage = $"Failed to open ROM: file not found - {normalizedPath}";
            return;
        }

        try
        {
            IsBusy = true;
            var openResult = _workflow.Open(normalizedPath);
            ApplyOpenedSession(openResult.Session, normalizedPath, openResult.LoadDiagnostics);
            StatusMessage = openResult.StatusMessage;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to open ROM: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            RaiseCommandStates();
        }
    }
    public void CloseSession()
    {
        CancelDebugSpawnDrag();
        _workflow.Close();
        _session = null;
        _project = null;
        RomPath = string.Empty;
        LoadDiagnostics = string.Empty;
        ClearOpenRomCollections();
        StatusMessage = "Project closed.";
        RaisePropertyChanged(nameof(ProjectPath));
        RaisePropertyChanged(nameof(HasOpenProject));
        RaiseCommandStates();
    }

    private void OpenProjectCore(MlssProject project)
    {
        var openResult = _workflow.Open(project.WorkingRomPath);
        _project = project;
        ApplyOpenedSession(openResult.Session, project.WorkingRomPath, openResult.LoadDiagnostics);
        RaisePropertyChanged(nameof(ProjectPath));
        RaisePropertyChanged(nameof(HasOpenProject));
        RaisePropertyChanged(nameof(WindowTitle));
    }

    private RoomDebugSpawn? GetCurrentDebugSpawn()
    {
        if (_project is null || SelectedRoom is null)
        {
            return null;
        }

        return _project.Manifest.DebugSpawns.GetValueOrDefault(SelectedRoom.Index);
    }

    private DebugMapPosition GetEffectiveDebugPosition(DebugSpawnCharacter character)
    {
        if (_draggedDebugSpawnCharacter == character && _draggedDebugSpawnPosition is not null)
        {
            return _draggedDebugSpawnPosition;
        }

        var stored = GetCurrentDebugSpawn();
        return character == DebugSpawnCharacter.Mario
            ? stored?.Mario ?? DefaultMarioDebugPosition
            : stored?.Luigi ?? DefaultLuigiDebugPosition;
    }

    public bool BeginDebugSpawnDrag(DebugSpawnCharacter character, double viewportX, double viewportY)
    {
        if (!CanDragDebugSpawns ||
            !TryGetMapWorldFromViewport(viewportX, viewportY, allowOutsideMap: false, out var pointerPosition))
        {
            return false;
        }

        var current = GetEffectiveDebugPosition(character);
        _draggedDebugSpawnCharacter = character;
        _debugSpawnDragOriginalPosition = current;
        _draggedDebugSpawnPosition = current;
        _debugSpawnPointerOffset = new Vector2(
            pointerPosition.X - current.X,
            pointerPosition.Y - current.Y);
        RaisePropertyChanged(nameof(IsDebugSpawnDragActive));
        return true;
    }

    public void UpdateDebugSpawnDrag(double viewportX, double viewportY)
    {
        if (!_draggedDebugSpawnCharacter.HasValue ||
            !TryGetMapWorldFromViewport(viewportX, viewportY, allowOutsideMap: true, out var pointerPosition))
        {
            return;
        }

        var maxX = Math.Max(0, MapWidthTiles * 16 - 1);
        var maxY = Math.Max(0, MapHeightTiles * 16 - 1);
        var next = new DebugMapPosition
        {
            X = Math.Clamp(
                (int)Math.Round(pointerPosition.X - _debugSpawnPointerOffset.X, MidpointRounding.AwayFromZero),
                0,
                maxX),
            Y = Math.Clamp(
                (int)Math.Round(pointerPosition.Y - _debugSpawnPointerOffset.Y, MidpointRounding.AwayFromZero),
                0,
                maxY)
        };

        if (_draggedDebugSpawnPosition == next)
        {
            return;
        }

        _draggedDebugSpawnPosition = next;
        RaiseDebugSpawnProperties();
    }

    public void EndDebugSpawnDrag()
    {
        if (!_draggedDebugSpawnCharacter.HasValue || _draggedDebugSpawnPosition is null)
        {
            return;
        }

        var character = _draggedDebugSpawnCharacter.Value;
        var position = _draggedDebugSpawnPosition;
        var changed = position != _debugSpawnDragOriginalPosition;
        ClearDebugSpawnDragState();
        if (changed)
        {
            SetDebugPosition(character, position);
        }
        else
        {
            RaiseDebugSpawnProperties();
        }
    }

    public void CancelDebugSpawnDrag()
    {
        if (!_draggedDebugSpawnCharacter.HasValue)
        {
            return;
        }

        ClearDebugSpawnDragState();
        RaiseDebugSpawnProperties();
    }

    private void ClearDebugSpawnDragState()
    {
        _draggedDebugSpawnCharacter = null;
        _debugSpawnDragOriginalPosition = null;
        _draggedDebugSpawnPosition = null;
        _debugSpawnPointerOffset = Vector2.Zero;
        RaisePropertyChanged(nameof(IsDebugSpawnDragActive));
    }

    private void SetDebugPosition(DebugSpawnCharacter character, DebugMapPosition position)
    {
        if (_project is null || SelectedRoom is null)
        {
            return;
        }

        var roomIndex = SelectedRoom.Index;
        var hadPrevious = _project.Manifest.DebugSpawns.TryGetValue(roomIndex, out var previous);
        var current = previous ?? new RoomDebugSpawn();
        var updated = character == DebugSpawnCharacter.Mario
            ? current with { Mario = position }
            : current with { Luigi = position };
        ApplyDebugSpawnState(roomIndex, hasValue: true, value: updated);

        _workflow.RegisterMutation(
            undo: () => ApplyDebugSpawnState(roomIndex, hadPrevious, previous),
            redo: () => ApplyDebugSpawnState(roomIndex, hasValue: true, value: updated));

        StatusMessage = $"Changed {character} playtest position to ({position.X}, {position.Y}).";
        RaiseCommandStates();
    }

    private void ApplyDebugSpawnState(int roomIndex, bool hasValue, RoomDebugSpawn? value)
    {
        if (_project is null)
        {
            return;
        }

        if (hasValue && value is not null)
        {
            _project.Manifest.DebugSpawns[roomIndex] = value;
        }
        else
        {
            _project.Manifest.DebugSpawns.Remove(roomIndex);
        }

        if (SelectedRoom?.Index == roomIndex)
        {
            RaiseDebugSpawnProperties();
        }
    }

    private void RaiseDebugSpawnProperties()
    {
        RaisePropertyChanged(nameof(MarioDebugX));
        RaisePropertyChanged(nameof(MarioDebugY));
        RaisePropertyChanged(nameof(LuigiDebugX));
        RaisePropertyChanged(nameof(LuigiDebugY));
        RaisePropertyChanged(nameof(MarioDebugPositionText));
        RaisePropertyChanged(nameof(LuigiDebugPositionText));
        RaisePropertyChanged(nameof(HasMarioDebugPosition));
        RaisePropertyChanged(nameof(HasLuigiDebugPosition));
        RaisePropertyChanged(nameof(MarioDebugCanvasX));
        RaisePropertyChanged(nameof(MarioDebugCanvasY));
        RaisePropertyChanged(nameof(LuigiDebugCanvasX));
        RaisePropertyChanged(nameof(LuigiDebugCanvasY));
        RaisePropertyChanged(nameof(CanDragDebugSpawns));
    }
    private void ApplyOpenedSession(RoomSession opened, string romPath, string diagnostics)
    {
        _session = opened;
        RomPath = romPath;

        ClearOpenRomCollections();

        foreach (var room in opened.State.Rooms)
        {
            Rooms.Add(new RoomRecordEditorViewModel(room, RegisterMutation));
        }

        foreach (var name in opened.State.RoomNames)
        {
            var vm = new RoomNameEntryEditorViewModel(name, RegisterMutation);
            vm.PropertyChanged += RoomNameViewModelOnPropertyChanged;
            RoomNames.Add(vm);
        }

        foreach (var location in opened.State.MapLocations)
        {
            MapLocations.Add(new MapLocationEditorViewModel(location, RegisterMutation));
        }

        RefreshRoomDisplayNames();
        RebuildLayerPointerUsageIndex();
        ApplyRoomFilter();
        SelectedRoom = FilteredRooms.FirstOrDefault();
        LoadDiagnostics = diagnostics;
    }

    private void ClearOpenRomCollections()
    {
        foreach (var nameVm in RoomNames)
        {
            nameVm.PropertyChanged -= RoomNameViewModelOnPropertyChanged;
        }

        Rooms.Clear();
        FilteredRooms.Clear();
        RoomNames.Clear();
        MapLocations.Clear();
        CurrentWarps.Clear();
        SelectedRoom = null;
        SelectedWarp = null;
        MapWidthTiles = 0;
        MapHeightTiles = 0;
        ConfigureViewportCanvas(centerCanvas: true);

        TileViewerImage = null;
        MapEditorImage = null;
        Tileset1Image = null;
        Tileset2Image = null;

        _mapBackgroundImage = null;
        RaisePropertyChanged(nameof(MapBackgroundImage));

        _hoverTileId = null;
        _hoverTilesetId = null;
        _mapHoverTileId = null;
        _isMapRightSelecting = false;
        LayerPointerItems.Clear();
        _visualPointerUsageIndex.Clear();
        _solidityPointerUsageIndex.Clear();
        RaisePropertyChanged(nameof(HoverTileText));
        RaisePropertyChanged(nameof(MapHoverInfoText));
    }
    public void Save()
    {
        if (_session is null)
        {
            return;
        }

        try
        {
            IsBusy = true;
            var result = _workflow.Save(
                persistAdditionalState: _project is null
                    ? null
                    : () => _projectService.RefreshWorkingRomHash(_project));

            StatusMessage = result.StatusMessage;
            ApplyActionResult(result);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Save failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            RaiseCommandStates();
        }
    }

    public void Undo()
    {
        var result = _workflow.Undo();
        StatusMessage = result.StatusMessage;
        ApplyActionResult(result);
    }

    public void Redo()
    {
        var result = _workflow.Redo();
        StatusMessage = result.StatusMessage;
        ApplyActionResult(result);
    }

    public void RegisterMutation(Action undo, Action redo, string? coalesceKey = null)
    {
        _workflow.RegisterMutation(
            undo: () =>
            {
                undo();
                RefreshRoomDisplayNames();
                RefreshRenderArtifacts(invalidateCache: true, preserveViewportScroll: true);
                LoadRoomScopedData();
            },
            redo: () =>
            {
                redo();
                RefreshRoomDisplayNames();
                RefreshRenderArtifacts(invalidateCache: true, preserveViewportScroll: true);
                LoadRoomScopedData();
            },
            coalesceKey);

        RefreshRoomDisplayNames();
        RefreshRenderArtifacts(invalidateCache: true);
        RaiseCommandStates();
    }

    public void BeginMapInteraction(double viewportX, double viewportY)
    {
        if (!IsMapEditingEnabled)
        {
            return;
        }

        if (_isMapRightSelecting || _session is null || SelectedRoom is null)
        {
            return;
        }

        if (!TryGetMapTileFromViewport(viewportX, viewportY, out var tileX, out var tileY))
        {
            return;
        }

        SetMapHover(tileX, tileY);
        SelectWarpAtTile(tileX, tileY);

        var result = _workflow.BeginMapInteraction(BuildMapEditContext(), tileX, tileY, MapWidthTiles, MapHeightTiles);
        if (!string.IsNullOrWhiteSpace(result.StatusMessage))
        {
            StatusMessage = result.StatusMessage;
        }

        ApplyActionResult(result);
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
        RaiseDebugSpawnProperties();
    }

    private void SelectWarpAtTile(int tileX, int tileY)
    {
        if (SelectedPaletteMode != MapPaletteMode.Warps || CurrentWarps.Count == 0)
        {
            return;
        }

        var hit = CurrentWarps.FirstOrDefault(warp =>
            !warp.IsTerminator &&
            IsTileWithinWarp(tileX, tileY, warp));

        if (hit is null)
        {
            return;
        }

        if (!ReferenceEquals(SelectedWarp, hit))
        {
            SelectedWarp = hit;
        }
    }

    private static bool IsTileWithinWarp(int tileX, int tileY, WarpEntryEditorViewModel warp)
    {
        var minX = Math.Min(warp.X1, warp.X2);
        var maxX = Math.Max(warp.X1, warp.X2);
        var minY = Math.Min(warp.Y1, warp.Y2);
        var maxY = Math.Max(warp.Y1, warp.Y2);

        return tileX >= minX && tileX <= maxX && tileY >= minY && tileY <= maxY;
    }
    public void UpdateMapInteraction(double viewportX, double viewportY)
    {
        if (!IsMapEditingEnabled)
        {
            return;
        }

        if (_isMapRightSelecting || _session is null || SelectedRoom is null)
        {
            return;
        }

        if (!TryGetMapTileFromViewport(viewportX, viewportY, out var tileX, out var tileY))
        {
            return;
        }

        SetMapHover(tileX, tileY);

        var result = _workflow.UpdateMapInteraction(BuildMapEditContext(), tileX, tileY, MapWidthTiles, MapHeightTiles);
        ApplyActionResult(result);
    }

    public bool BeginMapRightSelection(double viewportX, double viewportY)
    {
        if (_session is null || SelectedRoom is null || SelectedPaletteMode != MapPaletteMode.Tilemap)
        {
            return false;
        }

        if (!TryGetMapTileFromViewport(viewportX, viewportY, out var tileX, out var tileY))
        {
            return false;
        }

        _isMapRightSelecting = true;
        _mapRightSelectionAnchorTileX = tileX;
        _mapRightSelectionAnchorTileY = tileY;
        _mapRightSelectionCurrentTileX = tileX;
        _mapRightSelectionCurrentTileY = tileY;

        SetMapHover(tileX, tileY);
        RaisePropertyChanged(nameof(MapHoverSelectionVisible));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
        return true;
    }

    public void UpdateMapRightSelection(double viewportX, double viewportY, bool isRightButtonPressed)
    {
        if (!_isMapRightSelecting)
        {
            return;
        }

        if (!isRightButtonPressed)
        {
            return;
        }

        if (!TryGetMapTileFromViewport(viewportX, viewportY, out var tileX, out var tileY))
        {
            return;
        }

        var changed = _mapRightSelectionCurrentTileX != tileX || _mapRightSelectionCurrentTileY != tileY;
        _mapRightSelectionCurrentTileX = tileX;
        _mapRightSelectionCurrentTileY = tileY;

        SetMapHover(tileX, tileY);

        if (changed)
        {
            RaisePropertyChanged(nameof(MapHoverSelectionRect));
        }
    }

    public void EndMapRightSelection(double viewportX, double viewportY)
    {
        if (!_isMapRightSelecting)
        {
            return;
        }

        if (TryGetMapTileFromViewport(viewportX, viewportY, out var tileX, out var tileY))
        {
            _mapRightSelectionCurrentTileX = tileX;
            _mapRightSelectionCurrentTileY = tileY;
            SetMapHover(tileX, tileY);
        }

        if (_session is not null && SelectedRoom is not null && SelectedPaletteMode == MapPaletteMode.Tilemap)
        {
            var sample = _workflow.SampleMapGraphicPattern(
                SelectedRoom.Index,
                SelectedPaintLayer,
                _mapRightSelectionAnchorTileX,
                _mapRightSelectionAnchorTileY,
                _mapRightSelectionCurrentTileX,
                _mapRightSelectionCurrentTileY);

            if (sample.Success && sample.Width > 0 && sample.Height > 0 && sample.TileIds.Length >= (sample.Width * sample.Height))
            {
                ApplyMapPickedPattern(sample);
            }

            if (!string.IsNullOrWhiteSpace(sample.StatusMessage))
            {
                StatusMessage = sample.StatusMessage;
            }
        }

        _isMapRightSelecting = false;
        RaisePropertyChanged(nameof(MapHoverSelectionVisible));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }

    public void UpdateMapHover(double viewportX, double viewportY)
    {
        if (!TryGetMapTileFromViewport(viewportX, viewportY, out var tileX, out var tileY))
        {
            ClearMapHover();
            return;
        }

        SetMapHover(tileX, tileY);
    }

    public void ClearMapHover()
    {
        var hadHover = _mapHoverTileX.HasValue || _mapHoverTileY.HasValue || _mapHoverTileId.HasValue;
        if (!hadHover)
        {
            return;
        }

        _mapHoverTileX = null;
        _mapHoverTileY = null;
        _mapHoverTileId = null;
        RaisePropertyChanged(nameof(MapHoverInfoText));
        RaisePropertyChanged(nameof(MapHoverSelectionVisible));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }

    public void EndMapInteraction()
    {
        if (!IsMapEditingEnabled)
        {
            return;
        }

        if (_isMapRightSelecting)
        {
            return;
        }

        var result = _workflow.EndMapInteraction();
        if (!string.IsNullOrWhiteSpace(result.StatusMessage))
        {
            StatusMessage = result.StatusMessage;
        }

        ApplyActionResult(result);
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }

    public void OnViewportResized(double width, double height)
    {
        var newViewportSize = new Vector2(
            (float)Math.Max(0, width),
            (float)Math.Max(0, height));

        if (_mapViewport.ViewportSizePx.X <= 0 || _mapViewport.ViewportSizePx.Y <= 0)
        {
            _mapViewport.ViewportSizePx = newViewportSize;
            MapViewportMath.RecomputeExtentsAndPadding(_mapViewport);
            MapViewportMath.CenterCanvas(_mapViewport);
        }
        else
        {
            MapViewportMath.ResizePreserveCenter(_mapViewport, newViewportSize);
        }

        SyncViewportToScrollOffset();
        RaiseViewportMetricsChanged();
    }

    public void SetScrollFromUi(double offsetX, double offsetY)
    {
        var requested = new Vector2(
            (float)Math.Max(0, offsetX),
            (float)Math.Max(0, offsetY));

        _mapViewport.ScrollPx = MapViewportMath.ClampScroll(_mapViewport, requested);
        SyncViewportToScrollOffset();
    }


    public bool ConsumePendingScrollFeedbackSuppression()
    {
        if (_pendingScrollFeedbackSuppressions <= 0)
        {
            return false;
        }

        _pendingScrollFeedbackSuppressions--;
        return true;
    }
    public Vector GetClampedScroll() => MapScrollOffset;

    public void ZoomFromWheel(double anchorX, double anchorY, double deltaY)
    {
        if (deltaY == 0)
        {
            return;
        }

        var nextStep = deltaY > 0
            ? MapZoomStepIndex + 1
            : MapZoomStepIndex - 1;

        var anchor = new Vector2((float)anchorX, (float)anchorY);
        ApplyZoomStep(nextStep, anchor);
    }

    public void ZoomFromSliderCenter()
    {
        ApplyZoomStep(_mapZoomStepIndex, anchorInViewport: null, forceApply: true);
    }

    public void ZoomMapByWheelDelta(double deltaY)
    {
        var centerAnchor = new Vector2(
            _mapViewport.ViewportSizePx.X * 0.5f,
            _mapViewport.ViewportSizePx.Y * 0.5f);
        ZoomFromWheel(centerAnchor.X, centerAnchor.Y, deltaY);
    }

    private bool ApplyZoomStep(int stepIndex, Vector2? anchorInViewport, bool forceApply = false)
    {
        var clamped = Math.Clamp(stepIndex, 0, ZoomSteps.Length - 1);
        var nextZoom = ZoomSteps[clamped];

        var zoomChanged = Math.Abs(_mapZoom - nextZoom) > double.Epsilon;
        var indexChanged = _mapZoomStepIndex != clamped;
        if (!forceApply && !zoomChanged && !indexChanged)
        {
            return false;
        }

        _mapZoomStepIndex = clamped;
        _mapZoom = nextZoom;

        var anchor = anchorInViewport ?? new Vector2(
            _mapViewport.ViewportSizePx.X * 0.5f,
            _mapViewport.ViewportSizePx.Y * 0.5f);

        MapViewportMath.ZoomAroundScreenPoint(_mapViewport, (float)_mapZoom, anchor);
        SyncViewportToScrollOffset();

        RaisePropertyChanged(nameof(MapZoomStepIndex));
        RaisePropertyChanged(nameof(MapZoom));
        RaisePropertyChanged(nameof(MapZoomText));
        RaisePropertyChanged(nameof(ShowSolidityHexOverlay));
        RaiseViewportMetricsChanged();
        RaiseDebugSpawnProperties();
        return true;
    }

    private void InitializeViewportState()
    {
        _mapViewport.ViewportPosPx = Vector2.Zero;
        _mapViewport.ViewportSizePx = Vector2.Zero;
        _mapViewport.CanvasSizeUnits = Vector2.Zero;
        _mapViewport.Zoom = (float)_mapZoom;
        _mapViewport.PixelRatio = Vector2.One;
        MapViewportMath.RecomputeExtentsAndPadding(_mapViewport);
        SyncViewportToScrollOffset();
        RaiseViewportMetricsChanged();
    }

    private void ConfigureViewportCanvas(bool centerCanvas)
    {
        _mapViewport.Zoom = (float)_mapZoom;
        _mapViewport.PixelRatio = Vector2.One;
        _mapViewport.CanvasSizeUnits = new Vector2(
            (float)Math.Max(0, MapBasePixelWidth),
            (float)Math.Max(0, MapBasePixelHeight));

        MapViewportMath.RecomputeExtentsAndPadding(_mapViewport);
        if (centerCanvas)
        {
            MapViewportMath.CenterCanvas(_mapViewport);
        }

        SyncViewportToScrollOffset();
        RaiseViewportMetricsChanged();
    }

    private void SyncViewportToScrollOffset()
    {
        var clamped = MapViewportMath.ClampScroll(_mapViewport, _mapViewport.ScrollPx);
        _mapViewport.ScrollPx = clamped;

        var vector = new Vector(clamped.X, clamped.Y);
        if (_mapScrollOffset != vector)
        {
            _mapScrollOffset = vector;
            RaisePropertyChanged(nameof(MapScrollOffset));
        }
    }

    private void RaiseViewportMetricsChanged()
    {
        RaisePropertyChanged(nameof(MapBasePixelWidth));
        RaisePropertyChanged(nameof(MapBasePixelHeight));
        RaisePropertyChanged(nameof(MapProjectedWidth));
        RaisePropertyChanged(nameof(MapProjectedHeight));
        RaisePropertyChanged(nameof(MapPaddingLeft));
        RaisePropertyChanged(nameof(MapPaddingTop));
        RaisePropertyChanged(nameof(MapVirtualWidth));
        RaisePropertyChanged(nameof(MapVirtualHeight));
        RaisePropertyChanged(nameof(MapDisplayWidth));
        RaisePropertyChanged(nameof(MapDisplayHeight));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }

    private static double SnapZoom(double value)
    {
        var closest = ZoomSteps[0];
        var bestDelta = Math.Abs(value - closest);
        for (var i = 1; i < ZoomSteps.Length; i++)
        {
            var delta = Math.Abs(value - ZoomSteps[i]);
            if (delta < bestDelta)
            {
                closest = ZoomSteps[i];
                bestDelta = delta;
            }
        }

        return closest;
    }

    private bool TryGetMapTileFromViewport(double viewportX, double viewportY, out int tileX, out int tileY)
    {
        tileX = 0;
        tileY = 0;

        if (!TryGetMapWorldFromViewport(viewportX, viewportY, allowOutsideMap: false, out var world))
        {
            return false;
        }

        tileX = (int)MathF.Floor(world.X / 16.0f);
        tileY = (int)MathF.Floor(world.Y / 16.0f);
        return tileX >= 0 && tileY >= 0 && tileX < MapWidthTiles && tileY < MapHeightTiles;
    }

    private bool TryGetMapWorldFromViewport(
        double viewportX,
        double viewportY,
        bool allowOutsideMap,
        out Vector2 world)
    {
        world = Vector2.Zero;
        if (MapWidthTiles <= 0 ||
            MapHeightTiles <= 0 ||
            _mapViewport.CanvasSizeUnits.X <= 0 ||
            _mapViewport.CanvasSizeUnits.Y <= 0)
        {
            return false;
        }

        world = MapViewportMath.ScreenToWorld(
            _mapViewport,
            new Vector2((float)viewportX, (float)viewportY));
        if (!float.IsFinite(world.X) || !float.IsFinite(world.Y))
        {
            return false;
        }

        return allowOutsideMap ||
               (world.X >= 0 &&
                world.Y >= 0 &&
                world.X < _mapViewport.CanvasSizeUnits.X &&
                world.Y < _mapViewport.CanvasSizeUnits.Y);
    }

    public void BeginTilesetSelection(double pixelX, double pixelY, double controlWidth, double controlHeight)
    {
        if (!TryResolveUnifiedTilesetTile(pixelX, pixelY, controlWidth, controlHeight, out var tileX, out var tileY, out var tileId))
        {
            return;
        }

        _isTilesetSelectionDragging = true;
        _tilesetSelectionAnchorTileX = tileX;
        _tilesetSelectionAnchorTileY = tileY;
        _tilesetSelectionCurrentTileX = tileX;
        _tilesetSelectionCurrentTileY = tileY;
        _hoverTileId = tileId;
        _hoverTilesetId = tileY < 16 ? 1 : 2;

        RaisePropertyChanged(nameof(HoverTileText));
        UpdateSelectionDerivedState();
    }

    public void UpdateTilesetSelection(double pixelX, double pixelY, double controlWidth, double controlHeight, bool isLeftButtonPressed)
    {
        if (!TryResolveUnifiedTilesetTile(pixelX, pixelY, controlWidth, controlHeight, out var tileX, out var tileY, out var tileId))
        {
            if (!isLeftButtonPressed)
            {
                ClearTilesetHover();
            }

            return;
        }

        _hoverTileId = tileId;
        _hoverTilesetId = tileY < 16 ? 1 : 2;
        RaisePropertyChanged(nameof(HoverTileText));

        if (!isLeftButtonPressed && !_isTilesetSelectionDragging)
        {
            return;
        }

        if (_tilesetSelectionCurrentTileX == tileX && _tilesetSelectionCurrentTileY == tileY)
        {
            return;
        }

        _tilesetSelectionCurrentTileX = tileX;
        _tilesetSelectionCurrentTileY = tileY;
        UpdateSelectionDerivedState();
    }

    public void EndTilesetSelection(double pixelX, double pixelY, double controlWidth, double controlHeight)
    {
        _isTilesetSelectionDragging = false;
        if (!TryResolveUnifiedTilesetTile(pixelX, pixelY, controlWidth, controlHeight, out var tileX, out var tileY, out var tileId))
        {
            return;
        }

        _hoverTileId = tileId;
        _hoverTilesetId = tileY < 16 ? 1 : 2;
        RaisePropertyChanged(nameof(HoverTileText));

        if (_tilesetSelectionCurrentTileX == tileX && _tilesetSelectionCurrentTileY == tileY)
        {
            return;
        }

        _tilesetSelectionCurrentTileX = tileX;
        _tilesetSelectionCurrentTileY = tileY;
        UpdateSelectionDerivedState();
    }

    public void ClearTilesetHover()
    {
        if (!_hoverTileId.HasValue && !_hoverTilesetId.HasValue)
        {
            return;
        }

        _hoverTileId = null;
        _hoverTilesetId = null;
        RaisePropertyChanged(nameof(HoverTileText));
    }

    private bool TryResolveUnifiedTilesetTile(double pixelX, double pixelY, double controlWidth, double controlHeight, out int tileX, out int tileY, out int tileId)
    {
        tileX = 0;
        tileY = 0;
        tileId = 0;

        if (controlWidth <= 0 || controlHeight <= 0)
        {
            return false;
        }

        var normalizedX = (pixelX / controlWidth) * 512.0;
        var normalizedY = (pixelY / controlHeight) * 512.0;
        if (normalizedX < 0 || normalizedY < 0 || normalizedX >= 512.0 || normalizedY >= 512.0)
        {
            return false;
        }

        tileX = Math.Clamp((int)(normalizedX / 16.0), 0, 31);
        tileY = Math.Clamp((int)(normalizedY / 16.0), 0, 31);
        tileId = (tileY * 32) + tileX;
        return true;
    }
    private void RoomNameViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RoomNameEntryEditorViewModel.Text))
        {
            RefreshRoomDisplayNames();
        }
    }

    private void RefreshRoomDisplayNames()
    {
        if (RoomNames.Count == 0 || Rooms.Count == 0)
        {
            return;
        }

        foreach (var room in Rooms)
        {
            var idx = room.RoomNameIndex;
            var resolved = idx >= 0 && idx < RoomNames.Count
                ? RoomNames[idx].Text
                : string.Empty;
            room.UpdateResolvedRoomName(resolved);
        }

        if (!string.IsNullOrWhiteSpace(RoomSearchText))
        {
            ApplyRoomFilter();
        }

        RaisePropertyChanged(nameof(MapHoverInfoText));
    }

    private void ApplyRoomFilter()
    {
        var currentSelectedIndex = SelectedRoom?.Index;
        var query = RoomSearchText.Trim();
        FilteredRooms.Clear();

        IEnumerable<RoomRecordEditorViewModel> source = Rooms;
        if (!string.IsNullOrWhiteSpace(query))
        {
            source = source.Where(room =>
                room.DisplayLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                room.Index.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                room.Index.ToString("X3").Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var room in source)
        {
            FilteredRooms.Add(room);
        }

        if (FilteredRooms.Count == 0)
        {
            SelectedRoom = null;
            return;
        }

        SelectedRoom = currentSelectedIndex.HasValue
            ? FilteredRooms.FirstOrDefault(r => r.Index == currentSelectedIndex.Value) ?? FilteredRooms[0]
            : FilteredRooms[0];
    }

    private void LoadRoomScopedData()
    {
        CurrentWarps.Clear();
        if (_session is null || SelectedRoom is null)
        {
            _solidityOverlayValues = [];
            _solidityOverlayWidthTiles = 0;
            _solidityOverlayHeightTiles = 0;

            RaisePropertyChanged(nameof(SolidityOverlayValues));
            RaisePropertyChanged(nameof(SolidityOverlayWidthTiles));
            RaisePropertyChanged(nameof(SolidityOverlayHeightTiles));
            RaisePropertyChanged(nameof(ShowSolidityHexOverlay));
            RefreshLayerPointerPanel(rebuildUsageIndex: false);
            return;
        }

        var snapshot = _workflow.SelectRoom(SelectedRoom.Index);
        foreach (var warp in snapshot.Warps)
        {
            CurrentWarps.Add(new WarpEntryEditorViewModel(warp, RegisterMutation));
        }

        if (snapshot.SolidityMap is not null && snapshot.SolidityMap.Values.Length > 0)
        {
            _solidityOverlayValues = (byte[])snapshot.SolidityMap.Values.Clone();
            _solidityOverlayWidthTiles = snapshot.SolidityMap.Width;
            _solidityOverlayHeightTiles = snapshot.SolidityMap.Height;
        }
        else
        {
            _solidityOverlayValues = [];
            _solidityOverlayWidthTiles = 0;
            _solidityOverlayHeightTiles = 0;
        }

        RaisePropertyChanged(nameof(SolidityOverlayValues));
        RaisePropertyChanged(nameof(SolidityOverlayWidthTiles));
        RaisePropertyChanged(nameof(SolidityOverlayHeightTiles));
        RaisePropertyChanged(nameof(ShowSolidityHexOverlay));

        SelectedWarp = CurrentWarps.FirstOrDefault();
        RefreshLayerPointerPanel(rebuildUsageIndex: false);
        ClearMapHover();
    }

    private RoomMapEditContext BuildMapEditContext()
    {
        return new RoomMapEditContext
        {
            RoomIndex = SelectedRoom?.Index ?? -1,
            ToolMode = SelectedMapTool,
            SelectedPaintLayer = SelectedPaintLayer,
            SelectedGraphicTileIndex = SelectedGraphicTileIndex,
            SelectedGraphicPatternWidth = _selectedPatternWidth,
            SelectedGraphicPatternHeight = _selectedPatternHeight,
            SelectedGraphicPatternTileIds = (int[])_selectedGraphicPatternTileIds.Clone(),
            SelectedSolidityPaintValue = 0,
            SelectedWarpIndex = SelectedWarp?.Index
        };
    }

    private void ApplyActionResult(RoomEditorActionResult result, bool preserveViewportScroll = true)
    {
        if (result.RefreshRoomNames)
        {
            RefreshRoomDisplayNames();
        }

        if (result.RefreshScopedData)
        {
            LoadRoomScopedData();
        }

        if (result.RefreshRender)
        {
            RefreshRenderArtifacts(invalidateCache: true, preserveViewportScroll: preserveViewportScroll);
        }

        var shouldRebuildLayerPointerUsage = result.RefreshScopedData || result.RefreshRender;
        RefreshLayerPointerPanel(rebuildUsageIndex: shouldRebuildLayerPointerUsage);

        RefreshMapHoverTileInfo(forceNotify: true);
        RaiseCommandStates();
    }

    private void RefreshRenderArtifacts(bool invalidateCache, bool preserveViewportScroll = false)
    {
        var preservedScroll = preserveViewportScroll ? MapScrollOffset : default;

        if (_session is null || SelectedRoom is null)
        {
            TileViewerImage = null;
            MapEditorImage = null;
            Tileset1Image = null;
            Tileset2Image = null;

            MapWidthTiles = 0;
            MapHeightTiles = 0;
            ConfigureViewportCanvas(centerCanvas: true);
            _mapBackgroundImage = null;
            RaisePropertyChanged(nameof(MapBackgroundImage));

            _hoverTileId = null;
            _hoverTilesetId = null;
            _mapHoverTileId = null;
            _isMapRightSelecting = false;
            RaisePropertyChanged(nameof(HoverTileText));
            RaisePropertyChanged(nameof(MapHoverInfoText));
            ClearMapHover();
            return;
        }

        var frame = _workflow.RenderRoom(
            SelectedRoom.Index,
            new RoomRenderOptions
            {
                ShowLayer1 = ShowLayer1,
                ShowLayer2 = ShowLayer2,
                ShowLayer3 = ShowLayer3,
                ShowWarps = ShowWarpsOverlay,
                ShowSolidity = ShowTileModsOverlay,
                FocusedChannel = GetFocusedLayerChannel(),
                UnfocusedVisibleAlpha = 128,
                TileViewerSlot = TileViewerSlot
            },
            invalidateCache);

        TileViewerImage = ToBitmap(frame.TileViewer);
        MapEditorImage = ToBitmap(frame.MapEditorComposite);
        Tileset1Image = ToBitmap(frame.MapEditorTileset1);
        Tileset2Image = ToBitmap(frame.MapEditorTileset2);

        var previousMapWidthTiles = MapWidthTiles;
        var previousMapHeightTiles = MapHeightTiles;
        MapWidthTiles = frame.MapWidthTiles;
        MapHeightTiles = frame.MapHeightTiles;
        var mapSizeChanged = previousMapWidthTiles != MapWidthTiles || previousMapHeightTiles != MapHeightTiles;

        var shouldCenter = mapSizeChanged && !preserveViewportScroll;
        ConfigureViewportCanvas(centerCanvas: shouldCenter);

        if (preserveViewportScroll && !mapSizeChanged)
        {
            _pendingScrollFeedbackSuppressions = Math.Max(_pendingScrollFeedbackSuppressions, 2);
            SetScrollFromUi(preservedScroll.X, preservedScroll.Y);
        }

        if (MapWidthTiles > 0 && MapHeightTiles > 0)
        {
            _mapBackgroundImage = CreateCheckerboardBackground(MapWidthTiles * 16, MapHeightTiles * 16, 16, 0);
        }
        else
        {
            _mapBackgroundImage = null;
        }

        RaisePropertyChanged(nameof(MapBackgroundImage));
        ValidateMapHoverBounds();
        RefreshMapHoverTileInfo(forceNotify: true);
    }

    private void SetMapHover(int tileX, int tileY)
    {
        tileX = Math.Clamp(tileX, 0, Math.Max(0, MapWidthTiles - 1));
        tileY = Math.Clamp(tileY, 0, Math.Max(0, MapHeightTiles - 1));

        var changed = _mapHoverTileX != tileX || _mapHoverTileY != tileY;
        _mapHoverTileX = tileX;
        _mapHoverTileY = tileY;

        RefreshMapHoverTileInfo(forceNotify: changed);
        RaiseDebugSpawnProperties();

        if (!changed)
        {
            return;
        }

        RaisePropertyChanged(nameof(MapHoverSelectionVisible));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }

    private void ValidateMapHoverBounds()
    {
        if (!_mapHoverTileX.HasValue || !_mapHoverTileY.HasValue)
        {
            return;
        }

        if (MapWidthTiles <= 0 || MapHeightTiles <= 0)
        {
            ClearMapHover();
            return;
        }

        if (_mapHoverTileX.Value < 0 || _mapHoverTileY.Value < 0 || _mapHoverTileX.Value >= MapWidthTiles || _mapHoverTileY.Value >= MapHeightTiles)
        {
            ClearMapHover();
        }
    }

    private void UpdateSelectionDerivedState()
    {
        var minX = Math.Min(_tilesetSelectionAnchorTileX, _tilesetSelectionCurrentTileX);
        var maxX = Math.Max(_tilesetSelectionAnchorTileX, _tilesetSelectionCurrentTileX);
        var minY = Math.Min(_tilesetSelectionAnchorTileY, _tilesetSelectionCurrentTileY);
        var maxY = Math.Max(_tilesetSelectionAnchorTileY, _tilesetSelectionCurrentTileY);

        _selectedPatternWidth = (maxX - minX) + 1;
        _selectedPatternHeight = (maxY - minY) + 1;

        var pattern = new int[_selectedPatternWidth * _selectedPatternHeight];
        var index = 0;
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                pattern[index++] = (y * 32) + x;
            }
        }

        _selectedGraphicPatternTileIds = pattern;

        var topLeftTile = (minY * 32) + minX;
        if (_selectedGraphicTileIndex != topLeftTile)
        {
            _selectedGraphicTileIndex = topLeftTile;
            RaisePropertyChanged(nameof(SelectedGraphicTileIndex));
        }

        RaisePropertyChanged(nameof(SelectedPatternWidth));
        RaisePropertyChanged(nameof(SelectedPatternHeight));
        RaisePropertyChanged(nameof(TilesetSelectionRect));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }
    private void ApplyMapPickedPattern(MapPatternSampleResult sample)
    {
        var width = Math.Max(1, sample.Width);
        var height = Math.Max(1, sample.Height);
        var length = width * height;
        if (sample.TileIds.Length < length)
        {
            return;
        }

        var pattern = new int[length];
        for (var i = 0; i < length; i++)
        {
            pattern[i] = Math.Clamp(sample.TileIds[i], 0, 1023);
        }

        _selectedPatternWidth = width;
        _selectedPatternHeight = height;
        _selectedGraphicPatternTileIds = pattern;

        if (_selectedGraphicTileIndex != pattern[0])
        {
            _selectedGraphicTileIndex = pattern[0];
            RaisePropertyChanged(nameof(SelectedGraphicTileIndex));
        }

        if (width == 1 && height == 1)
        {
            SyncTilesetSelectionToSingleTile(pattern[0]);
            return;
        }

        RaisePropertyChanged(nameof(SelectedPatternWidth));
        RaisePropertyChanged(nameof(SelectedPatternHeight));
        RaisePropertyChanged(nameof(MapHoverSelectionRect));
    }

    private void SyncTilesetSelectionToSingleTile(int tileId)
    {
        var clamped = Math.Clamp(tileId, 0, 1023);
        _tilesetSelectionAnchorTileX = clamped % 32;
        _tilesetSelectionAnchorTileY = clamped / 32;
        _tilesetSelectionCurrentTileX = _tilesetSelectionAnchorTileX;
        _tilesetSelectionCurrentTileY = _tilesetSelectionAnchorTileY;
        _isTilesetSelectionDragging = false;
        UpdateSelectionDerivedState();
    }

    private void RefreshMapHoverTileInfo(bool forceNotify = false)
    {
        int? nextTileId = null;

        if (_session is not null &&
            SelectedRoom is not null &&
            _mapHoverTileX.HasValue &&
            _mapHoverTileY.HasValue)
        {
            var sample = _workflow.SampleMapGraphicPattern(
                SelectedRoom.Index,
                SelectedPaintLayer,
                _mapHoverTileX.Value,
                _mapHoverTileY.Value,
                _mapHoverTileX.Value,
                _mapHoverTileY.Value);

            if (sample.Success && sample.TileIds.Length > 0)
            {
                nextTileId = Math.Clamp(sample.TileIds[0], 0, 1023);
            }
        }

        var changed = _mapHoverTileId != nextTileId;
        _mapHoverTileId = nextTileId;

        if (changed || forceNotify)
        {
            RaisePropertyChanged(nameof(MapHoverInfoText));
        }
    }
    private static WriteableBitmap? CreateCheckerboardBackground(int width, int height, int tileSize, int rowOffsetTiles)
    {
        WriteableBitmap bitmap;
        try
        {
            bitmap = new WriteableBitmap(
                new PixelSize(width, height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Unpremul);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        var c0b = (byte)0xDC;
        var c0g = (byte)0xDC;
        var c0r = (byte)0xDC;
        var c1b = (byte)0xFF;
        var c1g = (byte)0xFF;
        var c1r = (byte)0xFF;

        using var fb = bitmap.Lock();
        var stride = fb.RowBytes;
        var row = new byte[stride];

        for (var y = 0; y < height; y++)
        {
            var tileRow = ((y / tileSize) + rowOffsetTiles) & 1;
            for (var x = 0; x < width; x++)
            {
                var tileCol = (x / tileSize) & 1;
                var useC0 = (tileRow ^ tileCol) == 0;
                var i = x * 4;
                row[i + 0] = useC0 ? c0b : c1b;
                row[i + 1] = useC0 ? c0g : c1g;
                row[i + 2] = useC0 ? c0r : c1r;
                row[i + 3] = 255;
            }

            Marshal.Copy(row, 0, IntPtr.Add(fb.Address, y * stride), stride);
        }

        return bitmap;
    }

    private static WriteableBitmap? ToBitmap(RenderedImage image)
    {
        if (image.Width <= 0 || image.Height <= 0 || image.PixelsBgra32.Length == 0)
        {
            return null;
        }

        var bitmap = new WriteableBitmap(
            new PixelSize(image.Width, image.Height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Unpremul);

        using var fb = bitmap.Lock();
        var expectedStride = image.Width * 4;
        if (fb.RowBytes == expectedStride)
        {
            Marshal.Copy(image.PixelsBgra32, 0, fb.Address, Math.Min(image.PixelsBgra32.Length, fb.RowBytes * image.Height));
            return bitmap;
        }

        for (var y = 0; y < image.Height; y++)
        {
            var srcOffset = y * expectedStride;
            var dstOffset = IntPtr.Add(fb.Address, y * fb.RowBytes);
            Marshal.Copy(image.PixelsBgra32, srcOffset, dstOffset, expectedStride);
        }

        return bitmap;
    }
    private void RaiseCommandStates()
    {
        SaveCommand.RaiseCanExecuteChanged();
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();

        RaisePropertyChanged(nameof(IsDirty));
        RaisePropertyChanged(nameof(DirtyStateText));
        RaisePropertyChanged(nameof(CanUndo));
        RaisePropertyChanged(nameof(CanRedo));
        RaisePropertyChanged(nameof(CanSave));
        RaisePropertyChanged(nameof(CanCopySelectedMap));
        RaisePropertyChanged(nameof(CanLaunchMgba));
        RaisePropertyChanged(nameof(HasOpenSession));
        RaisePropertyChanged(nameof(HasOpenProject));
        RaisePropertyChanged(nameof(IsSavedState));
    }

    private MgbaLaunchResult SetLaunchStatus(MgbaLaunchOutcome outcome, string statusMessage)
    {
        var result = new MgbaLaunchResult
        {
            Outcome = outcome,
            StatusMessage = statusMessage
        };

        StatusMessage = result.StatusMessage;
        return result;
    }

    private MgbaGdbCommandResult SetGdbStatus(bool success, string statusMessage, string lastReply = "")
    {
        var result = new MgbaGdbCommandResult
        {
            Success = success,
            StatusMessage = statusMessage,
            LastReply = lastReply
        };

        StatusMessage = result.StatusMessage;
        return result;
    }

    private MapClipboardExportResult SetMapClipboardStatus(bool success, string statusMessage, string payload = "")
    {
        var result = new MapClipboardExportResult
        {
            Success = success,
            StatusMessage = statusMessage,
            Payload = payload
        };

        if (!success)
        {
            StatusMessage = result.StatusMessage;
        }

        return result;
    }

}

















