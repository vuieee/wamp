using System.Windows;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// High-performance dual-layer vertical spectrum visualizer using DrawingContext.
/// Renders translucent ghost peak bars behind crisp gradient foreground bars.
/// </summary>
public sealed class SpectrumVisualizer : FrameworkElement
{
    public static readonly DependencyProperty TopColorProperty =
        DependencyProperty.Register(
            nameof(TopColor), typeof(Color), typeof(SpectrumVisualizer),
            new FrameworkPropertyMetadata(Color.FromRgb(251, 251, 255), OnThemeColorChanged));

    public static readonly DependencyProperty BottomColorProperty =
        DependencyProperty.Register(
            nameof(BottomColor), typeof(Color), typeof(SpectrumVisualizer),
            new FrameworkPropertyMetadata(Color.FromArgb(102, 160, 160, 170), OnThemeColorChanged));

    public static readonly DependencyProperty GhostColorProperty =
        DependencyProperty.Register(
            nameof(GhostColor), typeof(Color), typeof(SpectrumVisualizer),
            new FrameworkPropertyMetadata(Color.FromArgb(38, 255, 255, 255), OnThemeColorChanged));

    private float[] _bars = new float[48];
    private float[] _ghostBars = new float[48];
    private int _barCount = 48;
    private bool _showGhost = true;

    private LinearGradientBrush? _barBrush;
    private SolidColorBrush? _ghostBrush;
    private SolidColorBrush? _idleTickBrush;

    public Color TopColor
    {
        get => (Color)GetValue(TopColorProperty);
        set => SetValue(TopColorProperty, value);
    }

    public Color BottomColor
    {
        get => (Color)GetValue(BottomColorProperty);
        set => SetValue(BottomColorProperty, value);
    }

    public Color GhostColor
    {
        get => (Color)GetValue(GhostColorProperty);
        set => SetValue(GhostColorProperty, value);
    }

    public SpectrumVisualizer()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        IsHitTestVisible = false;
        RebuildBrushes();
    }

    private static void OnThemeColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SpectrumVisualizer viz)
        {
            viz.RebuildBrushes();
            viz.InvalidateVisual();
        }
    }

    private void RebuildBrushes()
    {
        var barBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            [
                new GradientStop(TopColor, 0.0),
                new GradientStop(BottomColor, 1.0)
            ]
        };
        barBrush.Freeze();
        _barBrush = barBrush;

        var ghostBrush = new SolidColorBrush(GhostColor);
        ghostBrush.Freeze();
        _ghostBrush = ghostBrush;

        var idleColor = Color.FromArgb(56, TopColor.R, TopColor.G, TopColor.B);
        var idleBrush = new SolidColorBrush(idleColor);
        idleBrush.Freeze();
        _idleTickBrush = idleBrush;
    }

    public void UpdateFrame(ReadOnlySpan<float> bars, ReadOnlySpan<float> ghostBars, int count, bool showGhost)
    {
        if (count <= 0) return;

        if (_bars.Length < count)
        {
            _bars = new float[count];
            _ghostBars = new float[count];
        }

        _barCount = count;
        _showGhost = showGhost;
        bars[..count].CopyTo(_bars);
        ghostBars[..count].CopyTo(_ghostBars);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10 || _barCount <= 0 || _barBrush is null || _ghostBrush is null || _idleTickBrush is null)
            return;

        int count = _barCount;
        double slotWidth = w / count;
        double gap = Math.Max(2.0, slotWidth * 0.44);
        double barWidth = Math.Max(2.0, slotWidth - gap);
        double cornerRadius = barWidth * 0.38;
        double maxBarHeight = h - 4.0;
        const double minTickHeight = 3.0;

        for (int i = 0; i < count; i++)
        {
            double x = i * slotWidth + gap * 0.5;
            double barVal = _bars[i];
            double ghostVal = _ghostBars[i];

            // Background ghost peak bar (taller, translucent, rounded top).
            if (_showGhost && ghostVal > 0.01)
            {
                double gh = Math.Max(minTickHeight, ghostVal * maxBarHeight);
                double gy = h - gh;
                dc.DrawRoundedRectangle(_ghostBrush, null, new Rect(x, gy, barWidth, gh), cornerRadius, cornerRadius * 0.65);
            }

            // Foreground active gradient bar.
            if (barVal > 0.008)
            {
                double bh = Math.Max(minTickHeight, barVal * maxBarHeight * 0.88);
                double by = h - bh;
                dc.DrawRoundedRectangle(_barBrush, null, new Rect(x, by, barWidth, bh), cornerRadius, cornerRadius * 0.65);
            }
            else
            {
                // Minimal subtle baseline tick when silent.
                dc.DrawRoundedRectangle(_idleTickBrush, null, new Rect(x, h - minTickHeight, barWidth, minTickHeight), cornerRadius, cornerRadius * 0.5);
            }
        }
    }
}
