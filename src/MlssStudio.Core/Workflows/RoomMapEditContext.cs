namespace MlssStudio.Core.Workflows;

public sealed record RoomMapEditContext
{
    public required int RoomIndex { get; init; }

    public required RoomMapEditToolMode ToolMode { get; init; }

    public int SelectedPaintLayer { get; init; } = 1;

    public int SelectedGraphicTileIndex { get; init; }

    public int SelectedGraphicPatternWidth { get; init; } = 1;

    public int SelectedGraphicPatternHeight { get; init; } = 1;

    public int[] SelectedGraphicPatternTileIds { get; init; } = [];

    public int SelectedSolidityPaintValue { get; init; }

    [Obsolete("Use SelectedSolidityPaintValue. This alias is kept for compatibility.")]
    public int SelectedTileModPaintValue
    {
        get => SelectedSolidityPaintValue;
        init => SelectedSolidityPaintValue = value;
    }

    public int? SelectedWarpIndex { get; init; }
}
