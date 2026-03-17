using System.Reflection;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MlssStudio.App.Services;
using MlssStudio.App.ViewModels;
using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;
using MlssStudio.Core.Projects;
using MlssStudio.Core.Rendering;
using MlssStudio.Core.Workflows;

namespace MlssStudio.Tests;

public sealed class MgbaIntegrationTests
{
    [Fact]
    public void JsonEditorSettingsStore_RoundTripsMgbaPaths()
    {
        var settingsDirectory = CreateTempDirectory();
        try
        {
            var store = new JsonEditorSettingsStore(settingsDirectory);
            store.Save(new EditorAppSettings
            {
                MgbaExecutablePath = @"C:\Tools\mGBA\mGBA.exe",
                MgbaSaveStatePath = @"C:\Tools\mGBA\room-start.ss1",
                RecentProjectPaths = [@"C:\Projects\One\project.mlssproj", @"C:\Projects\Two\project.mlssproj"]
            });

            var loaded = store.Load();

            Assert.Equal(@"C:\Tools\mGBA\mGBA.exe", loaded.MgbaExecutablePath);
            Assert.Equal(@"C:\Tools\mGBA\room-start.ss1", loaded.MgbaSaveStatePath);
            Assert.Equal(
                [@"C:\Projects\One\project.mlssproj", @"C:\Projects\Two\project.mlssproj"],
                loaded.RecentProjectPaths);
        }
        finally
        {
            Directory.Delete(settingsDirectory, recursive: true);
        }
    }

