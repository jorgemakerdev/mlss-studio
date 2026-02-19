using MlssStudio.Core.Models;
using MlssStudio.Core.Rendering;

namespace MlssStudio.Core.Workflows;

public interface IRoomEditorWorkflowService
{
    RoomSession? CurrentSession { get; }

    bool IsDirty { get; }

    bool CanUndo { get; }

    bool CanRedo { get; }

    bool IsMapInteractionActive { get; }

    RoomEditorOpenResult Open(string romPath);

    void Close();

    RoomEditorActionResult Save(string? outputPath = null, Action? persistAdditionalState = null);

    RoomEditorActionResult Undo();

    RoomEditorActionResult Redo();

    void RegisterMutation(Action undo, Action redo, string? coalesceKey = null);

    RoomRenderFrame RenderRoom(int roomIndex, RoomRenderOptions options, bool invalidateCache = false);

    RoomEditorSelectionSnapshot SelectRoom(int roomIndex);

    RoomEditorActionResult ApplySolidityValue(int roomIndex, int x, int y, byte value);

    [Obsolete("Use ApplySolidityValue.")]
    RoomEditorActionResult ApplyTileModValue(int roomIndex, int x, int y, byte value);

    RoomEditorActionResult FillMapSingleTile(RoomMapEditContext context);

    RoomEditorActionResult BeginMapInteraction(RoomMapEditContext context, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles);

    RoomEditorActionResult UpdateMapInteraction(RoomMapEditContext context, int tileX, int tileY, int mapWidthTiles, int mapHeightTiles);

    RoomEditorActionResult EndMapInteraction();

    MapPatternSampleResult SampleMapGraphicPattern(int roomIndex, int paintLayer, int x0, int y0, int x1, int y1);

    byte[] ComposeRomBytes();
}


