using MlssStudio.Core.Models;

namespace MlssStudio.Core.Workflows;

public sealed record RoomEditorOpenResult
{
    public required RoomSession Session { get; init; }

    public required string StatusMessage { get; init; }

    public required string LoadDiagnostics { get; init; }
}
