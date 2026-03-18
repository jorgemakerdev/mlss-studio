using System.Reflection;
using MlssStudio.Core.Models;
using MlssStudio.Core.Rendering;

namespace MlssStudio.Tests;

public sealed class SolidityOverlayParityTests
{
    [Theory]
    [InlineData(0x00, 128, 128, 128)]
    [InlineData(0x1F, 96, 159, 128)]
    [InlineData(0x80, 128, 0, 132)]
    [InlineData(0xFF, 96, 127, 135)]
    public void SolidityColorMapper_UsesOriginalFormula(int value, int expectedR, int expectedG, int expectedB)
    {
        var (r, g, b) = SolidityColorMapper.GetOriginalOverlayColor((byte)value);

        Assert.Equal((byte)expectedR, r);
        Assert.Equal((byte)expectedG, g);
        Assert.Equal((byte)expectedB, b);
    }

    [Fact]
    public void OverlaySolidityMap_RendersZeroValueCells()
    {
        var pixels = new byte[16 * 16 * 4];
        var solidityMap = new RoomSolidityMap
        {
            Width = 1,
            Height = 1,
            Values = [0x00]
        };

        var overlayMethod = typeof(RoomRenderService).GetMethod(
            "OverlaySolidityMap",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(overlayMethod);
        overlayMethod!.Invoke(null, [pixels, 16, 16, solidityMap, (byte)255]);

        Assert.Equal((byte)128, pixels[0]);
        Assert.Equal((byte)128, pixels[1]);
        Assert.Equal((byte)128, pixels[2]);
        Assert.Equal((byte)191, pixels[3]);
    }

    [Fact]
    public void MainWindowXaml_WiresSolidityHexOverlay_AsNonHitTestLayer()
    {
        var root = FindRepoRoot();
        var xamlPath = Path.Combine(root, "src", "MlssStudio.App", "MainWindow.axaml");
        Assert.True(File.Exists(xamlPath), "MainWindow.axaml not found.");

        var xaml = File.ReadAllText(xamlPath);
        Assert.Contains("<controls:SolidityHexOverlay", xaml, StringComparison.Ordinal);
        Assert.Contains("IsOverlayEnabled=\"{Binding ShowSolidityHexOverlay}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("IsHitTestVisible=\"False\"", xaml, StringComparison.Ordinal);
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


