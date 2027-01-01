using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// Direct-manipulation seek bar matching wamp's minimalist pill track and rounded thumb.
/// Supports instant click-to-seek, smooth drag scrubbing, and hover feedback with zero layout shift.
/// </summary>
public sealed class SeekBarControl : FrameworkElement
{
    private const double TrackHeight = 6.0;
    private const double ThumbWidth = 9.0;
    private const double ThumbHeight = 18.0;
    private const double HalfThumb = ThumbWidth * 0.5;

    public static readonly DependencyProperty ProgressProperty =
        DependencyProperty.Register(
            nameof(Progress), typeof(double), typeof(SeekBarControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, null, CoerceProgress));

    public static readonly DependencyProperty TrackBrushProperty =
        DependencyProperty.Register(
            nameof(TrackBrush), typeof(Brush), typeof(SeekBarControl),
            new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillBrushProperty =
        DependencyProperty.Register(
            nameof(FillBrush), typeof(Brush), typeof(SeekBarControl),
            new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThumbBrushProperty =
        DependencyProperty.Register(
            nameof(ThumbBrush), typeof(Brush), typeof(SeekBarControl),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThumbBorderBrushProperty =
        DependencyProperty.Register(
            nameof(ThumbBorderBrush), typeof(Brush), typeof(SeekBarControl),
            new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public event EventHandler? SeekStarted;
    public event EventHandler<double>? SeekPreview;
    public event EventHandler<double>? SeekCommitted;

    private bool _isDragging;
    private bool _isHovering;

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush FillBrush
    {
        get => (Brush)GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public Brush ThumbBrush
    {
        get => (Brush)GetValue(ThumbBrushProperty);
        set => SetValue(ThumbBrushProperty, value);
    }

    public Brush ThumbBorderBrush
    {
        get => (Brush)GetValue(ThumbBorderBrushProperty);
        set => SetValue(ThumbBorderBrushProperty, value);
    }

    public SeekBarControl()
    {
        Cursor = Cursors.Hand;
        Focusable = false;
        SnapsToDevicePixels = true;
    }

    private static object CoerceProgress(DependencyObject d, object baseValue)
        => baseValue is double v && !double.IsNaN(v) && !double.IsInfinity(v)
            ? Math.Clamp(v, 0.0, 1.0)
            : 0.0;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= ThumbWidth || h <= 4) return;

        // Full-height transparent hit area so clicking anywhere along the bar is effortless.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double trackY = (h - TrackHeight) * 0.5;
        double trackRadius = TrackHeight * 0.5;
        double usableWidth = w - ThumbWidth;
        double thumbCenterX = HalfThumb + Progress * usableWidth;

        // Unfilled pill track.
        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(0, trackY, w, TrackHeight), trackRadius, trackRadius);

        // Filled left track up to thumb center.
        if (thumbCenterX > 0.5)
        {
            dc.DrawRoundedRectangle(FillBrush, null, new Rect(0, trackY, Math.Min(w, thumbCenterX), TrackHeight), trackRadius, trackRadius);
        }

        // Thumb drawn slightly larger around its center on hover/drag — zero layout shift.
        bool enlarged = _isHovering || _isDragging;
        double tw = enlarged ? 10.5 : ThumbWidth;
        double th = enlarged ? 20.0 : ThumbHeight;
        double tx = thumbCenterX - tw * 0.5;
        double ty = (h - th) * 0.5;

        Pen? borderPen = null;
        if (ThumbBorderBrush is not null && ThumbBorderBrush != Brushes.Transparent)
        {
            borderPen = new Pen(ThumbBorderBrush, 0.8);
            borderPen.Freeze();
        }

        dc.DrawRoundedRectangle(ThumbBrush, borderPen, new Rect(tx, ty, tw, th), 3.0, 3.0);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovering = true;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovering = false;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _isDragging = true;
        CaptureMouse();
        double p = PointToProgress(e.GetPosition(this).X);
        Progress = p;
        SeekStarted?.Invoke(this, EventArgs.Empty);
        SeekPreview?.Invoke(this, p);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_isDragging)
        {
            double p = PointToProgress(e.GetPosition(this).X);
            Progress = p;
            SeekPreview?.Invoke(this, p);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_isDragging)
        {
            double p = PointToProgress(e.GetPosition(this).X);
            Progress = p;
            _isDragging = false;
            ReleaseMouseCapture();
            SeekCommitted?.Invoke(this, p);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_isDragging)
        {
            _isDragging = false;
            InvalidateVisual();
        }
    }

    private double PointToProgress(double x)
    {
        double usableWidth = ActualWidth - ThumbWidth;
        if (usableWidth <= 0) return 0.0;
        return Math.Clamp((x - HalfThumb) / usableWidth, 0.0, 1.0);
    }
}
