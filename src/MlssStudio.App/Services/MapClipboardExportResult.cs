namespace MlssStudio.App.Services;

public sealed class MapClipboardExportResult
{
    public required bool Success { get; init; }

    public required string StatusMessage { get; init; }

    public string Payload { get; init; } = string.Empty;
}
