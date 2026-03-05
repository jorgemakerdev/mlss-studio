using System.Numerics;

namespace MlssStudio.App.Models;

public sealed class MapViewportState
{
    public Vector2 ViewportPosPx { get; set; } = Vector2.Zero;

    public Vector2 ViewportSizePx { get; set; } = Vector2.Zero;

    public Vector2 CanvasSizeUnits { get; set; } = Vector2.Zero;

    public Vector2 ScrollPx { get; set; } = Vector2.Zero;

    public float Zoom { get; set; } = 1.0f;

    public Vector2 PixelRatio { get; set; } = Vector2.One;

    public Vector2 PaddingPx { get; set; } = Vector2.Zero;

    public Vector2 Scale { get; set; } = Vector2.One;

    public Vector2 ProjectedCanvasPx { get; set; } = Vector2.Zero;

    public Vector2 ScrollableSizePx { get; set; } = Vector2.Zero;

    public Vector2 MaxScrollPx { get; set; } = Vector2.Zero;
}
