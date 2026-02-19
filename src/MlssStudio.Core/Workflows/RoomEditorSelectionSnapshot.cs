using MlssStudio.Core.Models;

namespace MlssStudio.Core.Workflows;

public sealed record RoomEditorSelectionSnapshot
{
    public required int RoomIndex { get; init; }

    public required RoomLayerReferences LayerReferences { get; init; }

    public required IReadOnlyList<WarpEntry> Warps { get; init; }

    public RoomSolidityMap? SolidityMap { get; init; }

    [Obsolete("Use SolidityMap. This alias is kept for compatibility.")]
    public RoomTileModMap? TileModMap => SolidityMap is null ? null : RoomTileModMap.FromSolidityMap(SolidityMap);
}
