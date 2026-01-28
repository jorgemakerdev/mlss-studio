namespace MlssStudio.Core.Codecs;

public sealed record CodecDecodeResult
{
    public required bool Success { get; init; }

    public required byte[] Output { get; init; }

    public required int BytesConsumed { get; init; }

    public required bool Terminated { get; init; }

    public string Error { get; init; } = string.Empty;
}
