namespace MlssStudio.Core.Codecs;

public sealed class MlssRoomCodec : IRoomCodec
{
    private const int MaximumOutputLength = 24 * 1024;

    public byte[] DecompressRoomChunk(ReadOnlySpan<byte> source)
    {
        var result = TryDecompressRoomChunk(source);
        if (!result.Success)
        {
            throw new InvalidDataException(result.Error);
        }

        return result.Output;
    }

    public CodecDecodeResult TryDecompressRoomChunk(ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty)
        {
            return Failure("Compressed room stream is empty.", 0, []);
        }

        var output = new byte[MaximumOutputLength];
        var outputIndex = 0;
        var inputIndex = 0;
        var first = source[inputIndex++];
        var headerBytes = first >> 6;
        if (inputIndex + headerBytes > source.Length)
        {
            return Failure("Compressed room header is truncated.", inputIndex, output[..outputIndex]);
        }

        inputIndex += headerBytes;
        while (inputIndex < source.Length)
        {
            var op = source[inputIndex++];
            var mode = op >> 5;

            if (mode <= 3)
            {
                if (inputIndex >= source.Length)
                {
                    return Failure("Backreference token is truncated.", inputIndex, output[..outputIndex]);
                }

                var second = source[inputIndex++];
                if (op == 0x7F && second == 0xFF)
                {
                    return Success(output[..outputIndex], inputIndex);
                }

                var count = (op >> 2) + 2;
                if (!HasOutputCapacity(outputIndex, count))
                {
                    return Failure("Backreference exceeds the maximum decoded size.", inputIndex, output[..outputIndex]);
                }

                var backOffset = -1024 + ((op & 0x3) << 8) + second;
                for (var i = 0; i < count; i++)
                {
                    var copyFrom = outputIndex + backOffset;
                    if (copyFrom < 0 || copyFrom >= outputIndex)
                    {
                        return Failure("Backreference points outside decoded output.", inputIndex, output[..outputIndex]);
                    }

                    output[outputIndex++] = output[copyFrom];
                }

                continue;
            }

            var tokenCount = (op & 0x1F) + 1;
            switch (mode)
            {
                case 4:
                    if (inputIndex + tokenCount > source.Length)
                    {
                        return Failure("Literal token is truncated.", inputIndex, output[..outputIndex]);
                    }

                    if (!HasOutputCapacity(outputIndex, tokenCount))
                    {
                        return Failure("Literal token exceeds the maximum decoded size.", inputIndex, output[..outputIndex]);
                    }

                    source.Slice(inputIndex, tokenCount).CopyTo(output.AsSpan(outputIndex));
                    inputIndex += tokenCount;
                    outputIndex += tokenCount;
                    break;

                case 5:
                    if (inputIndex + tokenCount > source.Length)
                    {
                        return Failure("Interleaved-zero token is truncated.", inputIndex, output[..outputIndex]);
                    }

                    if (!HasOutputCapacity(outputIndex, checked(tokenCount * 2)))
                    {
                        return Failure("Interleaved-zero token exceeds the maximum decoded size.", inputIndex, output[..outputIndex]);
                    }

                    for (var i = 0; i < tokenCount; i++)
                    {
                        output[outputIndex++] = 0;
                        output[outputIndex++] = source[inputIndex++];
                    }

                    break;

                case 6:
                    if (inputIndex >= source.Length)
                    {
                        return Failure("Fill token is truncated.", inputIndex, output[..outputIndex]);
                    }

                    var fillCount = (op & 0x1F) + 2;
                    if (!HasOutputCapacity(outputIndex, fillCount))
                    {
                        return Failure("Fill token exceeds the maximum decoded size.", inputIndex, output[..outputIndex]);
                    }

                    output.AsSpan(outputIndex, fillCount).Fill(source[inputIndex++]);
                    outputIndex += fillCount;
                    break;

                case 7:
                    var zeroCount = tokenCount;
                    if (op == 0xFF)
                    {
                        if (inputIndex >= source.Length)
                        {
                            return Failure("Extended zero token is truncated.", inputIndex, output[..outputIndex]);
                        }

                        zeroCount = checked(zeroCount + source[inputIndex++]);
                    }

                    if (!HasOutputCapacity(outputIndex, zeroCount))
                    {
                        return Failure("Zero token exceeds the maximum decoded size.", inputIndex, output[..outputIndex]);
                    }

                    output.AsSpan(outputIndex, zeroCount).Clear();
                    outputIndex += zeroCount;
                    break;
            }
        }

        return Failure("Compressed room stream ended without a terminator.", inputIndex, output[..outputIndex]);
    }

    private static bool HasOutputCapacity(int outputIndex, int count) =>
        count >= 0 && outputIndex <= MaximumOutputLength - count;

    private static CodecDecodeResult Success(byte[] output, int consumed) => new()
    {
        Success = true,
        Output = output,
        BytesConsumed = consumed,
        Terminated = true
    };

    private static CodecDecodeResult Failure(string error, int consumed, byte[] output) => new()
    {
        Success = false,
        Output = output,
        BytesConsumed = consumed,
        Terminated = false,
        Error = error
    };
}
