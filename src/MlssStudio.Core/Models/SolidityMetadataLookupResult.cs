namespace MlssStudio.Core.Models;

public sealed record SolidityMetadataLookupResult
{
    public bool Success { get; init; }

    public string StatusMessage { get; init; } = string.Empty;

    public int SolidityValuePointerAddress { get; init; }

    public int SolidityValuePointerFileOffset { get; init; }

    public int ResolvedMetadataAddress { get; init; }

    public int ResolvedMetadataValue { get; init; }
}
