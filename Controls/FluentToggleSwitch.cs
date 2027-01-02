using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Wamp.Controls;

/// <summary>
/// Fluent-style animated toggle switch with adjacent On/Off label,
/// styled consistently with wamp's theme tokens.
/// </summary>
public sealed class FluentToggleSwitch : Control
{
    public static readonly DependencyProperty IsOnProperty =
        DependencyProperty.Register(
            nameof(IsOn), typeof(bool), typeof(FluentToggleSwitch),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnIsOnChanged));

    public event EventHandler<bool>? Toggled;

    private Border? _track;
    private Border? _thumb;
    private TranslateTransform? _thumbTranslate;
    private ScaleTransform? _thumbScale;
    private TextBlock? _stateLabel;
    private bool _isPressed;

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    public FluentToggleSwitch()
    {
        Cursor = Cursors.Hand;
        Focusable = true;
        Template = BuildTemplate();
        Loaded += (_, _) => UpdateVisualState(animate: false);
        MouseEnter += (_, _) => UpdateVisualState(animate: true);
        MouseLeave += (_, _) =>
        {
            _isPressed = false;
            UpdateVisualState(animate: true);
        };
        MouseLeftButtonDown += (_, _) =>
        {
            _isPressed = true;
            UpdateVisualState(animate: true);
        };
    }

    private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FluentToggleSwitch sw)
        {
            sw.UpdateVisualState(animate: sw.IsLoaded);
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _track = GetTemplateChild("PART_Track") as Border;
        _thumb = GetTemplateChild("PART_Thumb") as Border;
        _stateLabel = GetTemplateChild("PART_StateLabel") as TextBlock;

        if (_thumb is not null)
        {
            _thumbTranslate = new TranslateTransform();
            _thumbScale = new ScaleTransform(1.0, 1.0);
            var group = new TransformGroup();
            group.Children.Add(_thumbScale);
            group.Children.Add(_thumbTranslate);
            _thumb.RenderTransformOrigin = new Point(0.5, 0.5);
            _thumb.RenderTransform = group;
        }

        UpdateVisualState(animate: false);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _isPressed = false;
        Toggle();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Space or Key.Enter)
        {
            Toggle();
            e.Handled = true;
        }
    }

    private void Toggle()
    {
        IsOn = !IsOn;
        Toggled?.Invoke(this, IsOn);
    }

    private void UpdateVisualState(bool animate)
    {
        if (_stateLabel is not null)
        {
            _stateLabel.Text = IsOn ? "On" : "Off";
            _stateLabel.SetResourceReference(
                TextBlock.ForegroundProperty,
                IsMouseOver ? "TextPrimaryBrush" : "TextSecondaryBrush");
        }

        if (_track is not null)
        {
            if (IsOn)
            {
                _track.SetResourceReference(Border.BackgroundProperty, "ToggleOnTrackBrush");
                _track.SetResourceReference(Border.BorderBrushProperty, IsMouseOver ? "TextPrimaryBrush" : "ToggleOnBorderBrush");
            }
            else
            {
                _track.SetResourceReference(Border.BackgroundProperty, IsMouseOver ? "ButtonHoverBgBrush" : "ToggleOffTrackBrush");
                _track.SetResourceReference(Border.BorderBrushProperty, IsMouseOver ? "TextSecondaryBrush" : "ToggleOffBorderBrush");
            }
        }

        if (_thumb is not null)
        {
            _thumb.SetResourceReference(Border.BackgroundProperty, IsOn ? "ToggleOnThumbBrush" : "ToggleOffThumbBrush");
        }

        double targetX = IsOn ? 20.0 : 0.0;
        double targetScale = _isPressed ? 0.90 : (IsMouseOver ? 1.10 : 1.0);

        if (_thumbTranslate is not null)
        {
            if (animate)
            {
                var anim = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
                };
                _thumbTranslate.BeginAnimation(TranslateTransform.XProperty, anim);
            }
            else
            {
                _thumbTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                _thumbTranslate.X = targetX;
            }
        }

        if (_thumbScale is not null)
        {
            if (animate)
            {
                var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.50 };
                var sAnim = new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
                _thumbScale.BeginAnimation(ScaleTransform.ScaleXProperty, sAnim);
                _thumbScale.BeginAnimation(ScaleTransform.ScaleYProperty, sAnim);
            }
            else
            {
                _thumbScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _thumbScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _thumbScale.ScaleX = targetScale;
                _thumbScale.ScaleY = targetScale;
            }
        }
    }

    private static ControlTemplate BuildTemplate()
    {
        var template = new ControlTemplate(typeof(FluentToggleSwitch));

        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        panel.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        var label = new FrameworkElementFactory(typeof(TextBlock), "PART_StateLabel");
        label.SetValue(TextBlock.TextProperty, "Off");
        label.SetValue(TextBlock.FontSizeProperty, 12.5);
        label.SetValue(MarginProperty, new Thickness(0, 0, 10, 0));
        label.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        var track = new FrameworkElementFactory(typeof(Border), "PART_Track");
        track.SetValue(WidthProperty, 42.0);
        track.SetValue(HeightProperty, 22.0);
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(11.0));
        track.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
        track.SetValue(Border.PaddingProperty, new Thickness(3.0));
        track.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        var thumb = new FrameworkElementFactory(typeof(Border), "PART_Thumb");
        thumb.SetValue(WidthProperty, 14.0);
        thumb.SetValue(HeightProperty, 14.0);
        thumb.SetValue(Border.CornerRadiusProperty, new CornerRadius(7.0));
        thumb.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
        thumb.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        track.AppendChild(thumb);
        panel.AppendChild(label);
        panel.AppendChild(track);
        template.VisualTree = panel;
        return template;
    }
}
