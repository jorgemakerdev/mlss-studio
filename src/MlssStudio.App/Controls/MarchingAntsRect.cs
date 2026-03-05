using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace MlssStudio.App.Controls;

public sealed class MarchingAntsRect : Control
{
    public static readonly StyledProperty<Rect> SelectionRectProperty =
        AvaloniaProperty.Register<MarchingAntsRect, Rect>(nameof(SelectionRect));

    public static readonly StyledProperty<bool> IsSelectionVisibleProperty =
        AvaloniaProperty.Register<MarchingAntsRect, bool>(nameof(IsSelectionVisible));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<MarchingAntsRect, double>(nameof(StrokeThickness), 1.0d);

    public static readonly StyledProperty<double> DashLengthProperty =
        AvaloniaProperty.Register<MarchingAntsRect, double>(nameof(DashLength), 4.0d);

    public static readonly StyledProperty<double> GapLengthProperty =
        AvaloniaProperty.Register<MarchingAntsRect, double>(nameof(GapLength), 4.0d);

    private readonly DispatcherTimer _timer;
    private double _dashOffset;

    public MarchingAntsRect()
    {
        IsHitTestVisible = false;
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(75)
        };
        _timer.Tick += (_, _) =>
        {
            _dashOffset += 1.0;
            InvalidateVisual();
        };
    }

    public Rect SelectionRect
    {
        get => GetValue(SelectionRectProperty);
        set => SetValue(SelectionRectProperty, value);
    }

    public bool IsSelectionVisible
    {
        get => GetValue(IsSelectionVisibleProperty);
        set => SetValue(IsSelectionVisibleProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public double DashLength
    {
        get => GetValue(DashLengthProperty);
        set => SetValue(DashLengthProperty, value);
    }

    public double GapLength
    {
        get => GetValue(GapLengthProperty);
        set => SetValue(GapLengthProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SelectionRectProperty ||
            change.Property == IsSelectionVisibleProperty ||
            change.Property == StrokeThicknessProperty ||
            change.Property == DashLengthProperty ||
            change.Property == GapLengthProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (!IsSelectionVisible)
        {
            return;
        }

        var rect = SelectionRect;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var stroke = Math.Max(1.0, StrokeThickness);
        var dash = Math.Max(1.0, DashLength);
        var gap = Math.Max(1.0, GapLength);
        var drawRect = new Rect(
            rect.X + stroke / 2.0,
            rect.Y + stroke / 2.0,
            Math.Max(0, rect.Width - stroke),
            Math.Max(0, rect.Height - stroke));

        var dashes = new[] { dash, gap };
        var blackPen = new Pen(Brushes.Black, stroke, dashStyle: new DashStyle(dashes, _dashOffset));
        var whitePen = new Pen(Brushes.White, stroke, dashStyle: new DashStyle(dashes, _dashOffset + dash));

        context.DrawRectangle(null, blackPen, drawRect);
        context.DrawRectangle(null, whitePen, drawRect);
    }
}
