using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace MlssStudio.App.Controls;

public sealed class SolidityHexOverlay : Control
{
    public static readonly StyledProperty<byte[]?> ValuesProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, byte[]?>(nameof(Values));

    public static readonly StyledProperty<int> MapWidthTilesProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, int>(nameof(MapWidthTiles));

    public static readonly StyledProperty<int> MapHeightTilesProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, int>(nameof(MapHeightTiles));

    public static readonly StyledProperty<int> SolidityWidthTilesProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, int>(nameof(SolidityWidthTiles));

    public static readonly StyledProperty<int> SolidityHeightTilesProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, int>(nameof(SolidityHeightTiles));

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, double>(nameof(Zoom), 1.0d);

    public static readonly StyledProperty<bool> IsOverlayEnabledProperty =
        AvaloniaProperty.Register<SolidityHexOverlay, bool>(nameof(IsOverlayEnabled), true);

    public SolidityHexOverlay()
    {
        IsHitTestVisible = false;
    }

    public byte[]? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public int MapWidthTiles
    {
        get => GetValue(MapWidthTilesProperty);
        set => SetValue(MapWidthTilesProperty, value);
    }

    public int MapHeightTiles
    {
        get => GetValue(MapHeightTilesProperty);
        set => SetValue(MapHeightTilesProperty, value);
    }

    public int SolidityWidthTiles
    {
        get => GetValue(SolidityWidthTilesProperty);
        set => SetValue(SolidityWidthTilesProperty, value);
    }

    public int SolidityHeightTiles
    {
        get => GetValue(SolidityHeightTilesProperty);
        set => SetValue(SolidityHeightTilesProperty, value);
    }

    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public bool IsOverlayEnabled
    {
        get => GetValue(IsOverlayEnabledProperty);
        set => SetValue(IsOverlayEnabledProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValuesProperty ||
            change.Property == MapWidthTilesProperty ||
            change.Property == MapHeightTilesProperty ||
            change.Property == SolidityWidthTilesProperty ||
            change.Property == SolidityHeightTilesProperty ||
            change.Property == ZoomProperty ||
            change.Property == IsOverlayEnabledProperty ||
            change.Property == BoundsProperty)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (!IsOverlayEnabled || Zoom < 1.0)
        {
            return;
        }

        if (MapWidthTiles <= 0 || MapHeightTiles <= 0 || SolidityWidthTiles <= 0 || SolidityHeightTiles <= 0)
        {
            return;
        }

        var values = Values;
        if (values is null || values.Length == 0)
        {
            return;
        }

        var tileWidth = Bounds.Width / MapWidthTiles;
        var tileHeight = Bounds.Height / MapHeightTiles;
        if (tileWidth <= 0 || tileHeight <= 0)
        {
            return;
        }

        var drawWidthTiles = Math.Min(MapWidthTiles, SolidityWidthTiles);
        var drawHeightTiles = Math.Min(MapHeightTiles, SolidityHeightTiles);

        var fontSize = Math.Max(8.0, Math.Min(tileWidth, tileHeight) * 0.5);
        var typeface = new Typeface("Consolas");
        var textBrush = Brushes.Black;

        var layouts = new FormattedText?[256];

        for (var y = 0; y < drawHeightTiles; y++)
        {
            for (var x = 0; x < drawWidthTiles; x++)
            {
                var idx = (y * SolidityWidthTiles) + x;
                if (idx < 0 || idx >= values.Length)
                {
                    continue;
                }

                var value = values[idx];
                var layout = layouts[value];
                if (layout is null)
                {
                    layout = new FormattedText(
                        value.ToString("X2", CultureInfo.InvariantCulture),
                        CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        fontSize,
                        textBrush);
                    layouts[value] = layout;
                }

                var baseX = x * tileWidth;
                var baseY = y * tileHeight;
                var textX = baseX + ((tileWidth - layout.Width) / 2.0);
                var textY = baseY + ((tileHeight - layout.Height) / 2.0);
                context.DrawText(layout, new Point(textX, textY));
            }
        }
    }
}
