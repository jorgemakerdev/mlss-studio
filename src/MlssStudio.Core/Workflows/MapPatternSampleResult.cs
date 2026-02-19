namespace MlssStudio.Core.Workflows;

public sealed record MapPatternSampleResult
{
    public required bool Success { get; init; }

    public required string StatusMessage { get; init; }

    public int SourceMinX { get; init; }

    public int SourceMinY { get; init; }

    public int SourceMaxX { get; init; }

    public int SourceMaxY { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public int[] TileIds { get; init; } = [];
}
