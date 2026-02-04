namespace MlssStudio.Core.Rendering;

public sealed class RoomRenderOptions
{
    public bool ShowLayer1 { get; init; } = true;

    public bool ShowLayer2 { get; init; } = true;

    public bool ShowLayer3 { get; init; } = true;

    public bool ShowWarps { get; init; } = true;

    public bool ShowSolidity { get; init; } = true;

    public RoomRenderChannel? FocusedChannel { get; init; }

    public byte UnfocusedVisibleAlpha { get; init; } = 128;

    [Obsolete("Use ShowSolidity. This alias is kept for compatibility.")]
    public bool ShowTileMods
    {
        get => ShowSolidity;
        init => ShowSolidity = value;
    }

    public int TileViewerSlot { get; init; } = 1;
}
