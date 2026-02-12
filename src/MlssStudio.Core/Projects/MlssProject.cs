namespace MlssStudio.Core.Projects;

public sealed record MlssProject
{
    public required string ManifestPath { get; init; }

    public required string RootDirectory { get; init; }

    public required string WorkingRomPath { get; init; }

    public required MlssProjectManifest Manifest { get; init; }
}
