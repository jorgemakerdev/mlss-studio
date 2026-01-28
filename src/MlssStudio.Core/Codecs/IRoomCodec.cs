namespace MlssStudio.Core.Codecs;

public interface IRoomCodec
{
    byte[] DecompressRoomChunk(ReadOnlySpan<byte> source);

    CodecDecodeResult TryDecompressRoomChunk(ReadOnlySpan<byte> source);
}
