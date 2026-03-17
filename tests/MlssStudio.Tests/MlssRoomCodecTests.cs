using System.Text;
using MlssStudio.Core.Codecs;

namespace MlssStudio.Tests;

public sealed class MlssRoomCodecTests
{
    [Fact]
    public void DecompressRoomChunk_ExtendedZeroRun_EmitsExactAdditionalZeros()
    {
        var codec = new MlssRoomCodec();

        // Header byte, then op=0xFF (32 zeros) with extra count=3, then end marker.
        byte[] source = [0x00, 0xFF, 0x03, 0x7F, 0xFF];

        var output = codec.DecompressRoomChunk(source);

        Assert.Equal(35, output.Length);
        Assert.All(output, b => Assert.Equal(0, b));
    }

    [Fact]
    public void RealWorkspaceRomFixture_IfPresent_Room0CompressedSlotsDecodeToFullChunk()
    {
        var romPath = TryFindWorkspaceGbaRom();
        if (string.IsNullOrWhiteSpace(romPath))
        {
            return;
        }

        try
        {
            var rom = File.ReadAllBytes(romPath);
            var signature = Encoding.ASCII.GetString(rom, 0xA0, 16);
            if (!string.Equals(signature, "MARIO&LUIGIUA88E", StringComparison.Ordinal))
            {
                return;
            }

            const int roomBase = 0x003A78D4;
            const int collisionTypeTable = 0x003AAA6C;
            const int compressedPointerTable = 0x006527F4;

            var collisionTypeIndex = rom[roomBase + 3];
            var slot1 = rom[collisionTypeTable + (collisionTypeIndex * 4) + 0];
            var slot2 = rom[collisionTypeTable + (collisionTypeIndex * 4) + 1];

            var codec = new MlssRoomCodec();

            var slot1Length = DecompressChunkLength(rom, codec, compressedPointerTable, slot1);
            var slot2Length = DecompressChunkLength(rom, codec, compressedPointerTable, slot2);

            Assert.Equal(8192, slot1Length);
            Assert.Equal(8192, slot2Length);
        }
        catch (IOException)
        {
            // Skip when fixture is locked by another process.
            return;
        }
    }

    private static int DecompressChunkLength(byte[] rom, MlssRoomCodec codec, int pointerTableOffset, byte chunkIndex)
    {
        if (chunkIndex == 0xFF)
        {
            return 0;
        }

        var pointerOffset = pointerTableOffset + (chunkIndex * 4);
        var relative = BitConverter.ToInt32(rom, pointerOffset);
        var streamOffset = pointerTableOffset + relative;
        var output = codec.DecompressRoomChunk(rom.AsSpan(streamOffset));
        return output.Length;
    }

    private static string? TryFindWorkspaceGbaRom()
    {
        var configured = Environment.GetEnvironmentVariable("MLSS_TEST_ROM");
        return !string.IsNullOrWhiteSpace(configured) && File.Exists(configured) ? configured : null;
    }
}
