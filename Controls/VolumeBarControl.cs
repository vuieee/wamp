using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// Interactive 10-bar pill volume meter matching the minimalist wamp design.
/// Supports click, drag-to-scrub, and mouse-wheel adjustment.
/// </summary>
public sealed class VolumeBarControl : FrameworkElement
{
    private const int BarCount = 10;

    public static readonly DependencyProperty VolumeProperty =
        DependencyProperty.Register(
            nameof(Volume), typeof(double), typeof(VolumeBarControl),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMutedProperty =
        DependencyProperty.Register(
            nameof(IsMuted), typeof(bool), typeof(VolumeBarControl),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ActiveBrushProperty =
        DependencyProperty.Register(
            nameof(ActiveBrush), typeof(Brush), typeof(VolumeBarControl),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender, OnActiveBrushChanged));

    public static readonly DependencyProperty InactiveBrushProperty =
        DependencyProperty.Register(
            nameof(InactiveBrush), typeof(Brush), typeof(VolumeBarControl),
            new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public event EventHandler<double>? VolumeChanged;

    private bool _isDragging;
    private int _hoverIndex = -1;
    private SolidColorBrush? _hoverPreviewBrush;

    private static void OnActiveBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is VolumeBarControl vbc)
        {
            vbc.RebuildHoverBrush();
        }
    }

    private void RebuildHoverBrush()
    {
        var color = ActiveBrush is SolidColorBrush scb
            ? Color.FromArgb(145, scb.Color.R, scb.Color.G, scb.Color.B)
            : Color.FromArgb(145, 200, 200, 210);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        _hoverPreviewBrush = brush;
    }

    public double Volume
    {
        get => (double)GetValue(VolumeProperty);
        set => SetValue(VolumeProperty, Math.Clamp(value, 0.0, 1.0));
    }

    public bool IsMuted
    {
        get => (bool)GetValue(IsMutedProperty);
        set => SetValue(IsMutedProperty, value);
    }

    public Brush ActiveBrush
    {
        get => (Brush)GetValue(ActiveBrushProperty);
        set => SetValue(ActiveBrushProperty, value);
    }

    public Brush InactiveBrush
    {
        get => (Brush)GetValue(InactiveBrushProperty);
        set => SetValue(InactiveBrushProperty, value);
    }

    public VolumeBarControl()
    {
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = true;
        ToolTip = "Volume (scroll or drag)";
        RebuildHoverBrush();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        // Invisible hit background so dragging between bars is seamless.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double slot = w / BarCount;
        double gap = Math.Max(2.0, slot * 0.36);
        double barWidth = Math.Max(2.5, slot - gap);
        double barHeight = Math.Min(h - 4.0, 13.0);
        double y = (h - barHeight) * 0.5;
        double activeCount = IsMuted ? 0.0 : Volume * BarCount;

        for (int i = 0; i < BarCount; i++)
        {
            double x = i * slot + gap * 0.5;
            bool filled = activeCount >= (i + 0.35);
            bool hovered = _hoverIndex >= 0 && i <= _hoverIndex;
            double drawHeight = hovered ? Math.Min(h - 2.0, barHeight + 2.0) : barHeight;
            double drawY = (h - drawHeight) * 0.5;

            Brush brush;
            if (filled)
            {
                brush = ActiveBrush;
            }
            else if (hovered && _hoverPreviewBrush is not null)
            {
                brush = _hoverPreviewBrush;
            }
            else
            {
                brush = InactiveBrush;
            }

            dc.DrawRoundedRectangle(brush, null, new Rect(x, drawY, barWidth, drawHeight), 1.4, 1.4);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _isDragging = true;
        CaptureMouse();
        SetFromPoint(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double x = e.GetPosition(this).X;
        int nextHover = ActualWidth > 0
            ? Math.Clamp((int)(x / ActualWidth * BarCount), 0, BarCount - 1)
            : -1;
        if (nextHover != _hoverIndex)
        {
            _hoverIndex = nextHover;
            InvalidateVisual();
        }

        if (_isDragging)
        {
            SetFromPoint(x);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_isDragging)
        {
            _isDragging = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double step = e.Delta > 0 ? 0.05 : -0.05;
        double next = Math.Clamp(Volume + step, 0.0, 1.0);
        Volume = next;
        VolumeChanged?.Invoke(this, next);
        e.Handled = true;
    }

    private void SetFromPoint(double x)
    {
        if (ActualWidth <= 0) return;
        double ratio = Math.Clamp(x / ActualWidth, 0.0, 1.0);
        // Snap cleanly to 0% or 100% near edges.
        if (ratio < 0.04) ratio = 0.0;
        else if (ratio > 0.96) ratio = 1.0;

        Volume = ratio;
        VolumeChanged?.Invoke(this, ratio);
    }
}
