namespace MlssStudio.Core.Projects;

public sealed record RoomDebugSpawn
{
    public DebugMapPosition? Mario { get; init; }

    public DebugMapPosition? Luigi { get; init; }
}
