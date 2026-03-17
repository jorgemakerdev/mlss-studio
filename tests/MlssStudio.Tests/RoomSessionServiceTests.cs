using System.Security.Cryptography;
using System.Text;
using MlssStudio.App.ViewModels;
using MlssStudio.Core.Codecs;
using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Rendering;
using MlssStudio.Core.Repositories;
using MlssStudio.Core.Profiles;
using MlssStudio.Core.Services;
using MlssStudio.Core.Undo;
using MlssStudio.Core.Workflows;
using MlssStudio.Core.ReverseEngineering;

namespace MlssStudio.Tests;

public sealed class RoomSessionServiceTests
{
    [Fact]
    public void OpenAndCompose_NoChanges_ProducesByteIdenticalRom()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            var composed = service.ComposeRomBytes(session);
            var original = File.ReadAllBytes(romPath);

            Assert.True(composed.AsSpan().SequenceEqual(original));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RoomRecordMutation_ChangesExpectedOffset()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            session.State.Rooms[0].SongIndex = 0x77;
            var composed = service.ComposeRomBytes(session);
            var original = File.ReadAllBytes(romPath);

            var diffOffsets = FindDiffOffsets(original, composed);
            var expectedOffset = 0x003A78D4 + 20;

            Assert.Contains(expectedOffset, diffOffsets);
            Assert.Equal((byte)0x77, composed[expectedOffset]);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WarpMutation_UpdatesWarpData()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);
            var room0Warps = session.State.RoomWarps[0];

            room0Warps[0].DestinationRoom = 0x44;

            var composed = service.ComposeRomBytes(session);
            var warpData1Offset = 0x003B2004;

            Assert.Equal((byte)0x44, composed[warpData1Offset + 3]);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void LayerPaintMutation_ChangesLayerBlobBytes()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);
            var layer = session.State.LayerMaps[(short)0];

            layer.SetCell(0, 0, 2);

            var composed = service.ComposeRomBytes(session);
            var expectedOffset = 0x00754D74 + 0x40 + 3;
            Assert.Equal((byte)0x02, composed[expectedOffset]);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RoomNameDecoding_UsesTwoHopPointerAndControlCodes()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            var first = session.State.RoomNames[0].Text;
            var second = session.State.RoomNames[1].Text;

            Assert.Equal("Room Zero", first);
            Assert.Equal("R[01=AA]\\[\\{\\\\{02}", second);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RoomNameDecoding_RejectsFileOffsetsThatAreNotProfilePointers()
    {
        var romPath = CreateTempRom();
        try
        {
            var bytes = File.ReadAllBytes(romPath);
            WriteInt32(bytes, 0x003C03E8, 0x200);
            WriteInt32(bytes, 0x200, 0x210);
            WriteInt32(bytes, 0x210, 0x220);
            WriteString(bytes, 0x220, "Invalid low pointer");
            File.WriteAllBytes(romPath, bytes);

            var session = CreateService().Open(romPath);

            Assert.Equal(string.Empty, session.State.RoomNames[0].Text);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void NamesAndMapLocations_ArePopulated()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            Assert.Contains(session.State.RoomNames, n => !string.IsNullOrWhiteSpace(n.Text));
            Assert.Contains(session.State.MapLocations, l => l.X == 7 && l.Y == 9 && l.RoomNameIndex == 1);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RenderService_ProducesDeterministicMapAndTileOutputs()
    {
        var romPath = CreateTempRom();
        try
        {
            var sessionService = CreateService();
            var session = sessionService.Open(romPath);
            var render = new RoomRenderService(new MlssRoomCodec());
            var accessor = new RomAccessor(session.Document.CloneOriginalBytes());

            var frame = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions());

            Assert.Equal(512, frame.TileViewer.Width);
            Assert.Equal(256, frame.TileViewer.Height);
            Assert.Equal(240, frame.MapEditorComposite.Width);
            Assert.Equal(160, frame.MapEditorComposite.Height);

            var repeatFrame = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions());
            Assert.True(frame.MapEditorComposite.PixelsBgra32.AsSpan().SequenceEqual(repeatFrame.MapEditorComposite.PixelsBgra32));

            var hash = Convert.ToHexString(SHA256.HashData(frame.MapEditorComposite.PixelsBgra32));
            Assert.False(string.IsNullOrWhiteSpace(hash));

            var warpPixelOffset = ((2 * 16) * frame.MapEditorComposite.Width + (1 * 16)) * 4;
            Assert.True(frame.MapEditorComposite.PixelsBgra32[warpPixelOffset] > 0);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RenderService_UsesPaletteGroupMapping_ForTileColors()
    {
        var romPath = CreateTempRom();
        try
        {
            var bytes = File.ReadAllBytes(romPath);

            // Room palette index is a group index; group 1 -> palette data index 2.
            bytes[0x003A78D4 + 5] = 1;
            bytes[0x003AAD68 + 1] = 2;

            // Palette group 1 color0 = blue, palette data index 2 color0 = red.
            WriteInt16(bytes, 0x008C88C8 + (1 * 480), unchecked((short)0x7C00));
            WriteInt16(bytes, 0x008C88C8 + (2 * 480), unchecked((short)0x001F));
            File.WriteAllBytes(romPath, bytes);

            var sessionService = CreateService();
            var session = sessionService.Open(romPath);
            var render = new RoomRenderService(new MlssRoomCodec());
            var accessor = new RomAccessor(session.Document.CloneOriginalBytes());

            var frame = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions());

            var pixels = frame.TileViewer.PixelsBgra32;
            Assert.True(pixels.Length >= 4);

            var blue = pixels[0];
            var red = pixels[2];
            Assert.True(red >= 240, $"Expected red channel from mapped palette, got {red}.");
            Assert.True(blue <= 20, $"Expected low blue channel from mapped palette, got {blue}.");
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void UndoManager_CoalescesAndCapsHistory()
    {
        var undo = new UndoManager(capacity: 3);
        var value = 0;

        void PushSet(int next, string? key = null)
        {
            var before = value;
            value = next;
            undo.Push(new DelegateUndoAction(
                undo: () => value = before,
                redo: () => value = next), key);
        }

        PushSet(1, "drag");
        PushSet(2, "drag");
        Assert.True(undo.CanUndo);

        undo.Undo();
        Assert.Equal(0, value);

        PushSet(3);
        PushSet(4);
        PushSet(5);
        PushSet(6);

        var countUndo = 0;
        while (undo.CanUndo)
        {
            undo.Undo();
            countUndo++;
        }

        Assert.Equal(3, countUndo);
    }
    [Fact]
    public void WorkflowService_MapGraphicPaint_UndoRedo_Works()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];
            var original = layer.GetCell(0, 0);

            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.VisualTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 7,
                SelectedSolidityPaintValue = 0
            };

            workflow.BeginMapInteraction(context, 0, 0, 15, 10);
            workflow.EndMapInteraction();

            Assert.Equal((ushort)7, layer.GetCell(0, 0));

            workflow.Undo();
            Assert.Equal(original, layer.GetCell(0, 0));

            workflow.Redo();
            Assert.Equal((ushort)7, layer.GetCell(0, 0));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WorkflowService_MapInteractionActive_BlocksUndoRedoUntilGestureEnds()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            workflow.Open(romPath);

            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.VisualTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 7,
                SelectedSolidityPaintValue = 0
            };

            Assert.False(workflow.IsMapInteractionActive);

            var begin = workflow.BeginMapInteraction(context, 0, 0, 15, 10);
            Assert.True(begin.RefreshRender);
            Assert.True(workflow.IsMapInteractionActive);

            var blockedUndo = workflow.Undo();
            Assert.Equal("Finish the current map edit before undoing.", blockedUndo.StatusMessage);
            Assert.True(workflow.IsMapInteractionActive);

            var blockedRedo = workflow.Redo();
            Assert.Equal("Finish the current map edit before redoing.", blockedRedo.StatusMessage);
            Assert.True(workflow.IsMapInteractionActive);

            workflow.EndMapInteraction();
            Assert.False(workflow.IsMapInteractionActive);
            Assert.True(workflow.CanUndo);

            var undo = workflow.Undo();
            Assert.Equal("Undo applied.", undo.StatusMessage);
        }
        finally
        {
            File.Delete(romPath);
        }
    }
    [Fact]
    public void WorkflowService_MapGraphicPatternPaint_StampsFullSelectionPerStep()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];
            var before00 = layer.GetCell(0, 0);
            var before10 = layer.GetCell(1, 0);
            var before01 = layer.GetCell(0, 1);
            var before11 = layer.GetCell(1, 1);

            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.VisualTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 10,
                SelectedGraphicPatternWidth = 2,
                SelectedGraphicPatternHeight = 2,
                SelectedGraphicPatternTileIds = [10, 11, 12, 13],
                SelectedSolidityPaintValue = 0
            };

            workflow.BeginMapInteraction(context, 0, 0, 15, 10);
            workflow.EndMapInteraction();

            Assert.Equal((ushort)10, layer.GetCell(0, 0));
            Assert.Equal((ushort)11, layer.GetCell(1, 0));
            Assert.Equal((ushort)12, layer.GetCell(0, 1));
            Assert.Equal((ushort)13, layer.GetCell(1, 1));

            workflow.Undo();
            Assert.Equal(before00, layer.GetCell(0, 0));
            Assert.Equal(before10, layer.GetCell(1, 0));
            Assert.Equal(before01, layer.GetCell(0, 1));
            Assert.Equal(before11, layer.GetCell(1, 1));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WorkflowService_MapGraphicPatternPaint_RepeatsFromGestureAnchor()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];

            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.VisualTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 10,
                SelectedGraphicPatternWidth = 2,
                SelectedGraphicPatternHeight = 2,
                SelectedGraphicPatternTileIds = [10, 11, 12, 13],
                SelectedSolidityPaintValue = 0
            };

            workflow.BeginMapInteraction(context, 4, 3, 15, 10);
            workflow.UpdateMapInteraction(context, 5, 3, 15, 10);
            workflow.UpdateMapInteraction(context, 6, 3, 15, 10);
            workflow.EndMapInteraction();

            Assert.Equal((ushort)10, layer.GetCell(4, 3));
            Assert.Equal((ushort)11, layer.GetCell(5, 3));
            Assert.Equal((ushort)10, layer.GetCell(6, 3));
            Assert.Equal((ushort)11, layer.GetCell(7, 3));
            Assert.Equal((ushort)12, layer.GetCell(4, 4));
            Assert.Equal((ushort)13, layer.GetCell(5, 4));
            Assert.Equal((ushort)12, layer.GetCell(6, 4));
            Assert.Equal((ushort)13, layer.GetCell(7, 4));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WorkflowService_MapGraphicPatternPaint_ClipsAtMapEdges()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];
            var before139 = layer.GetCell(13, 9);

            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.VisualTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 10,
                SelectedGraphicPatternWidth = 2,
                SelectedGraphicPatternHeight = 2,
                SelectedGraphicPatternTileIds = [10, 11, 12, 13],
                SelectedSolidityPaintValue = 0
            };

            workflow.BeginMapInteraction(context, 14, 9, 15, 10);
            workflow.EndMapInteraction();

            Assert.Equal((ushort)10, layer.GetCell(14, 9));
            Assert.Equal(before139, layer.GetCell(13, 9));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WorkflowService_SampleMapGraphicPattern_NormalizesAndClipsSelection()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];
            layer.SetCell(1, 1, 100);
            layer.SetCell(2, 1, 101);
            layer.SetCell(1, 2, 102);
            layer.SetCell(2, 2, 103);

            var normalized = workflow.SampleMapGraphicPattern(0, 1, 2, 2, 1, 1);
            Assert.True(normalized.Success);
            Assert.Equal(1, normalized.SourceMinX);
            Assert.Equal(1, normalized.SourceMinY);
            Assert.Equal(2, normalized.SourceMaxX);
            Assert.Equal(2, normalized.SourceMaxY);
            Assert.Equal(2, normalized.Width);
            Assert.Equal(2, normalized.Height);
            Assert.Equal(new[] { 100, 101, 102, 103 }, normalized.TileIds);

            var clipped = workflow.SampleMapGraphicPattern(0, 1, -5, -3, 0, 0);
            Assert.True(clipped.Success);
            Assert.Equal(0, clipped.SourceMinX);
            Assert.Equal(0, clipped.SourceMinY);
            Assert.Equal(0, clipped.SourceMaxX);
            Assert.Equal(0, clipped.SourceMaxY);
            Assert.Equal(1, clipped.Width);
            Assert.Equal(1, clipped.Height);
            Assert.Equal(layer.GetCell(0, 0), clipped.TileIds[0]);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

        [Fact]
    public void WorkflowService_SampleMapGraphicPattern_RespectsRequestedPaintLayer()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer1 = session.State.LayerMaps[(short)0];
            layer1.SetCell(0, 0, 11);

            var sampleLayer1 = workflow.SampleMapGraphicPattern(0, 1, 0, 0, 0, 0);
            var sampleLayer2 = workflow.SampleMapGraphicPattern(0, 2, 0, 0, 0, 0);

            Assert.True(sampleLayer1.Success);
            Assert.Equal(11, sampleLayer1.TileIds[0]);

            Assert.False(sampleLayer2.Success);
            Assert.Contains("unavailable", sampleLayer2.StatusMessage, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WorkflowService_FillMapSingleTile_UsesCoreMutationPath()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];
            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.VisualTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 9,
                SelectedSolidityPaintValue = 0
            };

            var result = workflow.FillMapSingleTile(context);

            Assert.True(result.RefreshRender);
            Assert.All(layer.CellIndices, cell => Assert.Equal((ushort)9, cell));

            workflow.Undo();
            Assert.NotEqual((ushort)9, layer.GetCell(0, 0));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RenderService_FocusedChannel_DimsOtherVisibleChannels()
    {
        var romPath = CreateTempRom();
        try
        {
            var sessionService = CreateService();
            var session = sessionService.Open(romPath);
            var render = new RoomRenderService(new MlssRoomCodec());
            var accessor = new RomAccessor(session.Document.CloneOriginalBytes());

            var noFocus = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions());
            var focusedLayer1 = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions
            {
                FocusedChannel = RoomRenderChannel.Layer1,
                UnfocusedVisibleAlpha = 128
            });

            Assert.False(noFocus.MapEditorComposite.PixelsBgra32.AsSpan().SequenceEqual(focusedLayer1.MapEditorComposite.PixelsBgra32));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RenderService_ObjectChannel_IsNoOpWhenOtherChannelsHidden()
    {
        var romPath = CreateTempRom();
        try
        {
            var sessionService = CreateService();
            var session = sessionService.Open(romPath);
            var render = new RoomRenderService(new MlssRoomCodec());
            var accessor = new RomAccessor(session.Document.CloneOriginalBytes());

            var frame = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions
            {
                ShowLayer1 = false,
                ShowLayer2 = false,
                ShowLayer3 = false,
                ShowSolidity = false,
                ShowWarps = false,
                FocusedChannel = RoomRenderChannel.Object,
                UnfocusedVisibleAlpha = 128
            });

            Assert.All(frame.MapEditorComposite.PixelsBgra32, px => Assert.Equal((byte)0, px));
        }
        finally
        {
            File.Delete(romPath);
        }
    }
    [Fact]
    public void MainWindowXaml_ContainsMapEditorFirstTabs_AndUpdatedFooterContracts()
    {
        var root = FindRepoRoot();
        var xamlPath = Path.Combine(root, "src", "MlssStudio.App", "MainWindow.axaml");
        Assert.True(File.Exists(xamlPath), "MainWindow.axaml not found.");

        var xaml = File.ReadAllText(xamlPath);

        Assert.Contains("Title=\"{Binding WindowTitle}\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Title=\"MLSS Studio - Room Properties\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<Grid Margin=\"10,10,10,10\" RowDefinitions=\"Auto,*\">", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"tabRegionSurface\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"mainTabItem\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"Map\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Tileset\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"View Map Data...\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Click=\"ViewMapDataMenuItem_Click\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Click=\"LaunchMgbaButton_Click\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"mGBA Playtest\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("mGBA Playtest (Experimental)", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"Debug spawn\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Set M at hover\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Set L at hover\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding MarioDebugPositionText}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding LuigiDebugPositionText}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("PointerPressed=\"MarioDebugMarker_PointerPressed\"", xaml, StringComparison.Ordinal);
        Assert.Contains("PointerPressed=\"LuigiDebugMarker_PointerPressed\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Header=\"Room Properties\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Header=\"Names\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Header=\"Map Locations\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"{Binding LoadDiagnostics}\"", xaml, StringComparison.Ordinal);

        Assert.Contains("<Menu Grid.Column=\"0\" Classes=\"topMenu\">", xaml, StringComparison.Ordinal);
        Assert.Contains("<MenuItem Header=\"File\" Classes=\"topMenuRoot\">", xaml, StringComparison.Ordinal);
        Assert.Contains("<MenuItem Header=\"Edit\" Classes=\"topMenuRoot\">", xaml, StringComparison.Ordinal);
        Assert.Contains("<MenuItem Header=\"Help\" Classes=\"topMenuRoot\">", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"Open Project...\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"New Project...\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Name=\"RecentProjectsMenuItem\" Header=\"Recent Projects\"", xaml, StringComparison.Ordinal);
        Assert.Contains("InputGesture=\"Ctrl+O\"", xaml, StringComparison.Ordinal);
        Assert.Contains("InputGesture=\"Ctrl+W\"", xaml, StringComparison.Ordinal);
        Assert.Contains("KeyDown=\"Window_KeyDown\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding StatusMessage}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding DirtyStateText}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Name=\"UnifiedTilesetCanvas\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<Border Grid.Row=\"0\" Padding=\"0\">", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"tileInfoSurface\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding HoverTileText}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"workspaceHeaderSurface\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding WorkspaceTitle}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding WorkspaceSubtitle}\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"{Binding WorkspaceRoomText}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"mapStatusShell\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<Slider Width=\"128\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"Zoom\"", xaml, StringComparison.Ordinal);

        Assert.Contains("ToolTip.ShowDelay=\"150\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"layerPointerWarningStroke\"", xaml, StringComparison.Ordinal);

        Assert.Contains("ItemsSource=\"{Binding LayerPanelItems}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<UniformGrid Columns=\"3\" Rows=\"2\" />", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"layerPointerPill\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"{Binding SelectedRoomLayerReferences}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void RoomRecordEditorViewModel_DisplayLabel_UsesDecimalIndexPadding()
    {
        var room = new RoomRecordEditorViewModel(
            new RoomRecord { Index = 7 },
            (_, _, _) => { });

        room.UpdateResolvedRoomName("Room Seven");

        Assert.Equal("007 - Room Seven", room.DisplayLabel);
    }

    [Fact]
    public void AppXaml_LoadsStudioThemeDictionary()
    {
        var root = FindRepoRoot();
        var appXamlPath = Path.Combine(root, "src", "MlssStudio.App", "App.axaml");
        var stylePath = Path.Combine(root, "src", "MlssStudio.App", "Styles", "StudioTheme.axaml");
        Assert.True(File.Exists(appXamlPath), "App.axaml not found.");
        Assert.True(File.Exists(stylePath), "StudioTheme.axaml not found.");

        var appXaml = File.ReadAllText(appXamlPath);
        Assert.Contains("StyleInclude Source=\"avares://MlssStudio.App/Styles/StudioTheme.axaml\"", appXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void StudioTheme_UsesNeutralGraphiteAndRestrainedAccentTokens()
    {
        var root = FindRepoRoot();
        var stylePath = Path.Combine(root, "src", "MlssStudio.App", "Styles", "StudioTheme.axaml");
        Assert.True(File.Exists(stylePath), "StudioTheme.axaml not found.");

        var theme = File.ReadAllText(stylePath);

        Assert.Contains("<Color x:Key=\"BgCanvas\">#18181B</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"BgSurface1\">#1E1E26</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"BgSurface2\">#272733</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"BgSurface3\">#30303A</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"MapWorkspace\">#17171E</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"BorderSubtle\">#3B3E4E</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"BorderStrong\">#585D74</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"TextPrimary\">#EEF0F8</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"TextSecondary\">#B3B4C4</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"TextMuted\">#858696</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"Accent\">#3B82F6</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"AccentHover\">#5B96F8</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Color x:Key=\"AccentPressed\">#1D4DD4</Color>", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Border.pageSurface\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Border.workspaceShell\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Border.mapStatusShell\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Border.layerPointerPill\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Background\" Value=\"{DynamicResource ControlSurfaceBrush}\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Slider.zoomSlider /template/ Thumb\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Width\" Value=\"12\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Height\" Value=\"4\" />", theme, StringComparison.Ordinal);
        Assert.Contains("ScrollViewer.mapViewportScroll /template/ ScrollBar /template/ Thumb, ListBox.roomList /template/ ScrollViewer /template/ ScrollBar /template/ Thumb, TextBox.studioModalData /template/ ScrollViewer /template/ ScrollBar /template/ Thumb", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Path.layerPointerWarningStroke, Line.layerPointerWarningStroke\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Border.toolPaletteSurface\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Background\" Value=\"{DynamicResource SidebarSurfaceBrush}\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Button.toolPaletteItem\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Background\" Value=\"{DynamicResource ControlSurfaceBrush}\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"BorderBrush\" Value=\"{DynamicResource BorderSubtleBrush}\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Image.toolPaletteImage\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Width\" Value=\"16\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Height\" Value=\"16\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"TabControl.mainTabs TabItem\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"Padding\" Value=\"16,0\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"FontSize\" Value=\"13\" />", theme, StringComparison.Ordinal);
        Assert.Contains("<Style Selector=\"Button.toolPaletteItem.selected\">", theme, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"BorderBrush\" Value=\"{DynamicResource AccentBrush}\" />", theme, StringComparison.Ordinal);
        Assert.DoesNotContain("toolPaletteSectionDivider", theme, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowXaml_AppliesRestrainedAccentToHeaderActions()
    {
        var root = FindRepoRoot();
        var xamlPath = Path.Combine(root, "src", "MlssStudio.App", "MainWindow.axaml");
        Assert.True(File.Exists(xamlPath), "MainWindow.axaml not found.");

        var xaml = File.ReadAllText(xamlPath);
        Assert.Contains("Classes=\"topMenu\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"topMenuRoot\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"topMenuItem\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Open ROM\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Save Changes\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Undo (Ctrl+Z)\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"Redo (Ctrl+Y)\"", xaml, StringComparison.Ordinal);
    }


    [Fact]
    public void RealWorkspaceRomFixture_IfPresent_LoadsSuccessfully()
    {
        var romPath = TryFindWorkspaceGbaRom();
        if (string.IsNullOrWhiteSpace(romPath))
        {
            return;
        }

        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            Assert.Equal("MLSS_US_A88E", session.Profile.Id);
            Assert.NotEmpty(session.State.Rooms);
            Assert.NotEmpty(session.State.RoomNames);
            Assert.NotEmpty(session.State.MapLocations);
        }
        catch (IOException)
        {
            // Skip when a local emulator/editor keeps the fixture file locked.
            return;
        }
    }

    [Fact]
    public void RenderService_SplitsTilesetOutputs_ForOpaqueAndAlphaContexts()
    {
        var romPath = CreateTempRom();
        try
        {
            var bytes = File.ReadAllBytes(romPath);

            bytes[0x003A78D4 + 5] = 1;
            bytes[0x003AAD68 + 1] = 2;
            WriteInt16(bytes, 0x008C88C8 + (2 * 480), unchecked((short)0x001F));
            File.WriteAllBytes(romPath, bytes);

            var sessionService = CreateService();
            var session = sessionService.Open(romPath);
            var render = new RoomRenderService(new MlssRoomCodec());
            var accessor = new RomAccessor(session.Document.CloneOriginalBytes());

            var frame = render.RenderRoom(accessor, session.Profile, session.State, 0, new RoomRenderOptions());

            Assert.Equal(512, frame.MapEditorTileset1.Width);
            Assert.Equal(256, frame.MapEditorTileset1.Height);
            Assert.Equal(512, frame.MapEditorTileset2.Width);
            Assert.Equal(256, frame.MapEditorTileset2.Height);

            var tileViewer = frame.TileViewer.PixelsBgra32;
            Assert.True(tileViewer.Length >= 4);
            Assert.Equal(255, tileViewer[3]);

            var mapEditorTileset1 = frame.MapEditorTileset1.PixelsBgra32;
            Assert.True(mapEditorTileset1.Length >= 4);
            Assert.Equal(0, mapEditorTileset1[3]);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RoomRecordIndices_PersistSolidityAndTileModsSeparately()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            session.State.Rooms[0].SolidityIndex = 0x12;
            session.State.Rooms[0].TileModsIndex = 0x34;

            var composed = service.ComposeRomBytes(session);
            Assert.Equal((byte)0x12, composed[0x003A78D4 + 6]);
            Assert.Equal((byte)0x34, composed[0x003A78D4 + 10]);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void LayerReferences_PersistSolidityMapIndexAtOffsetPlus6()
    {
        var romPath = CreateTempRom();
        try
        {
            var service = CreateService();
            var session = service.Open(romPath);

            session.State.LayerReferences[0].SolidityMapIndex = 7;
            var composed = service.ComposeRomBytes(session);

            Assert.Equal((short)7, BitConverter.ToInt16(composed, 0x003AAE08 + 6));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void RoomSolidityService_ResolveMetadataLookup_UsesSolidityPointerTable()
    {
        var romPath = CreateTempRom();
        try
        {
            var bytes = File.ReadAllBytes(romPath);

            var solidityIndex = (byte)3;
            var solidityValue = 0x2A;
            WriteInt32(bytes, 0x003AAA40 + (solidityIndex * 4), 0x083AAE00);
            WriteInt32(bytes, 0x003AAE00 + (solidityValue * 4), unchecked((int)0xDEADBEEF));
            File.WriteAllBytes(romPath, bytes);

            var accessor = new RomAccessor(File.ReadAllBytes(romPath));
            var service = new RoomSolidityService();

            var result = service.ResolveSolidityMetadataLookup(accessor, MlssUsA88EProfile.Instance, solidityIndex, solidityValue);

            Assert.True(result.Success);
            Assert.Equal(0x083AAA40 + (solidityIndex * 4), result.SolidityValuePointerAddress);
            Assert.Equal(0x083AAE00 + (solidityValue * 4), result.ResolvedMetadataAddress);
            Assert.Equal(unchecked((int)0xDEADBEEF), result.ResolvedMetadataValue);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void TileModMetadataService_LoadsEntries_SeparatelyFromSolidityMaps()
    {
        var romPath = CreateTempRom();
        try
        {
            var bytes = File.ReadAllBytes(romPath);
            var index = (byte)0x11;
            var entryOffset = 0x003B7108 + (index * 8);

            WriteInt16(bytes, entryOffset + 0, 0x1357);
            WriteInt16(bytes, entryOffset + 2, 0x2468);
            WriteInt16(bytes, entryOffset + 4, 0x0042);
            WriteInt16(bytes, entryOffset + 6, 0x00A5);
            File.WriteAllBytes(romPath, bytes);

            var accessor = new RomAccessor(File.ReadAllBytes(romPath));
            var service = new TileModMetadataService();

            var metadata = service.LoadTileModMetadataByIndex(accessor, MlssUsA88EProfile.Instance, new[] { index });

            Assert.True(metadata.TryGetValue(index, out var entry));
            Assert.NotNull(entry);
            Assert.Equal((short)0x1357, entry!.HeaderValue);
            Assert.Equal((short)0x2468, entry.Unknown2);
            Assert.Equal((short)0x0042, entry.TileSetIndex);
            Assert.Equal((short)0x00A5, entry.Unknown6);
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void WorkflowService_SolidityPaint_MutatesSolidityMap_AndNotLayerCells()
    {
        var romPath = CreateTempRom();
        try
        {
            var workflow = CreateWorkflow();
            var opened = workflow.Open(romPath);
            var session = opened.Session;

            var layer = session.State.LayerMaps[(short)0];
            var layerBefore = layer.GetCell(0, 0);
            var solidityMap = session.State.RoomSolidityMaps[0];
            var solidityBefore = solidityMap.Get(0, 0);

            var context = new RoomMapEditContext
            {
                RoomIndex = 0,
                ToolMode = RoomMapEditToolMode.SolidityTiles,
                SelectedPaintLayer = 1,
                SelectedGraphicTileIndex = 0,
                SelectedSolidityPaintValue = 0x66
            };

            workflow.BeginMapInteraction(context, 0, 0, 15, 10);
            workflow.EndMapInteraction();

            Assert.Equal((byte)0x66, solidityMap.Get(0, 0));
            Assert.Equal(layerBefore, layer.GetCell(0, 0));

            workflow.Undo();
            Assert.Equal(solidityBefore, solidityMap.Get(0, 0));
        }
        finally
        {
            File.Delete(romPath);
        }
    }

    [Fact]
    public void SolidityReferenceCatalog_MatchesA88EProfileAddresses()
    {
        Assert.Equal(0x003AAE08, SolidityReferenceCatalog.LayerReferenceTableOffset);
        Assert.Equal(0x008E08E0, SolidityReferenceCatalog.SolidityMapPointerTableOffset);
        Assert.Equal(0x003AAA40, SolidityReferenceCatalog.SolidityMetadataPointerTableOffset);
        Assert.Equal(0x003B7108, SolidityReferenceCatalog.TileModMetadataTableOffset);

        Assert.Equal(SolidityReferenceCatalog.LayerReferenceTableOffset, MlssUsA88EProfile.Instance.LayerReferenceTableOffset);
        Assert.Equal(SolidityReferenceCatalog.SolidityMapPointerTableOffset, MlssUsA88EProfile.Instance.SolidityMapPointerTableOffset);
        Assert.Equal(SolidityReferenceCatalog.SolidityMetadataPointerTableOffset, MlssUsA88EProfile.Instance.SolidityMetadataPointerTableOffset);
        Assert.Equal(SolidityReferenceCatalog.TileModMetadataTableOffset, MlssUsA88EProfile.Instance.TileModMetadataTableOffset);

        var methods = SolidityReferenceCatalog.OriginalRoomPropertiesFunctions.Select(m => m.MethodName).ToArray();
        Assert.Contains("MapLayer_Click", methods);
        Assert.Contains("PictureBox7_Paint", methods);
        Assert.Contains("NumericUpDown30_ValueChanged", methods);
        Assert.Contains("loadtmods", methods);
    }
    private static IRoomEditorWorkflowService CreateWorkflow()
    {
        return new RoomEditorWorkflowService(
            CreateService(),
            new RoomRenderService(new MlssRoomCodec()));
    }

    private static RoomSessionService CreateService()
    {
        return new RoomSessionService(new RoomRepository(), new WarpRepository(), new RoomMapService(), new RoomSolidityService(), new TileModMetadataService());
    }

    private static string? TryFindWorkspaceGbaRom()
    {
        var configured = Environment.GetEnvironmentVariable("MLSS_TEST_ROM");
        return !string.IsNullOrWhiteSpace(configured) && File.Exists(configured) ? configured : null;
    }
    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "MlssStudio.sln")))
            {
                return current;
            }

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }

    private static string CreateTempRom()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mlss-studio-test-{Guid.NewGuid():N}.gba");
        var bytes = new byte[0x00980000];

        // Header signature used by profile detection.
        var signature = "MARIO&LUIGIUA88E"u8;
        signature.CopyTo(bytes.AsSpan(0xA0));

        // Room records baseline (room 0 only).
        var roomBase = 0x003A78D4;
        bytes[roomBase + 0] = 0; // room name index
        bytes[roomBase + 1] = 0; // map location index
        bytes[roomBase + 3] = 0; // collision type index
        bytes[roomBase + 4] = 0; // tileset group index
        bytes[roomBase + 5] = 0; // palette index
        bytes[roomBase + 10] = 0; // tile mods index
        bytes[roomBase + 20] = 0x10;

        // Name pointers (two-hop chain).
        WriteInt32(bytes, 0x003C03E8 + 0, 0x083C1000);
        WriteInt32(bytes, 0x003C03E8 + 4, 0x083C1010);

        WriteInt32(bytes, 0x003C1000, 0x083C1100);
        WriteInt32(bytes, 0x003C1100, 0x083C1200);
        WriteString(bytes, 0x003C1200, "Room Zero");

        WriteInt32(bytes, 0x003C1010, 0x083C1110);
        WriteInt32(bytes, 0x003C1110, 0x083C1210);
        WriteNameSequence(bytes, 0x003C1210, [0x52, 0xFF, 0x01, 0xAA, 0x5B, 0x7B, 0x5C, 0x02, 0x00]);

        // Map location.
        bytes[0x003BADD4] = 7;
        bytes[0x003BADD5] = 9;
        WriteInt16(bytes, 0x003BADD6, 1);

        // Layer references for room 0.
        WriteInt16(bytes, 0x003AAE08 + 0, 0);
        WriteInt16(bytes, 0x003AAE08 + 2, -1);
        WriteInt16(bytes, 0x003AAE08 + 4, -1);
        WriteInt16(bytes, 0x003AAE08 + 6, 0);

        // Tileset group table entries are int16 pairs (tileset1, tileset2).
        WriteInt16(bytes, 0x003AAC4C + 0, 0);
        WriteInt16(bytes, 0x003AAC4C + 2, 1);

        // Layer pointer table + layer blob (1x1 screen => 15x10 tiles).
        WriteInt32(bytes, 0x00754D74 + 0, 0x40);
        var layerOffset = 0x00754D74 + 0x40;
        bytes[layerOffset + 0] = 1;
        bytes[layerOffset + 1] = 1;
        bytes[layerOffset + 2] = 0;
        bytes[layerOffset + 3] = 1;

        // Warp pointer room 0.
        WriteInt32(bytes, 0x003AF418 + 0, 0x083B2000);
        bytes[0x003B2000] = 1; // x1
        bytes[0x003B2001] = 2; // y1
        bytes[0x003B2002] = 3; // x2
        bytes[0x003B2003] = 4; // y2
        WriteInt32(bytes, 0x003B2004, 0x01000000); // data1
        WriteInt32(bytes, 0x003B2008, 1 << 17);    // terminator

        // Tile mod pointer table + block.
        WriteInt32(bytes, 0x008E08E0 + 0, 0x40);
        WriteInt32(bytes, 0x008E08E0 + 4, 0x840);
        bytes[0x008E08E0 + 0x40] = 12;

        // Tile-mod metadata table: index 0 uses extra tileset 0.
        WriteInt16(bytes, 0x003B7108 + 4, 0);

        // Collision type table entry 0 => compressed image indices 0,1,2.
        bytes[0x003AAA6C + 0] = 0;
        bytes[0x003AAA6C + 1] = 1;
        bytes[0x003AAA6C + 2] = 2;

        // Compressed image pointer table and minimal streams.
        WriteInt32(bytes, 0x006527F4 + (0 * 4), 0x100);
        WriteInt32(bytes, 0x006527F4 + (1 * 4), 0x110);
        WriteInt32(bytes, 0x006527F4 + (2 * 4), 0x120);
        WriteNameSequence(bytes, 0x006527F4 + 0x100, [0x00, 0x7F, 0xFF]);
        WriteNameSequence(bytes, 0x006527F4 + 0x110, [0x00, 0x7F, 0xFF]);
        WriteNameSequence(bytes, 0x006527F4 + 0x120, [0x00, 0x7F, 0xFF]);

        // Tileset pointer table + two tilesets (all entries use tile 0 palette 0).
        WriteInt32(bytes, 0x006FFC20 + (0 * 4), 0x100);
        WriteInt32(bytes, 0x006FFC20 + (1 * 4), 0x1100);
        for (var i = 0; i < 2048; i++)
        {
            WriteInt16(bytes, 0x006FFC20 + 0x100 + (i * 2), 0x0000);
            WriteInt16(bytes, 0x006FFC20 + 0x1100 + (i * 2), 0x0000);
        }

        // Extra tile pointer table + tile-mod tileset entries.
        WriteInt32(bytes, 0x009744D0 + 0, 0x80);
        for (var i = 0; i < 1024; i++)
        {
            WriteInt16(bytes, 0x009744D0 + 0x80 + (i * 2), 0x0000);
        }

        // Palette data bank 0.
        for (var i = 0; i < 256; i++)
        {
            var color = (ushort)((i & 0x1F) | ((i & 0x1F) << 5) | ((i & 0x1F) << 10));
            WriteInt16(bytes, 0x008C88C8 + (i * 2), unchecked((short)color));
        }

        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static List<int> FindDiffOffsets(byte[] left, byte[] right)
    {
        var result = new List<int>();
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
            {
                result.Add(i);
            }
        }

        return result;
    }

    private static void WriteString(byte[] bytes, int offset, string value)
    {
        var chars = Encoding.ASCII.GetBytes(value);
        chars.CopyTo(bytes, offset);
        bytes[offset + chars.Length] = 0;
    }

    private static void WriteNameSequence(byte[] bytes, int offset, IReadOnlyList<byte> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            bytes[offset + i] = values[i];
        }
    }

    private static void WriteInt16(byte[] bytes, int offset, short value)
    {
        bytes[offset + 0] = (byte)(value & 0xFF);
        bytes[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    private static void WriteInt32(byte[] bytes, int offset, int value)
    {
        bytes[offset + 0] = (byte)(value & 0xFF);
        bytes[offset + 1] = (byte)((value >> 8) & 0xFF);
        bytes[offset + 2] = (byte)((value >> 16) & 0xFF);
        bytes[offset + 3] = (byte)((value >> 24) & 0xFF);
    }
    [Fact]
    public void MainWindowXaml_ContainsMidColumnToolPalette_AndRemovesLegacyMapControls()
    {
        var root = FindRepoRoot();
        var xamlPath = Path.Combine(root, "src", "MlssStudio.App", "MainWindow.axaml");
        Assert.True(File.Exists(xamlPath), "MainWindow.axaml not found.");

        var xaml = File.ReadAllText(xamlPath);

        Assert.Contains("ColumnDefinitions=\"Auto,Auto,*\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<Grid Margin=\"10,10,10,10\" RowDefinitions=\"Auto,*\">", xaml, StringComparison.Ordinal);
        Assert.Contains("ColumnDefinitions=\"Auto,Auto,*\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"sidebarShell\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"toolPaletteSurface\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"workspaceShell\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"workspaceHeaderSurface\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"mapStatusShell\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Preview\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Tilemap\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Collision overlay (read-only)\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Warps\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolTip.Tip=\"Objects\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Layer 1\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Layer 2\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Layer 3\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ToolTip.Tip=\"Pencil\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolTip.Tip=\"Eraser\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolTip.Tip=\"Flood Fill\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/preview.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/tilemap.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/solidmap.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/warp.png\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Source=\"avares://MlssStudio.App/Assets/Icons/object.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/layer-bottom.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/layer-middle.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/layer-top.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"avares://MlssStudio.App/Assets/Icons/pencil.png\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Source=\"avares://MlssStudio.App/Assets/Icons/eraser.png\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Source=\"avares://MlssStudio.App/Assets/Icons/flood-fill.png\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Click=\"ViewMapDataMenuItem_Click\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Classes=\"toolPaletteImage\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<Border Classes=\"toolPaletteSharedLine\" IsVisible=\"{Binding IsPaintingSectionVisible}\" />", xaml, StringComparison.Ordinal);
        Assert.Contains("<Border Classes=\"toolPaletteSharedLine\" IsVisible=\"{Binding IsLayerSectionVisible}\" />", xaml, StringComparison.Ordinal);

        Assert.DoesNotContain("Mode:", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Layer:", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Solidity Value", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Fill Map (Single Tile)", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F5A5;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F9E9;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F9F1;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F300;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F465;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F4DA;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F58C;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1F9FC;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x1FAA3;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("toolPaletteSectionDivider", xaml, StringComparison.Ordinal);
    }

}








