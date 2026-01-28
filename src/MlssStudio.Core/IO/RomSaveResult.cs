namespace MlssStudio.Core.IO;

public sealed record RomSaveResult
{
    public required string TargetPath { get; init; }

    public required string BackupPath { get; init; }

    public required string Sha256 { get; init; }

    public required int BytesWritten { get; init; }
}
