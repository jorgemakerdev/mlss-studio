namespace MlssStudio.Core.IO;

public interface IRomAccessor
{
    int Length { get; }

    byte ReadByte(int offset);

    short ReadInt16(int offset);

    int ReadInt32(int offset);

    void WriteByte(int offset, byte value);

    void WriteInt16(int offset, short value);

    void WriteInt32(int offset, int value);

    ReadOnlySpan<byte> AsReadOnlySpan();

    Span<byte> AsSpan();

    byte[] ToArray();
}
