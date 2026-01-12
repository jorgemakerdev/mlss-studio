using System.Buffers.Binary;

namespace MlssStudio.Core.IO;

public sealed class RomAccessor : IRomAccessor
{
    private readonly byte[] _bytes;

    public RomAccessor(byte[] bytes)
    {
        _bytes = bytes;
    }

    public int Length => _bytes.Length;

    public byte ReadByte(int offset)
    {
        ValidateRange(offset, 1);
        return _bytes[offset];
    }

    public short ReadInt16(int offset)
    {
        ValidateRange(offset, 2);
        return BinaryPrimitives.ReadInt16LittleEndian(_bytes.AsSpan(offset, 2));
    }

    public int ReadInt32(int offset)
    {
        ValidateRange(offset, 4);
        return BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(offset, 4));
    }

    public void WriteByte(int offset, byte value)
    {
        ValidateRange(offset, 1);
        _bytes[offset] = value;
    }

    public void WriteInt16(int offset, short value)
    {
        ValidateRange(offset, 2);
        BinaryPrimitives.WriteInt16LittleEndian(_bytes.AsSpan(offset, 2), value);
    }

    public void WriteInt32(int offset, int value)
    {
        ValidateRange(offset, 4);
        BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(offset, 4), value);
    }

    public ReadOnlySpan<byte> AsReadOnlySpan() => _bytes;

    public Span<byte> AsSpan() => _bytes;

    public byte[] ToArray() => (byte[])_bytes.Clone();

    private void ValidateRange(int offset, int size)
    {
        if (offset < 0 || size < 0 || offset + size > _bytes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), $"Offset out of bounds: {offset} size {size} length {_bytes.Length}");
        }
    }
}
