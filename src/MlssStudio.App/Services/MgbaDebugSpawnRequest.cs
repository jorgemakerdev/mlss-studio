namespace MlssStudio.App.Services;

public sealed record MgbaDebugSpawnRequest
{
    public required ushort RoomId { get; init; }

    public required int MarioX { get; init; }

    public required int MarioY { get; init; }

    public required int LuigiX { get; init; }

    public required int LuigiY { get; init; }
}