    [Fact]
    public void RecentProjectHistory_DeduplicatesPromotesAndCapsEntries()
    {
        var paths = Enumerable.Range(0, 12)
            .Select(index => Path.GetFullPath(Path.Combine("projects", $"project-{index}", "project.mlssproj")))
            .ToList();

        var normalized = RecentProjectHistory.Normalize(paths);
        Assert.Equal(RecentProjectHistory.MaximumEntries, normalized.Count);
        Assert.Equal(paths[0], normalized[0]);
        Assert.Equal(paths[9], normalized[^1]);

        var promoted = RecentProjectHistory.Add(normalized, paths[5].ToUpperInvariant());
        Assert.Equal(paths[5], promoted[0], ignoreCase: true);
        Assert.Equal(RecentProjectHistory.MaximumEntries, promoted.Count);
        Assert.Equal(1, promoted.Count(path => string.Equals(path, paths[5], StringComparison.OrdinalIgnoreCase)));

        var removed = RecentProjectHistory.Remove(promoted, paths[5]);
        Assert.DoesNotContain(removed, path => string.Equals(path, paths[5], StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void JsonEditorSettingsStore_MissingFile_ReturnsDefaults()
    {
        var settingsDirectory = CreateTempDirectory();
        try
        {
            var store = new JsonEditorSettingsStore(settingsDirectory);

            var loaded = store.Load();

            Assert.Null(loaded.MgbaExecutablePath);
            Assert.Null(loaded.MgbaSaveStatePath);
        }
        finally
        {
            Directory.Delete(settingsDirectory, recursive: true);
        }
    }

    [Fact]
    public void MgbaLaunchService_LaunchesTrackedProcessWithoutWritingCommandFile()
    {
        var tempDirectory = CreateTempDirectory();
        try
        {
            var mgbaPath = CreateFakeLauncher(tempDirectory, "fake-mgba.cmd");
            var saveStatePath = CreateTempSaveStateStub(tempDirectory, "launch.ss1");
            var romPath = Path.Combine(tempDirectory, "test-rom.gba");
            File.WriteAllBytes(romPath, [0x00]);

            var service = new MgbaLaunchService();

            var first = service.LaunchOrActivate(new MgbaLaunchRequest
            {
                MgbaPath = mgbaPath,
                SaveStatePath = saveStatePath,
                RomPath = romPath,
                RoomIndex = 18
            });

            Assert.Equal(MgbaLaunchOutcome.Launched, first.Outcome);
            Assert.False(File.Exists(Path.Combine(tempDirectory, "mgba-cmd.txt")));

            var second = service.LaunchOrActivate(new MgbaLaunchRequest
            {
                MgbaPath = mgbaPath,
                SaveStatePath = saveStatePath,
                RomPath = romPath,
                RoomIndex = 19
            });

            Assert.Equal(MgbaLaunchOutcome.ActivatedExisting, second.Outcome);

            Thread.Sleep(4500);

            var third = service.LaunchOrActivate(new MgbaLaunchRequest
            {
                MgbaPath = mgbaPath,
                SaveStatePath = saveStatePath,
                RomPath = romPath,
                RoomIndex = 20
            });

            Assert.Equal(MgbaLaunchOutcome.Launched, third.Outcome);
            Assert.False(File.Exists(Path.Combine(tempDirectory, "mgba-cmd.txt")));
            Thread.Sleep(4500);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void MainWindowViewModel_BeginLaunchMgba_BlocksWithoutSession()
    {
        var workflow = new FakeWorkflow();
        var settingsStore = new InMemorySettingsStore();
        var launcher = new FakeMgbaLaunchService();
        var gdb = new FakeMgbaGdbClient();
        var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

        var result = vm.BeginLaunchMgba();

        Assert.Equal(MgbaLaunchOutcome.BlockedNoSession, result.Outcome);
        Assert.Equal("Load a ROM before launching mGBA.", vm.StatusMessage);
    }

    [Fact]
    public void MainWindowViewModel_BeginLaunchMgba_BlocksDirtySession()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow { IsDirtyValue = true };
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 7);

            var result = vm.BeginLaunchMgba();

            Assert.Equal(MgbaLaunchOutcome.BlockedDirtySession, result.Outcome);
            Assert.Equal("Save changes before launching mGBA.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_BeginLaunchMgba_RequestsExecutablePathWhenUnset()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 9);

            var result = vm.BeginLaunchMgba();

            Assert.Equal(MgbaLaunchOutcome.NeedsExecutablePath, result.Outcome);
            Assert.Equal("Select mGBA.exe to launch the emulator.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_BeginLaunchMgba_RequestsSaveStatePathWhenUnset()
    {
        var tempDirectory = CreateTempDirectory();
        var tempRomPath = Path.Combine(tempDirectory, "test-rom.gba");
        File.WriteAllBytes(tempRomPath, [0x00]);

        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            settingsStore.Save(new EditorAppSettings
            {
                MgbaExecutablePath = CreateFakeLauncher(tempDirectory, "mgba.cmd")
            });

            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 9);

            var result = vm.BeginLaunchMgba();

            Assert.Equal(MgbaLaunchOutcome.NeedsSaveStatePath, result.Outcome);
            Assert.Equal("Select an mGBA save state before launching the emulator.", vm.StatusMessage);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void MainWindowViewModel_SetMgbaExecutablePathAndLaunch_SavesPathAndLaunches()
    {
        var tempDirectory = CreateTempDirectory();
        var tempRomPath = Path.Combine(tempDirectory, "test-rom.gba");
        var saveStatePath = CreateTempSaveStateStub(tempDirectory, "saved.ss1");
        File.WriteAllBytes(tempRomPath, [0x00]);

        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            settingsStore.Save(new EditorAppSettings
            {
                MgbaSaveStatePath = saveStatePath
            });

            var launcher = new FakeMgbaLaunchService
            {
                Result = new MgbaLaunchResult
                {
                    Outcome = MgbaLaunchOutcome.Launched,
                    StatusMessage = "mGBA launched."
                }
            };
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);
            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 27);

            var mgbaPath = CreateFakeLauncher(tempDirectory, "saved-mgba.cmd");
            var result = vm.SetMgbaExecutablePathAndLaunch(mgbaPath);

            Assert.Equal(MgbaLaunchOutcome.Launched, result.Outcome);
            Assert.Equal(mgbaPath, settingsStore.Settings.MgbaExecutablePath);
            Assert.NotNull(launcher.LastRequest);
            Assert.Equal(27, launcher.LastRequest!.RoomIndex);
            Assert.Equal(tempRomPath, launcher.LastRequest.RomPath);
            Assert.Equal(mgbaPath, launcher.LastRequest.MgbaPath);
            Assert.Equal(saveStatePath, launcher.LastRequest.SaveStatePath);
            Assert.Equal("mGBA launched.", vm.StatusMessage);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void MainWindowViewModel_SetMgbaSaveStatePathAndLaunch_SavesPathAndLaunches()
    {
        var tempDirectory = CreateTempDirectory();
        var tempRomPath = Path.Combine(tempDirectory, "test-rom.gba");
        var saveStatePath = CreateTempSaveStateStub(tempDirectory, "selected.ss1");
        File.WriteAllBytes(tempRomPath, [0x00]);

        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            settingsStore.Save(new EditorAppSettings
            {
                MgbaExecutablePath = CreateFakeLauncher(tempDirectory, "mgba.cmd")
            });

            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);
            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 27);

            var result = vm.SetMgbaSaveStatePathAndLaunch(saveStatePath);

            Assert.Equal(MgbaLaunchOutcome.Launched, result.Outcome);
            Assert.Equal(saveStatePath, settingsStore.Settings.MgbaSaveStatePath);
            Assert.NotNull(launcher.LastRequest);
            Assert.Equal(saveStatePath, launcher.LastRequest!.SaveStatePath);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task MainWindowViewModel_WriteSelectedRoomToMgbaAndContinueAsync_SendsDefaultDebugPositions()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 42);

            var result = await vm.WriteSelectedRoomToMgbaAndContinueAsync();

            Assert.True(result.Success);
            Assert.Equal((ushort)42, gdb.LastRoomId);
            Assert.NotNull(gdb.LastDebugSpawnRequest);
            Assert.Equal(8, gdb.LastDebugSpawnRequest!.MarioX);
            Assert.Equal(8, gdb.LastDebugSpawnRequest.MarioY);
            Assert.Equal(24, gdb.LastDebugSpawnRequest.LuigiX);
            Assert.Equal(8, gdb.LastDebugSpawnRequest.LuigiY);
            Assert.Equal("Room sync sent.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_DebugSpawnDrag_IsPixelPreciseAndPersistsOnlyOnRelease()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var projectService = new CountingProjectService();
            var vm = new MainWindowViewModel(
                workflow,
                new InMemorySettingsStore(),
                new FakeMgbaLaunchService(),
                new FakeMgbaGdbClient(),
                projectService);
            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 7);

            var project = new MlssProject
            {
                ManifestPath = Path.Combine(Path.GetDirectoryName(tempRomPath)!, "project.mlssproj"),
                RootDirectory = Path.GetDirectoryName(tempRomPath)!,
                WorkingRomPath = tempRomPath,
                Manifest = new MlssProjectManifest()
            };
            SetPrivateField(vm, "_project", project);
            SetPrivateField(vm, "_mapWidthTiles", 10);
            SetPrivateField(vm, "_mapHeightTiles", 8);
            vm.OnViewportResized(160, 128);
            InvokePrivate(vm, "ConfigureViewportCanvas", false);

            Assert.Equal(8, vm.MarioDebugX);
            Assert.Equal(8, vm.MarioDebugY);
            Assert.Equal(24, vm.LuigiDebugX);
            Assert.Equal(8, vm.LuigiDebugY);
            Assert.True(vm.CanDragDebugSpawns);

            Assert.True(vm.BeginDebugSpawnDrag(DebugSpawnCharacter.Mario, 8, 8));
            vm.EndDebugSpawnDrag();
            Assert.Equal(0, projectService.SaveCount);
            Assert.Empty(project.Manifest.DebugSpawns);

            Assert.True(vm.BeginDebugSpawnDrag(DebugSpawnCharacter.Mario, 8, 8));
            vm.UpdateDebugSpawnDrag(37, 42);

            Assert.Equal(37, vm.MarioDebugX);
            Assert.Equal(42, vm.MarioDebugY);
            Assert.Equal(0, projectService.SaveCount);
            Assert.Empty(project.Manifest.DebugSpawns);

            vm.EndDebugSpawnDrag();

            Assert.Equal(0, projectService.SaveCount);
            Assert.Equal(37, project.Manifest.DebugSpawns[7].Mario!.X);
            Assert.Equal(42, project.Manifest.DebugSpawns[7].Mario!.Y);
            Assert.Null(project.Manifest.DebugSpawns[7].Luigi);
            Assert.Equal(24, vm.LuigiDebugX);
            Assert.Equal(8, vm.LuigiDebugY);
            Assert.True(vm.IsDirty);
            Assert.True(vm.CanUndo);

            vm.Undo();
            Assert.Equal(8, vm.MarioDebugX);
            Assert.Equal(8, vm.MarioDebugY);
            Assert.Empty(project.Manifest.DebugSpawns);
            Assert.False(vm.IsDirty);

            vm.Redo();
            Assert.Equal(37, vm.MarioDebugX);
            Assert.Equal(42, vm.MarioDebugY);
            Assert.True(vm.IsDirty);

            vm.Save();
            Assert.Equal(1, projectService.SaveCount);
            Assert.False(vm.IsDirty);

            vm.Undo();
            Assert.Equal(8, vm.MarioDebugX);
            Assert.True(vm.IsDirty);

            vm.Redo();
            Assert.Equal(37, vm.MarioDebugX);
            Assert.False(vm.IsDirty);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_DebugSpawnDrag_CancelRestoresDefaultAndDoesNotPersist()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var projectService = new CountingProjectService();
            var vm = new MainWindowViewModel(
                new FakeWorkflow(),
                new InMemorySettingsStore(),
                new FakeMgbaLaunchService(),
                new FakeMgbaGdbClient(),
                projectService);
            SeedLaunchReadyState(vm, tempRomPath, roomIndex: 9);
            var project = new MlssProject
            {
                ManifestPath = Path.Combine(Path.GetDirectoryName(tempRomPath)!, "project.mlssproj"),
                RootDirectory = Path.GetDirectoryName(tempRomPath)!,
                WorkingRomPath = tempRomPath,
                Manifest = new MlssProjectManifest()
            };
            SetPrivateField(vm, "_project", project);
            SetPrivateField(vm, "_mapWidthTiles", 2);
            SetPrivateField(vm, "_mapHeightTiles", 2);
            vm.OnViewportResized(32, 32);
            InvokePrivate(vm, "ConfigureViewportCanvas", false);

            Assert.True(vm.BeginDebugSpawnDrag(DebugSpawnCharacter.Luigi, 24, 8));
            vm.UpdateDebugSpawnDrag(200, -50);
            Assert.Equal(31, vm.LuigiDebugX);
            Assert.Equal(0, vm.LuigiDebugY);

            vm.CancelDebugSpawnDrag();

            Assert.Equal(24, vm.LuigiDebugX);
            Assert.Equal(8, vm.LuigiDebugY);
            Assert.Equal(0, projectService.SaveCount);
            Assert.Empty(project.Manifest.DebugSpawns);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_MapModesApplyDeterministicVisibilityAndFocusPresets()
    {
        var vm = new MainWindowViewModel(
            new FakeWorkflow(),
            new InMemorySettingsStore(),
            new FakeMgbaLaunchService(),
            new FakeMgbaGdbClient());

        AssertLayerState(vm, RoomRenderChannel.Layer1, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer2, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer3, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Solidity, visible: false, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Warp, visible: false, focused: false);

        vm.SelectTilemapModeCommand.Execute(null);
        vm.SelectedPaintLayer = 2;
        AssertLayerState(vm, RoomRenderChannel.Layer1, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer2, visible: true, focused: true);
        AssertLayerState(vm, RoomRenderChannel.Layer3, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Solidity, visible: false, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Warp, visible: false, focused: false);

        vm.SelectSolidmapModeCommand.Execute(null);
        Assert.Equal(2, vm.SelectedPaintLayer);
        AssertLayerState(vm, RoomRenderChannel.Layer1, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer2, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer3, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Solidity, visible: true, focused: true);
        AssertLayerState(vm, RoomRenderChannel.Warp, visible: false, focused: false);

        vm.SelectWarpsModeCommand.Execute(null);
        AssertLayerState(vm, RoomRenderChannel.Layer1, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer2, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer3, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Solidity, visible: false, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Warp, visible: true, focused: true);

        vm.ShowWarpsOverlay = true;
        vm.ShowTileModsOverlay = true;
        vm.SelectPreviewModeCommand.Execute(null);
        AssertLayerState(vm, RoomRenderChannel.Layer1, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer2, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Layer3, visible: true, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Solidity, visible: false, focused: false);
        AssertLayerState(vm, RoomRenderChannel.Warp, visible: false, focused: false);

        vm.SelectTilemapModeCommand.Execute(null);
        AssertLayerState(vm, RoomRenderChannel.Layer2, visible: true, focused: true);
    }

    [Fact]
    public void MainWindowViewModel_ZoomWheelVisitsEveryConfiguredStep()
    {
        var vm = new MainWindowViewModel(
            new FakeWorkflow(),
            new InMemorySettingsStore(),
            new FakeMgbaLaunchService(),
            new FakeMgbaGdbClient());

        vm.ZoomFromWheel(0, 0, -1);
        Assert.Equal(0.5, vm.MapZoom);
        vm.ZoomFromWheel(0, 0, 1);
        Assert.Equal(1.0, vm.MapZoom);
        vm.ZoomFromWheel(0, 0, 1);
        Assert.Equal(2.0, vm.MapZoom);
        vm.ZoomFromWheel(0, 0, 1);
        Assert.Equal(3.0, vm.MapZoom);
        vm.ZoomFromWheel(0, 0, 1);
        Assert.Equal(4.0, vm.MapZoom);
    }

    [Fact]
    public void MainWindowViewModel_BuildSelectedMapClipboardPayload_FailsWithoutSession()
    {
        var workflow = new FakeWorkflow();
        var settingsStore = new InMemorySettingsStore();
        var launcher = new FakeMgbaLaunchService();
        var gdb = new FakeMgbaGdbClient();
        var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

        var result = vm.BuildSelectedMapClipboardPayload();

        Assert.False(result.Success);
        Assert.Equal("Load a ROM before copying map data.", result.StatusMessage);
        Assert.Equal("Load a ROM before copying map data.", vm.StatusMessage);
    }

    [Fact]
    public void MainWindowViewModel_BuildSelectedMapClipboardPayload_FailsWithoutSelectedRoom()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedClipboardState(vm, tempRomPath, roomIndex: 0);
            SetPrivateField<RoomRecordEditorViewModel?>(vm, "_selectedRoom", null);

            var result = vm.BuildSelectedMapClipboardPayload();

            Assert.False(result.Success);
            Assert.Equal("Select a room before copying map data.", result.StatusMessage);
            Assert.Equal("Select a room before copying map data.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_BuildSelectedMapClipboardPayload_FailsWhenLayerMapIsMissing()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedClipboardState(vm, tempRomPath, roomIndex: 0, includeLayer3: false);

            var result = vm.BuildSelectedMapClipboardPayload();

            Assert.False(result.Success);
            Assert.Equal("The selected room is missing one or more layer maps.", result.StatusMessage);
            Assert.Equal("The selected room is missing one or more layer maps.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_BuildSelectedMapClipboardPayload_FailsWhenSolidmapIsMissing()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedClipboardState(vm, tempRomPath, roomIndex: 0, includeSolidmap: false);

            var result = vm.BuildSelectedMapClipboardPayload();

            Assert.False(result.Success);
            Assert.Equal("The selected room is missing its solidmap.", result.StatusMessage);
            Assert.Equal("The selected room is missing its solidmap.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_BuildSelectedMapClipboardPayload_FailsWhenLayerSizesDiffer()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedClipboardState(
                vm,
                tempRomPath,
                roomIndex: 0,
                layer2: CreateLayerMap(2, startValue: 100, widthScreens: 2));

            var result = vm.BuildSelectedMapClipboardPayload();

            Assert.False(result.Success);
            Assert.Equal("The selected room has inconsistent layer sizes.", result.StatusMessage);
            Assert.Equal("The selected room has inconsistent layer sizes.", vm.StatusMessage);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public void MainWindowViewModel_BuildSelectedMapClipboardPayload_BuildsExpectedJson()
    {
        var tempRomPath = CreateTempRomStub();
        try
        {
            var workflow = new FakeWorkflow();
            var settingsStore = new InMemorySettingsStore();
            var launcher = new FakeMgbaLaunchService();
            var gdb = new FakeMgbaGdbClient();
            var vm = new MainWindowViewModel(workflow, settingsStore, launcher, gdb);

            SeedClipboardState(vm, tempRomPath, roomIndex: 0);

            var result = vm.BuildSelectedMapClipboardPayload();

            Assert.True(result.Success);
            Assert.Equal("Copied selected map data to the clipboard.", result.StatusMessage);

            using var document = JsonDocument.Parse(result.Payload);
            var root = document.RootElement;
            Assert.Equal("Test Room", root.GetProperty("name").GetString());
            Assert.Equal(15, root.GetProperty("size").GetProperty("width").GetInt32());
            Assert.Equal(10, root.GetProperty("size").GetProperty("height").GetInt32());

            var layers = root.GetProperty("layers");
            var layer1 = layers.GetProperty("layer1");
            var layer2 = layers.GetProperty("layer2");
            var layer3 = layers.GetProperty("layer3");
            var solidmap = root.GetProperty("solidmap");

            Assert.Equal(150, layer1.GetArrayLength());
            Assert.Equal(0, layer1[0].GetInt32());
            Assert.Equal(149, layer1[149].GetInt32());
            Assert.Equal(1000, layer2[0].GetInt32());
            Assert.Equal(1149, layer2[149].GetInt32());
            Assert.Equal(2000, layer3[0].GetInt32());
            Assert.Equal(2149, layer3[149].GetInt32());
            Assert.Equal(150, solidmap.GetArrayLength());
            Assert.Equal(0, solidmap[0].GetInt32());
            Assert.Equal(149, solidmap[149].GetInt32());

            var layer1Block = ExtractJsonArrayBlock(result.Payload, "\"layer1\": [", "    \"layer2\": [");
            Assert.True(layer1Block.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length >= 12);
            Assert.Contains("  14,", layer1Block, StringComparison.Ordinal);
            Assert.Contains(" 149", layer1Block, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(tempRomPath);
        }
    }

    [Fact]
    public async Task MgbaGdbClient_WritesBothRoomAddresses_InLittleEndian_AndContinues()
    {
        using var fakeServer = new FakeGdbServer(["?", "M2001e90,2:1200", "M2001e9c,2:1200", "c"]);
        var client = new MgbaGdbClient("127.0.0.1", fakeServer.Port);

        var result = await client.WriteSelectedRoomAndContinueAsync(18);

        Assert.True(result.Success);
        Assert.Equal(["?", "M2001e90,2:1200", "M2001e9c,2:1200", "c"], fakeServer.ReceivedPayloads);
    }

    [Fact]
    public async Task MgbaGdbClient_WritesRoomAndBothDebugPositions_AsFixedPointLittleEndian()
    {
        using var fakeServer = new FakeGdbServer(
        [
            "?",
            "m2001e90,2",
            "m2001e9c,2",
            "m2006c14,4",
            "m2006c18,4",
            "m2006fb0,4",
            "m2006fb4,4",
            "M2001e90,2:1200",
            "m2001e90,2",
            "M2001e9c,2:1200",
            "m2001e9c,2",
            "M2006c14,4:000a0000",
            "m2006c14,4",
            "M2006c18,4:00140000",
            "m2006c18,4",
            "M2006fb0,4:001e0000",
            "m2006fb0,4",
            "M2006fb4,4:00280000",
            "m2006fb4,4",
            "c"
        ],
        [
            "S05",
            "0000", "0000", "00000000", "00000000", "00000000", "00000000",
            "OK", "1200",
            "OK", "1200",
            "OK", "000a0000",
            "OK", "00140000",
            "OK", "001e0000",
            "OK", "00280000"
        ]);
        var client = new MgbaGdbClient("127.0.0.1", fakeServer.Port);

        var result = await client.WriteDebugSpawnAndContinueAsync(new MgbaDebugSpawnRequest
        {
            RoomId = 18,
            MarioX = 10,
            MarioY = 20,
            LuigiX = 30,
            LuigiY = 40
        });

        Assert.True(result.Success);
        Assert.Equal("M2006c14,4:000a0000", fakeServer.ReceivedPayloads[11]);
        Assert.Equal("M2006fb4,4:00280000", fakeServer.ReceivedPayloads[17]);
    }

    [Fact]
    public async Task MgbaGdbClient_FailsWhenWriteReplyIsError()
    {
        using var fakeServer = new FakeGdbServer(["?", "M2001e90,2:0700"], ["S05", "E01"]);
        var client = new MgbaGdbClient("127.0.0.1", fakeServer.Port);

        var result = await client.WriteSelectedRoomAndContinueAsync(7);

        Assert.False(result.Success);
        Assert.Contains("0x02001e90", result.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("E01", result.LastReply);
    }

    [Fact]
    public async Task MgbaGdbClient_RetriesUntilServerSessionIsReady()
    {
        using var fakeServer = new FakeGdbServer(
            ["?", "M2001e90,2:1200", "M2001e9c,2:1200", "c"],
            initialConnectionFailures: 2);
        var client = new MgbaGdbClient("127.0.0.1", fakeServer.Port);

        var result = await client.WriteSelectedRoomAndContinueAsync(18);

        Assert.True(result.Success);
        Assert.Equal(["?", "M2001e90,2:1200", "M2001e9c,2:1200", "c"], fakeServer.ReceivedPayloads);
    }

    [Fact]
    public async Task MgbaGdbClient_StopsImmediatelyWhenInitializationFailureIsReported()
    {
        var client = new MgbaGdbClient("127.0.0.1", 65001);

        var startedAt = DateTime.UtcNow;
        var result = await client.WriteSelectedRoomAndContinueAsync(18, () => "mGBA was not initialized properly.");

        Assert.False(result.Success);
        Assert.True(result.SuppressErrorDialog);
        Assert.Equal("mGBA was not initialized properly.", result.StatusMessage);
        Assert.True(DateTime.UtcNow - startedAt < TimeSpan.FromMilliseconds(500));
    }

    private static void SeedLaunchReadyState(MainWindowViewModel vm, string romPath, int roomIndex)
    {
        var session = new RoomSession
        {
            Document = RomDocument.Load(romPath),
            Profile = MlssUsA88EProfile.Instance,
            State = new RoomModuleState
            {
                Rooms = [],
                RoomNames = [],
                MapLocations = [],
                LayerReferences = [],
                RoomWarps = new Dictionary<int, IReadOnlyList<WarpEntry>>(),
                RoomSolidityMaps = new Dictionary<int, RoomSolidityMap>(),
                TileModMetadataByIndex = new Dictionary<byte, TileModMetadataEntry>(),
                LayerMaps = new Dictionary<short, RoomLayerMap>()
            },
            LastSavedBytes = [0x00]
        };

        var selectedRoom = new RoomRecordEditorViewModel(
            new RoomRecord { Index = roomIndex },
            (_, _, _) => { });
        selectedRoom.UpdateResolvedRoomName("Test Room");

        SetPrivateField(vm, "_session", session);
        SetPrivateField(vm, "_romPath", romPath);
        SetPrivateField(vm, "_selectedRoom", selectedRoom);
    }

    private static void SeedClipboardState(
        MainWindowViewModel vm,
        string romPath,
        int roomIndex,
        bool includeLayer1 = true,
        bool includeLayer2 = true,
        bool includeLayer3 = true,
        bool includeSolidmap = true,
        RoomLayerMap? layer1 = null,
        RoomLayerMap? layer2 = null,
        RoomLayerMap? layer3 = null,
        RoomSolidityMap? solidmap = null)
    {
        if (includeLayer1)
        {
            layer1 ??= CreateLayerMap(1, startValue: 0);
        }

        if (includeLayer2)
        {
            layer2 ??= CreateLayerMap(2, startValue: 1000);
        }

        if (includeLayer3)
        {
            layer3 ??= CreateLayerMap(3, startValue: 2000);
        }

        if (includeSolidmap)
        {
            solidmap ??= CreateSolidmap(roomIndex, startValue: 0);
        }

        var layerMaps = new Dictionary<short, RoomLayerMap>();
        if (layer1 is not null)
        {
            layerMaps[layer1.LayerIndex] = layer1;
        }

        if (layer2 is not null)
        {
            layerMaps[layer2.LayerIndex] = layer2;
        }

        if (layer3 is not null)
        {
            layerMaps[layer3.LayerIndex] = layer3;
        }

        var solidityMaps = new Dictionary<int, RoomSolidityMap>();
        if (solidmap is not null)
        {
            solidityMaps[roomIndex] = solidmap;
        }

        var session = new RoomSession
        {
            Document = RomDocument.Load(romPath),
            Profile = MlssUsA88EProfile.Instance,
            State = new RoomModuleState
            {
                Rooms = [new RoomRecord { Index = roomIndex }],
                RoomNames = [],
                MapLocations = [],
                LayerReferences =
                [
                    new RoomLayerReferences
                    {
                        RoomIndex = roomIndex,
                        Layer1Index = 1,
                        Layer2Index = 2,
                        Layer3Index = 3,
                        SolidityMapIndex = 0
                    }
                ],
                RoomWarps = new Dictionary<int, IReadOnlyList<WarpEntry>>(),
                RoomSolidityMaps = solidityMaps,
                TileModMetadataByIndex = new Dictionary<byte, TileModMetadataEntry>(),
                LayerMaps = layerMaps
            },
            LastSavedBytes = [0x00]
        };

        var selectedRoom = new RoomRecordEditorViewModel(
            new RoomRecord { Index = roomIndex },
            (_, _, _) => { });
        selectedRoom.UpdateResolvedRoomName("Test Room");

        SetPrivateField(vm, "_session", session);
        SetPrivateField(vm, "_romPath", romPath);
        SetPrivateField(vm, "_selectedRoom", selectedRoom);
    }

    private static string CreateTempRomStub()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gba");
        File.WriteAllBytes(path, [0x00]);
        return path;
    }

    private static string CreateTempSaveStateStub(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        File.WriteAllBytes(path, [0x01]);
        return path;
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mlss-studio-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static RoomLayerMap CreateLayerMap(short layerIndex, int startValue, byte widthScreens = 1, byte heightScreens = 1)
    {
        var widthTiles = widthScreens * 15;
        var heightTiles = heightScreens * 10;
        var cells = new ushort[widthTiles * heightTiles];
        for (var index = 0; index < cells.Length; index++)
        {
            cells[index] = (ushort)(startValue + index);
        }

        return RoomLayerMap.Create(layerIndex, 0, widthScreens, heightScreens, [0x00, 0x00], cells);
    }

    private static RoomSolidityMap CreateSolidmap(int roomIndex, int startValue, int width = 15, int height = 10)
    {
        var values = new byte[width * height];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = (byte)(startValue + index);
        }

        return new RoomSolidityMap
        {
            RoomIndex = roomIndex,
            DataOffset = 0,
            Width = width,
            Height = height,
            Values = values
        };
    }

    private static string ExtractJsonArrayBlock(string payload, string startMarker, string endMarker)
    {
        var start = payload.IndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Start marker '{startMarker}' was not found.");

        var end = payload.IndexOf(endMarker, start, StringComparison.Ordinal);
        Assert.True(end >= 0, $"End marker '{endMarker}' was not found.");
        return payload[start..end];
    }

    private static string CreateFakeLauncher(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        File.WriteAllText(path, "@echo off\r\nping -n 4 127.0.0.1 > nul\r\n");
        return path;
    }

    private static void SetPrivateField<T>(object target, string fieldName, T value)
    {
        var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field!.SetValue(target, value);
    }

    private static void AssertLayerState(
        MainWindowViewModel vm,
        RoomRenderChannel channel,
        bool visible,
        bool focused)
    {
        var item = Assert.Single(vm.LayerPanelItems, candidate => candidate.Channel == channel);
        Assert.Equal(visible, item.IsVisible);
        Assert.Equal(focused, item.IsFocused);
    }

    private static void InvokePrivate(object target, string methodName, params object[] arguments)
    {
        var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method!.Invoke(target, arguments);
    }

    private sealed class InMemorySettingsStore : IEditorSettingsStore
    {
        public EditorAppSettings Settings { get; private set; } = new();

        public EditorAppSettings Load()
        {
            return new EditorAppSettings
            {
                MgbaExecutablePath = Settings.MgbaExecutablePath,
                MgbaSaveStatePath = Settings.MgbaSaveStatePath,
                RecentProjectPaths = [.. Settings.RecentProjectPaths]
            };
        }

        public void Save(EditorAppSettings settings)
        {
            Settings = new EditorAppSettings
            {
                MgbaExecutablePath = settings.MgbaExecutablePath,
                MgbaSaveStatePath = settings.MgbaSaveStatePath,
                RecentProjectPaths = [.. settings.RecentProjectPaths]
            };
        }
    }

    private sealed class FakeMgbaLaunchService : IMgbaLaunchService
    {
        public MgbaLaunchRequest? LastRequest { get; private set; }

        public string? TrackedProcessFailureMessage { get; set; }

        public MgbaLaunchResult Result { get; set; } = new()
        {
            Outcome = MgbaLaunchOutcome.Launched,
            StatusMessage = "mGBA launched."
        };

        public MgbaLaunchResult LaunchOrActivate(MgbaLaunchRequest request)
        {
            LastRequest = request;
            return Result;
        }

        public string? GetTrackedProcessFailureMessage()
        {
            return TrackedProcessFailureMessage;
        }
    }

    private sealed class FakeMgbaGdbClient : IMgbaGdbClient
    {
        public ushort? LastRoomId { get; private set; }

        public MgbaDebugSpawnRequest? LastDebugSpawnRequest { get; private set; }

        public MgbaGdbCommandResult Result { get; set; } = new()
        {
            Success = true,
            StatusMessage = "Room sync sent."
        };

        public Task<MgbaGdbCommandResult> WriteSelectedRoomAndContinueAsync(
            ushort roomId,
            Func<string?>? abortReasonProvider = null,
            CancellationToken ct = default)
        {
            LastRoomId = roomId;
            return Task.FromResult(Result);
        }

        public Task<MgbaGdbCommandResult> WriteDebugSpawnAndContinueAsync(
            MgbaDebugSpawnRequest request,
            Func<string?>? abortReasonProvider = null,
            CancellationToken ct = default)
        {
            LastRoomId = request.RoomId;
            LastDebugSpawnRequest = request;
            return Task.FromResult(Result);
        }
    }

    private sealed class CountingProjectService : IMlssProjectService
    {
        public int SaveCount { get; private set; }

        public RomCompatibilityResult InspectBaseRom(string romPath) => throw new NotSupportedException();

        public MlssProject Create(string baseRomPath, string projectDirectory, bool allowHashMismatch = false) =>
            throw new NotSupportedException();

        public MlssProject Open(string manifestPath) => throw new NotSupportedException();

        public void SaveManifest(MlssProject project)
        {
            SaveCount++;
        }

        public void RefreshWorkingRomHash(MlssProject project)
        {
            SaveCount++;
        }
    }

    private sealed class FakeWorkflow : IRoomEditorWorkflowService
    {
        private readonly List<(Action Undo, Action Redo)> _history = [];
        private int _cursor;
        private int _checkpoint;

        public RoomSession? CurrentSession => null;

        public bool IsDirtyValue { get; set; }

        public bool IsDirty => IsDirtyValue || _cursor != _checkpoint;

        public bool CanUndo => _cursor > 0;

        public bool CanRedo => _cursor < _history.Count;

        public bool IsMapInteractionActive => false;

        public RoomEditorOpenResult Open(string romPath) => throw new NotSupportedException();

        public void Close()
        {
        }

        public RoomEditorActionResult Save(string? outputPath = null, Action? persistAdditionalState = null)
        {
            persistAdditionalState?.Invoke();
            _checkpoint = _cursor;
            return Noop();
        }

        public RoomEditorActionResult Undo()
        {
            if (CanUndo)
            {
                _history[_cursor - 1].Undo();
                _cursor--;
            }

            return Noop();
        }

        public RoomEditorActionResult Redo()
        {
            if (CanRedo)
            {
                _history[_cursor].Redo();
                _cursor++;
            }

            return Noop();
        }

        public void RegisterMutation(Action undo, Action redo, string? coalesceKey = null)
        {
            if (_cursor < _history.Count)
            {
                _history.RemoveRange(_cursor, _history.Count - _cursor);
            }

            _history.Add((undo, redo));
            _cursor++;
        }

        public RoomRenderFrame RenderRoom(int roomIndex, RoomRenderOptions options, bool invalidateCache = false) => new()
        {
            TileViewer = RenderedImage.Empty,
            MapEditorTileset1 = RenderedImage.Empty,
            MapEditorTileset2 = RenderedImage.Empty,
            TileModsTileset = RenderedImage.Empty,
            MapEditorComposite = RenderedImage.Empty,
            MapWidthTiles = 0,
            MapHeightTiles = 0
        };

        public RoomEditorSelectionSnapshot SelectRoom(int roomIndex) => new()
        {
            RoomIndex = roomIndex,
            LayerReferences = new RoomLayerReferences(),
            Warps = [],
            SolidityMap = null
        };

        public RoomEditorActionResult ApplySolidityValue(int roomIndex, int x, int y, byte value) => Noop();

        public RoomEditorActionResult ApplyTileModValue(int roomIndex, int x, int y, byte value) => Noop();

        public RoomEditorActionResult FillMapSingleTile(RoomMapEditContext context) => Noop();

        public RoomEditorActionResult BeginMapInteraction(RoomMapEditContext context, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles) => Noop();

        public RoomEditorActionResult UpdateMapInteraction(RoomMapEditContext context, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles) => Noop();

        public RoomEditorActionResult EndMapInteraction() => Noop();

        public MapPatternSampleResult SampleMapGraphicPattern(int roomIndex, int paintLayer, int x0, int y0, int x1, int y1) => new()
        {
            Success = false,
            StatusMessage = string.Empty,
            TileIds = []
        };

        public byte[] ComposeRomBytes() => [];

        private static RoomEditorActionResult Noop()
        {
            return new RoomEditorActionResult
            {
                StatusMessage = string.Empty
            };
        }
    }

    private sealed class FakeGdbServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly List<string> _replyPayloads;
        private readonly Task _serverTask;

        private int _remainingConnectionFailures;

        public FakeGdbServer(
            IReadOnlyList<string> expectedPayloads,
            IReadOnlyList<string>? replyPayloads = null,
            int initialConnectionFailures = 0)
        {
            ExpectedPayloads = expectedPayloads.ToList();
            _replyPayloads = (replyPayloads ?? ["S05", "OK", "OK"]).ToList();
            _remainingConnectionFailures = initialConnectionFailures;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _serverTask = Task.Run(RunAsync);
        }

        public int Port { get; }

        public List<string> ExpectedPayloads { get; }

        public List<string> ReceivedPayloads { get; } = [];

        public void Dispose()
        {
            _listener.Stop();
            try
            {
                _serverTask.GetAwaiter().GetResult();
            }
            catch
            {
                // Test cleanup only.
            }
        }

        private async Task RunAsync()
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync();
                if (_remainingConnectionFailures > 0)
                {
                    _remainingConnectionFailures--;
                    client.Dispose();
                    continue;
                }

                using var stream = client.GetStream();

                for (var i = 0; i < ExpectedPayloads.Count; i++)
                {
                    var payload = await ReadPacketAsync(stream);
                    ReceivedPayloads.Add(payload);
                    await stream.WriteAsync(new byte[] { (byte)'+' });

                    if (!string.Equals(payload, ExpectedPayloads[i], StringComparison.Ordinal))
                    {
                        return;
                    }

                    if (payload == "c")
                    {
                        return;
                    }

                    var replyPayload = i < _replyPayloads.Count ? _replyPayloads[i] : "OK";
                    var packet = BuildPacket(replyPayload);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(packet));

                    var ack = new byte[1];
                    var read = await stream.ReadAsync(ack);
                    if (read != 1 || ack[0] != (byte)'+')
                    {
                        return;
                    }
                }
            }
        }

        private static async Task<string> ReadPacketAsync(NetworkStream stream)
        {
            var marker = new byte[1];
            do
            {
                var read = await stream.ReadAsync(marker);
                if (read == 0)
                {
                    throw new IOException("Client disconnected before sending packet.");
                }
            } while (marker[0] != (byte)'$');

            var payload = new StringBuilder();
            while (true)
            {
                var read = await stream.ReadAsync(marker);
                if (read == 0)
                {
                    throw new IOException("Client disconnected while sending packet.");
                }

                if (marker[0] == (byte)'#')
                {
                    break;
                }

                payload.Append((char)marker[0]);
            }

            var checksum = new byte[2];
            var checksumRead = await stream.ReadAsync(checksum);
            if (checksumRead != 2)
            {
                throw new IOException("Client disconnected before checksum was complete.");
            }

            return payload.ToString();
        }

        private static string BuildPacket(string payload)
        {
            var checksum = 0;
            foreach (var ch in payload)
            {
                checksum = (checksum + ch) & 0xFF;
            }

            return $"${payload}#{checksum:x2}";
        }
    }
}
