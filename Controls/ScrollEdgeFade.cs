using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// Attached behavior that applies smooth alpha OpacityMask fades to the top and bottom
/// cutoff edges of scrollable containers (matching FadingTextBlock's curve).
/// </summary>
public static class ScrollEdgeFade
{
    public static readonly DependencyProperty FadeHeightProperty =
        DependencyProperty.RegisterAttached(
            "FadeHeight",
            typeof(double),
            typeof(ScrollEdgeFade),
            new PropertyMetadata(0.0, OnFadeHeightChanged));

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached(
            "State",
            typeof(FadeState),
            typeof(ScrollEdgeFade),
            new PropertyMetadata(null));

    private sealed class FadeState
    {
        public ScrollViewer? ScrollViewer;
        public FrameworkElement? Target;
        public double LastHeight = -1.0;
        public double LastTop = -1.0;
        public double LastBottom = -1.0;
        public bool HostHooked;
    }

    public static double GetFadeHeight(DependencyObject obj)
        => (double)obj.GetValue(FadeHeightProperty);

    public static void SetFadeHeight(DependencyObject obj, double value)
        => obj.SetValue(FadeHeightProperty, value);

    private static void OnFadeHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement host) return;

        var state = host.GetValue(StateProperty) as FadeState;
        if (state is null)
        {
            state = new FadeState();
            host.SetValue(StateProperty, state);
        }

        if (!state.HostHooked)
        {
            state.HostHooked = true;
            host.Loaded += OnHostLoaded;
            host.IsVisibleChanged += OnHostIsVisibleChanged;
        }

        if (host.IsLoaded)
        {
            AttachAndUpdate(host, state);
        }
    }

    private static void OnHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement host && host.GetValue(StateProperty) is FadeState state)
        {
            AttachAndUpdate(host, state);
        }
    }

    private static void OnHostIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is FrameworkElement host && host.IsVisible && host.GetValue(StateProperty) is FadeState state)
        {
            AttachAndUpdate(host, state);
        }
    }

    private static void AttachAndUpdate(FrameworkElement host, FadeState state)
    {
        if (state.ScrollViewer is null)
        {
            var sv = host as ScrollViewer ?? FindDescendant<ScrollViewer>(host);
            if (sv is null) return;

            state.ScrollViewer = sv;
            state.Target = sv.Template?.FindName("PART_ScrollContentPresenter", sv) as FrameworkElement ?? sv;
            sv.ScrollChanged += (_, _) => UpdateMask(host, state);
            sv.SizeChanged += (_, _) => UpdateMask(host, state);
        }

        UpdateMask(host, state);
    }

    private static void UpdateMask(FrameworkElement host, FadeState state)
    {
        var sv = state.ScrollViewer;
        if (sv is null) return;

        // Re-resolve template target if template wasn't applied on initial lookup.
        if (state.Target is null || ReferenceEquals(state.Target, sv))
        {
            if (sv.Template?.FindName("PART_ScrollContentPresenter", sv) is FrameworkElement presenter)
            {
                if (state.Target is not null && !ReferenceEquals(state.Target, presenter))
                {
                    state.Target.OpacityMask = null;
                }
                state.Target = presenter;
                state.LastHeight = -1.0;
            }
        }

        var target = state.Target ?? sv;
        double height = target.ActualHeight > 1.0 ? target.ActualHeight : sv.ActualHeight;
        double maxFade = Math.Max(0.0, GetFadeHeight(host));

        double topFade = 0.0;
        double bottomFade = 0.0;
        if (maxFade > 0.5 && sv.ScrollableHeight > 0.5)
        {
            if (sv.CanContentScroll)
            {
                topFade = sv.VerticalOffset > 0.001 ? maxFade : 0.0;
                bottomFade = (sv.ScrollableHeight - sv.VerticalOffset) > 0.001 ? maxFade : 0.0;
            }
            else
            {
                topFade = Math.Clamp(sv.VerticalOffset * 1.25, 0.0, maxFade);
                bottomFade = Math.Clamp((sv.ScrollableHeight - sv.VerticalOffset) * 1.25, 0.0, maxFade);
            }
        }

        if (Math.Abs(height - state.LastHeight) <= 0.5 &&
            Math.Abs(topFade - state.LastTop) <= 0.5 &&
            Math.Abs(bottomFade - state.LastBottom) <= 0.5)
        {
            return;
        }

        state.LastHeight = height;
        state.LastTop = topFade;
        state.LastBottom = bottomFade;
        target.OpacityMask = CreateMask(height, topFade, bottomFade);
    }

    public static LinearGradientBrush? CreateMask(double height, double topFade, double bottomFade)
    {
        if (height <= 2.0 || (topFade <= 0.5 && bottomFade <= 0.5))
        {
            return null;
        }

        topFade = Math.Max(0.0, topFade);
        bottomFade = Math.Max(0.0, bottomFade);

        double maxCombined = height * 0.48;
        double sum = topFade + bottomFade;
        if (sum > maxCombined && sum > 0.0)
        {
            double scale = maxCombined / sum;
            topFade *= scale;
            bottomFade *= scale;
        }

        var stops = new GradientStopCollection();

        if (topFade > 0.5)
        {
            double t = topFade / height;
            stops.Add(new GradientStop(Colors.Transparent, 0.0));
            stops.Add(new GradientStop(Color.FromArgb(90, 255, 255, 255), t * 0.32));
            stops.Add(new GradientStop(Color.FromArgb(205, 255, 255, 255), t * 0.70));
            stops.Add(new GradientStop(Colors.White, t));
        }
        else
        {
            stops.Add(new GradientStop(Colors.White, 0.0));
        }

        if (bottomFade > 0.5)
        {
            double bStart = 1.0 - (bottomFade / height);
            double bSpan = bottomFade / height;
            stops.Add(new GradientStop(Colors.White, bStart));
            stops.Add(new GradientStop(Color.FromArgb(205, 255, 255, 255), bStart + bSpan * 0.30));
            stops.Add(new GradientStop(Color.FromArgb(90, 255, 255, 255), bStart + bSpan * 0.68));
            stops.Add(new GradientStop(Colors.Transparent, 1.0));
        }
        else
        {
            stops.Add(new GradientStop(Colors.White, 1.0));
        }

        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0.0, 0.0),
            EndPoint = new Point(0.0, height),
            GradientStops = stops
        };
        brush.Freeze();
        return brush;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }
}
