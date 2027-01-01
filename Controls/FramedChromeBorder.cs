using System.Windows;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// Renders the iconic rounded inner frame with double-pipe (||) cutouts
/// around the top-left title badge, top-right caption buttons, and bottom-right track counter.
/// </summary>
public sealed class FramedChromeBorder : FrameworkElement
{
    public static readonly DependencyProperty StrokeBrushProperty =
        DependencyProperty.Register(
            nameof(StrokeBrush), typeof(Brush), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty =
        DependencyProperty.Register(
            nameof(StrokeThickness), typeof(double), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(1.4, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FrameCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(FrameCornerRadius), typeof(double), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TopLeftGapWidthProperty =
        DependencyProperty.Register(
            nameof(TopLeftGapWidth), typeof(double), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(82.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TopRightGapWidthProperty =
        DependencyProperty.Register(
            nameof(TopRightGapWidth), typeof(double), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(104.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BottomRightGapWidthProperty =
        DependencyProperty.Register(
            nameof(BottomRightGapWidth), typeof(double), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(94.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TopLeftGapVisibleProperty =
        DependencyProperty.Register(
            nameof(TopLeftGapVisible), typeof(bool), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BottomRightGapVisibleProperty =
        DependencyProperty.Register(
            nameof(BottomRightGapVisible), typeof(bool), typeof(FramedChromeBorder),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush StrokeBrush
    {
        get => (Brush)GetValue(StrokeBrushProperty);
        set => SetValue(StrokeBrushProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public double FrameCornerRadius
    {
        get => (double)GetValue(FrameCornerRadiusProperty);
        set => SetValue(FrameCornerRadiusProperty, value);
    }

    public double TopLeftGapWidth
    {
        get => (double)GetValue(TopLeftGapWidthProperty);
        set => SetValue(TopLeftGapWidthProperty, value);
    }

    public double TopRightGapWidth
    {
        get => (double)GetValue(TopRightGapWidthProperty);
        set => SetValue(TopRightGapWidthProperty, value);
    }

    public double BottomRightGapWidth
    {
        get => (double)GetValue(BottomRightGapWidthProperty);
        set => SetValue(BottomRightGapWidthProperty, value);
    }

    public bool TopLeftGapVisible
    {
        get => (bool)GetValue(TopLeftGapVisibleProperty);
        set => SetValue(TopLeftGapVisibleProperty, value);
    }

    public bool BottomRightGapVisible
    {
        get => (bool)GetValue(BottomRightGapVisibleProperty);
        set => SetValue(BottomRightGapVisibleProperty, value);
    }

    public FramedChromeBorder()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 60 || h < 60 || StrokeBrush is null) return;

        double t = StrokeThickness;
        var pen = new Pen(StrokeBrush, t)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();

        // Outer inset concentric with Windows 11 outer rounded corners (8px).
        double left = 11.5;
        double top = 15.5;
        double right = w - 11.5;
        double bottom = h - 15.5;
        double r = Math.Min(FrameCornerRadius, Math.Min((right - left) * 0.25, (bottom - top) * 0.25));

        const double stubLength = 12.0; // short horizontal segment before top-left / after top-right / after bottom-right

        // Compute cutout positions along top edge.
        double tlStart = left + r + stubLength;
        double tlEnd = tlStart + Math.Max(0, TopLeftGapWidth);

        double trEnd = right - r - stubLength;
        double trStart = trEnd - Math.Max(0, TopRightGapWidth);

        // Compute cutout position along bottom edge.
        double brEnd = right - r - stubLength;
        double brStart = brEnd - Math.Max(0, BottomRightGapWidth);

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            // Left vertical edge + Top-left corner + top-left stub
            ctx.BeginFigure(new Point(left, bottom - r), false, false);
            ctx.LineTo(new Point(left, top + r), true, false);
            ctx.ArcTo(new Point(left + r, top), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);

            if (TopLeftGapVisible && TopLeftGapWidth > 4 && tlEnd < trStart - 16)
            {
                ctx.LineTo(new Point(tlStart, top), true, false);

                // Top middle segment between top-left and top-right cutouts
                ctx.BeginFigure(new Point(tlEnd, top), false, false);
                ctx.LineTo(new Point(trStart, top), true, false);
            }
            else
            {
                ctx.LineTo(new Point(trStart, top), true, false);
            }

            // Top-right stub + corner + Right vertical edge + Bottom-right corner
            ctx.BeginFigure(new Point(trEnd, top), false, false);
            ctx.LineTo(new Point(right - r, top), true, false);
            ctx.ArcTo(new Point(right, top + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(new Point(right, bottom - r), true, false);
            ctx.ArcTo(new Point(right - r, bottom), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);

            if (BottomRightGapVisible && BottomRightGapWidth > 4 && brStart > left + r + 24)
            {
                ctx.LineTo(new Point(brEnd, bottom), true, false);

                // Bottom segment from cutout back to bottom-left corner
                ctx.BeginFigure(new Point(brStart, bottom), false, false);
                ctx.LineTo(new Point(left + r, bottom), true, false);
            }
            else
            {
                ctx.LineTo(new Point(left + r, bottom), true, false);
            }

            ctx.ArcTo(new Point(left, bottom - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }
}
