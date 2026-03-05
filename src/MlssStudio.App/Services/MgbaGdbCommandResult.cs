namespace MlssStudio.App.Services;

public sealed class MgbaGdbCommandResult
{
    public required bool Success { get; init; }

    public required string StatusMessage { get; init; }

    public string LastReply { get; init; } = string.Empty;

    public bool SuppressErrorDialog { get; init; }
}
