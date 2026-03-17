using System.Numerics;
using MlssStudio.App.Models;

namespace MlssStudio.Tests;

public sealed class MapViewportMathTests
{
    [Fact]
    public void RecomputeExtentsAndPadding_MatchesGuideFormula()
    {
        var state = new MapViewportState
        {
            ViewportSizePx = new Vector2(800, 600),
            CanvasSizeUnits = new Vector2(240, 160),
            Zoom = 1.0f,
            PixelRatio = Vector2.One,
            ScrollPx = Vector2.Zero
        };

        MapViewportMath.RecomputeExtentsAndPadding(state);

        Assert.Equal(240f, state.ProjectedCanvasPx.X);
        Assert.Equal(160f, state.ProjectedCanvasPx.Y);
        Assert.Equal(560f, state.PaddingPx.X);
        Assert.Equal(440f, state.PaddingPx.Y);

        Assert.Equal(state.ProjectedCanvasPx.X + (2 * state.PaddingPx.X), state.ScrollableSizePx.X);
        Assert.Equal(state.ProjectedCanvasPx.Y + (2 * state.PaddingPx.Y), state.ScrollableSizePx.Y);
    }

    [Fact]
    public void WorldScreenTransforms_AreInverseWithinTolerance()
    {
        var state = new MapViewportState
        {
            ViewportPosPx = Vector2.Zero,
            ViewportSizePx = new Vector2(1280, 720),
            CanvasSizeUnits = new Vector2(960, 640),
            Zoom = 2.0f,
            PixelRatio = Vector2.One,
            ScrollPx = new Vector2(211, 127)
        };

        MapViewportMath.RecomputeExtentsAndPadding(state);

        var world = new Vector2(123.5f, 77.25f);
        var screen = MapViewportMath.WorldToScreen(state, world);
        var roundtrip = MapViewportMath.ScreenToWorld(state, screen);

        Assert.InRange(MathF.Abs(roundtrip.X - world.X), 0f, 0.001f);
        Assert.InRange(MathF.Abs(roundtrip.Y - world.Y), 0f, 0.001f);
    }

    [Fact]
    public void ClampScroll_RespectsComputedBounds()
    {
        var state = new MapViewportState
        {
            ViewportSizePx = new Vector2(640, 480),
            CanvasSizeUnits = new Vector2(320, 240),
            Zoom = 2.0f,
            PixelRatio = Vector2.One,
            ScrollPx = new Vector2(5000, 5000)
        };

        MapViewportMath.RecomputeExtentsAndPadding(state);
        var clamped = MapViewportMath.ClampScroll(state, new Vector2(5000, 5000));

        Assert.Equal(state.MaxScrollPx.X, clamped.X);
        Assert.Equal(state.MaxScrollPx.Y, clamped.Y);
    }

    [Fact]
    public void ZoomAroundScreenPoint_PreservesAnchorWorldPoint()
    {
        var state = new MapViewportState
        {
            ViewportPosPx = Vector2.Zero,
            ViewportSizePx = new Vector2(900, 600),
            CanvasSizeUnits = new Vector2(960, 640),
            Zoom = 1.0f,
            PixelRatio = Vector2.One,
            ScrollPx = new Vector2(120, 80)
        };

        MapViewportMath.RecomputeExtentsAndPadding(state);

        var anchorScreen = new Vector2(420, 260);
        var oldWorld = MapViewportMath.ScreenToWorld(state, anchorScreen);

        MapViewportMath.ZoomAroundScreenPoint(state, 3.0f, anchorScreen);

        var newScreen = MapViewportMath.WorldToScreen(state, oldWorld);

        Assert.InRange(MathF.Abs(newScreen.X - anchorScreen.X), 0f, 0.01f);
        Assert.InRange(MathF.Abs(newScreen.Y - anchorScreen.Y), 0f, 0.01f);
    }

    [Fact]
    public void ResizePreserveCenter_KeepsCenterWorldPointStable()
    {
        var state = new MapViewportState
        {
            ViewportPosPx = Vector2.Zero,
            ViewportSizePx = new Vector2(1024, 768),
            CanvasSizeUnits = new Vector2(960, 640),
            Zoom = 1.5f,
            PixelRatio = Vector2.One,
            ScrollPx = new Vector2(180, 130)
        };

        MapViewportMath.RecomputeExtentsAndPadding(state);

        var oldCenterScreen = state.ViewportPosPx + (state.ViewportSizePx * 0.5f);
        var oldCenterWorld = MapViewportMath.ScreenToWorld(state, oldCenterScreen);

        MapViewportMath.ResizePreserveCenter(state, new Vector2(1600, 900));

        var newCenterScreen = state.ViewportPosPx + (state.ViewportSizePx * 0.5f);
        var newCenterWorld = MapViewportMath.ScreenToWorld(state, newCenterScreen);

        Assert.InRange(MathF.Abs(newCenterWorld.X - oldCenterWorld.X), 0f, 0.01f);
        Assert.InRange(MathF.Abs(newCenterWorld.Y - oldCenterWorld.Y), 0f, 0.01f);
    }

    [Fact]
    public void MainWindowXaml_UsesVirtualViewportBindings()
    {
        var root = FindRepoRoot();
        var xamlPath = Path.Combine(root, "src", "MlssStudio.App", "MainWindow.axaml");
        Assert.True(File.Exists(xamlPath), "MainWindow.axaml not found.");

        var xaml = File.ReadAllText(xamlPath);
        Assert.Contains("ScrollChanged=\"MapEditorScrollViewer_ScrollChanged\"", xaml, StringComparison.Ordinal);
        Assert.Contains("SizeChanged=\"MapEditorViewport_SizeChanged\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Width=\"{Binding MapVirtualWidth}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Height=\"{Binding MapVirtualHeight}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Canvas.Left=\"{Binding MapPaddingLeft}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Canvas.Top=\"{Binding MapPaddingTop}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Width=\"{Binding MapProjectedWidth}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Height=\"{Binding MapProjectedHeight}\"", xaml, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "MlssStudio.sln")))
            {
                return current;
            }

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
