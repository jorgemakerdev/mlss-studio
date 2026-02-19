namespace MlssStudio.Core.Workflows;

public sealed record RoomEditorActionResult
{
    public required string StatusMessage { get; init; }

    public bool RefreshRender { get; init; }

    public bool RefreshRoomNames { get; init; }

    public bool RefreshScopedData { get; init; }
}
