namespace MlssStudio.Core.Rendering;

public sealed class RoomRenderFrame
{
    public required RenderedImage TileViewer { get; init; }

    public required RenderedImage MapEditorTileset1 { get; init; }

    public required RenderedImage MapEditorTileset2 { get; init; }

    public required RenderedImage TileModsTileset { get; init; }

    public required RenderedImage MapEditorComposite { get; init; }

    public required int MapWidthTiles { get; init; }

    public required int MapHeightTiles { get; init; }
}

