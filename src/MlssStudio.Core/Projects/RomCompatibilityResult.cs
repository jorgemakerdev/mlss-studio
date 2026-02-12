namespace MlssStudio.Core.Projects;

public sealed record RomCompatibilityResult
{
    public required bool IsA88E { get; init; }

    public required bool IsKnownCleanRom { get; init; }

    public required string Md5 { get; init; }

    public required string Sha256 { get; init; }

    public required long Length { get; init; }

    public string Message { get; init; } = string.Empty;
}
