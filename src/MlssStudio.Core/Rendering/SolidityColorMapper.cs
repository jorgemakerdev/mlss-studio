namespace MlssStudio.Core.Rendering;

public static class SolidityColorMapper
{
    public static (byte R, byte G, byte B) GetOriginalOverlayColor(byte value)
    {
        var shifted = (value << 5) & 0xFF;
        var red = (byte)((0x80 + shifted) & 0xFF);
        var green = (byte)(0x80 ^ value);
        var blue = (byte)(0x80 ^ ((value >> 5) & 0xFF));
        return (red, green, blue);
    }
}
