namespace MlssStudio.Core.Rendering;

public sealed class RenderedImage
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    public required byte[] PixelsBgra32 { get; init; }

    public static RenderedImage Empty { get; } = new()
    {
        Width = 1,
        Height = 1,
        PixelsBgra32 = [0, 0, 0, 0]
    };
}
