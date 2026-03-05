using System.Numerics;

namespace MlssStudio.App.Models;

public static class MapViewportMath
{
    private const float MinScale = 0.0001f;

    public static Vector2 WorldToScreen(MapViewportState state, Vector2 worldPt)
    {
        var scale = EnsureScale(state.Scale);
        return state.ViewportPosPx
             - state.ScrollPx
             + state.PaddingPx
             + new Vector2(worldPt.X * scale.X, worldPt.Y * scale.Y);
    }

    public static Vector2 ScreenToWorld(MapViewportState state, Vector2 screenPt)
    {
        var scale = EnsureScale(state.Scale);
        return new Vector2(
            (screenPt.X - state.ViewportPosPx.X + state.ScrollPx.X - state.PaddingPx.X) / scale.X,
            (screenPt.Y - state.ViewportPosPx.Y + state.ScrollPx.Y - state.PaddingPx.Y) / scale.Y);
    }

    public static void RecomputeExtentsAndPadding(MapViewportState state)
    {
        var viewportSize = ClampNonNegative(state.ViewportSizePx);
        var canvasSize = ClampNonNegative(state.CanvasSizeUnits);
        var pixelRatio = EnsureScale(state.PixelRatio);
        var zoom = MathF.Max(MinScale, state.Zoom);

        var scale = new Vector2(zoom * pixelRatio.X, zoom * pixelRatio.Y);
        state.Scale = EnsureScale(scale);

        state.ProjectedCanvasPx = new Vector2(
            canvasSize.X * state.Scale.X,
            canvasSize.Y * state.Scale.Y);

        state.PaddingPx = new Vector2(
            MathF.Max(viewportSize.X * 0.5f, viewportSize.X - state.ProjectedCanvasPx.X),
            MathF.Max(viewportSize.Y * 0.5f, viewportSize.Y - state.ProjectedCanvasPx.Y));

        state.ScrollableSizePx = state.ProjectedCanvasPx + (state.PaddingPx * 2.0f);
        state.MaxScrollPx = Vector2.Max(Vector2.Zero, state.ScrollableSizePx - viewportSize);
        state.ScrollPx = Clamp(state.ScrollPx, Vector2.Zero, state.MaxScrollPx);
    }

    public static Vector2 ClampScroll(MapViewportState state, Vector2 scroll)
    {
        return Clamp(scroll, Vector2.Zero, state.MaxScrollPx);
    }

    public static void CenterCanvas(MapViewportState state)
    {
        var viewportSize = ClampNonNegative(state.ViewportSizePx);

        state.ScrollPx = new Vector2(
            state.PaddingPx.X - (viewportSize.X * 0.5f) + (state.ProjectedCanvasPx.X * 0.5f),
            state.PaddingPx.Y - (viewportSize.Y * 0.5f) + (state.ProjectedCanvasPx.Y * 0.5f));

        state.ScrollPx = ClampScroll(state, state.ScrollPx);
    }

    public static void ZoomAroundScreenPoint(MapViewportState state, float newZoom, Vector2 anchorScreen)
    {
        var oldWorld = ScreenToWorld(state, anchorScreen);

        state.Zoom = MathF.Max(MinScale, newZoom);
        RecomputeExtentsAndPadding(state);

        state.ScrollPx = new Vector2(
            state.PaddingPx.X - (anchorScreen.X - state.ViewportPosPx.X) + (oldWorld.X * state.Scale.X),
            state.PaddingPx.Y - (anchorScreen.Y - state.ViewportPosPx.Y) + (oldWorld.Y * state.Scale.Y));

        state.ScrollPx = ClampScroll(state, state.ScrollPx);
    }

    public static void ResizePreserveCenter(MapViewportState state, Vector2 newViewportSize)
    {
        var currentSize = ClampNonNegative(state.ViewportSizePx);
        if (currentSize.X <= 0 || currentSize.Y <= 0)
        {
            state.ViewportSizePx = ClampNonNegative(newViewportSize);
            RecomputeExtentsAndPadding(state);
            CenterCanvas(state);
            return;
        }

        var centerScreen = state.ViewportPosPx + (currentSize * 0.5f);
        var centerWorld = ScreenToWorld(state, centerScreen);

        state.ViewportSizePx = ClampNonNegative(newViewportSize);
        RecomputeExtentsAndPadding(state);

        var viewportSize = ClampNonNegative(state.ViewportSizePx);
        state.ScrollPx = new Vector2(
            state.PaddingPx.X - (viewportSize.X * 0.5f) + (centerWorld.X * state.Scale.X),
            state.PaddingPx.Y - (viewportSize.Y * 0.5f) + (centerWorld.Y * state.Scale.Y));

        state.ScrollPx = ClampScroll(state, state.ScrollPx);
    }

    private static Vector2 EnsureScale(Vector2 value)
    {
        return new Vector2(
            MathF.Max(MinScale, value.X),
            MathF.Max(MinScale, value.Y));
    }

    private static Vector2 ClampNonNegative(Vector2 value)
    {
        return Vector2.Max(Vector2.Zero, value);
    }

    private static Vector2 Clamp(Vector2 value, Vector2 min, Vector2 max)
    {
        return new Vector2(
            Math.Clamp(value.X, min.X, max.X),
            Math.Clamp(value.Y, min.Y, max.Y));
    }
}
