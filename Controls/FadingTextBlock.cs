using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// Single-line text element that smoothly fades out its right edge with an alpha
/// gradient mask when text overflows, replacing harsh "..." ellipsis truncation.
/// Works cleanly over Acrylic, Dark, Light, and hover backgrounds.
/// </summary>
public sealed class FadingTextBlock : FrameworkElement
{
    private readonly TextBlock _textBlock;
    private double _fullWidth;
    private bool _hasMask;
    private double _lastWidth = -1.0;
    private double _lastFadeWidth = -1.0;

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(FadingTextBlock),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange,
                OnTextChanged));

    public static readonly DependencyProperty FadeWidthProperty =
        DependencyProperty.Register(
            nameof(FadeWidth), typeof(double), typeof(FadingTextBlock),
            new FrameworkPropertyMetadata(48.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner(typeof(FadingTextBlock));

    public static readonly DependencyProperty FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner(typeof(FadingTextBlock));

    public static readonly DependencyProperty FontWeightProperty =
        TextElement.FontWeightProperty.AddOwner(typeof(FadingTextBlock));

    public static readonly DependencyProperty ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(FadingTextBlock));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double FadeWidth
    {
        get => (double)GetValue(FadeWidthProperty);
        set => SetValue(FadeWidthProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontWeight FontWeight
    {
        get => (FontWeight)GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index)
        => index == 0 ? _textBlock : throw new ArgumentOutOfRangeException(nameof(index));

    public FadingTextBlock()
    {
        ClipToBounds = true;
        _textBlock = new TextBlock
        {
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.None,
            VerticalAlignment = VerticalAlignment.Center
        };
        AddVisualChild(_textBlock);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FadingTextBlock ftb)
        {
            ftb._textBlock.Text = e.NewValue as string ?? string.Empty;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Measure untruncated single-line width so we know accurately when overflow occurs.
        _textBlock.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        _fullWidth = _textBlock.DesiredSize.Width;

        double desiredWidth = double.IsInfinity(availableSize.Width)
            ? _fullWidth
            : Math.Min(_fullWidth, availableSize.Width);
        double desiredHeight = double.IsInfinity(availableSize.Height)
            ? _textBlock.DesiredSize.Height
            : Math.Min(_textBlock.DesiredSize.Height, availableSize.Height);

        return new Size(Math.Max(0.0, desiredWidth), Math.Max(0.0, desiredHeight));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _textBlock.Arrange(new Rect(0.0, 0.0, Math.Max(finalSize.Width, _fullWidth), finalSize.Height));

        bool overflows = finalSize.Width > 1.0 && _fullWidth > finalSize.Width + 0.5;
        if (!overflows)
        {
            if (_hasMask)
            {
                OpacityMask = null;
                _hasMask = false;
                _lastWidth = -1.0;
                _lastFadeWidth = -1.0;
            }
            return finalSize;
        }

        double effectiveFade = Math.Clamp(FadeWidth, 8.0, finalSize.Width * 0.85);
        if (!_hasMask || Math.Abs(finalSize.Width - _lastWidth) > 0.5 || Math.Abs(effectiveFade - _lastFadeWidth) > 0.5)
        {
            // Use Absolute mapping so the fade sits at the visible right edge (finalSize.Width),
            // never stretched across the unclipped _textBlock width off-screen.
            var mask = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(Math.Max(0.0, finalSize.Width - effectiveFade), 0.0),
                EndPoint = new Point(finalSize.Width, 0.0),
                GradientStops =
                [
                    new GradientStop(Colors.White, 0.0),
                    new GradientStop(Color.FromArgb(205, 255, 255, 255), 0.30),
                    new GradientStop(Color.FromArgb(90, 255, 255, 255), 0.68),
                    new GradientStop(Colors.Transparent, 1.0)
                ]
            };
            mask.Freeze();
            OpacityMask = mask;
            _hasMask = true;
            _lastWidth = finalSize.Width;
            _lastFadeWidth = effectiveFade;
        }

        return finalSize;
    }
}
