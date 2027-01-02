using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Wamp.Controls;

/// <summary>
/// Attached behavior adding frame-rate independent exponential smooth wheel scrolling
/// to a ScrollViewer. Automatically unhooks CompositionTarget.Rendering once settled
/// so idle CPU stays at 0%.
/// </summary>
public static class SmoothScroll
{
    private const double WheelStepPixels = 86.0;
    private const double SmoothingRate = 14.5;
    private const double SettleEpsilon = 0.35;

    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(SmoothScroll),
            new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached(
            "State",
            typeof(ScrollState),
            typeof(SmoothScroll),
            new PropertyMetadata(null));

    private sealed class ScrollState
    {
        public readonly Stopwatch Clock = new();
        public double TargetOffset;
        public double LastFrameSeconds;
        public bool IsAnimating;
        public bool EventsHooked;
        public EventHandler? RenderHandler;
    }

    public static bool GetIsEnabled(DependencyObject obj)
        => (bool)obj.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject obj, bool value)
        => obj.SetValue(IsEnabledProperty, value);

    public static double ComputeNextTarget(double currentTarget, int wheelDelta, double scrollableHeight)
    {
        double maxOffset = Math.Max(0.0, scrollableHeight);
        return Math.Clamp(currentTarget - (wheelDelta / 120.0) * WheelStepPixels, 0.0, maxOffset);
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv) return;

        var state = sv.GetValue(StateProperty) as ScrollState;
        if ((bool)e.NewValue)
        {
            if (state is null)
            {
                state = new ScrollState();
                sv.SetValue(StateProperty, state);
            }

            if (!state.EventsHooked)
            {
                state.EventsHooked = true;
                sv.PreviewMouseWheel += OnPreviewMouseWheel;
                sv.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
                sv.IsVisibleChanged += OnIsVisibleChanged;
                sv.Unloaded += OnUnloaded;
            }
        }
        else if (state is not null)
        {
            StopAnimation(sv, state);
            if (state.EventsHooked)
            {
                state.EventsHooked = false;
                sv.PreviewMouseWheel -= OnPreviewMouseWheel;
                sv.PreviewMouseLeftButtonDown -= OnPreviewMouseLeftButtonDown;
                sv.IsVisibleChanged -= OnIsVisibleChanged;
                sv.Unloaded -= OnUnloaded;
            }
        }
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer sv || sv.GetValue(StateProperty) is not ScrollState state)
            return;

        if (sv.ScrollableHeight <= 0.5)
            return;

        if (e.OriginalSource is DependencyObject src && IsInsideOpenComboBox(src))
            return;

        e.Handled = true;

        if (!state.IsAnimating)
        {
            state.TargetOffset = sv.VerticalOffset;
        }

        state.TargetOffset = ComputeNextTarget(state.TargetOffset, e.Delta, sv.ScrollableHeight);
        StartAnimation(sv, state);
    }

    private static void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ScrollViewer sv || sv.GetValue(StateProperty) is not ScrollState state)
            return;

        if (e.OriginalSource is DependencyObject src && IsInsideScrollBar(src))
        {
            StopAnimation(sv, state);
        }
    }

    private static void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is ScrollViewer sv && !sv.IsVisible && sv.GetValue(StateProperty) is ScrollState state)
        {
            StopAnimation(sv, state);
        }
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv && sv.GetValue(StateProperty) is ScrollState state)
        {
            StopAnimation(sv, state);
        }
    }

    private static void StartAnimation(ScrollViewer sv, ScrollState state)
    {
        if (state.IsAnimating) return;

        state.RenderHandler ??= (_, _) => OnRenderTick(sv, state);
        state.Clock.Restart();
        state.LastFrameSeconds = 0.0;
        state.IsAnimating = true;
        CompositionTarget.Rendering += state.RenderHandler;
    }

    private static void StopAnimation(ScrollViewer sv, ScrollState state)
    {
        if (!state.IsAnimating) return;

        if (state.RenderHandler is not null)
        {
            CompositionTarget.Rendering -= state.RenderHandler;
        }
        state.IsAnimating = false;
        state.Clock.Stop();
        state.TargetOffset = sv.VerticalOffset;
    }

    private static void OnRenderTick(ScrollViewer sv, ScrollState state)
    {
        if (!sv.IsVisible || sv.ScrollableHeight <= 0.5)
        {
            StopAnimation(sv, state);
            return;
        }

        double now = state.Clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - state.LastFrameSeconds, 0.001, 0.05);
        state.LastFrameSeconds = now;

        double target = Math.Clamp(state.TargetOffset, 0.0, sv.ScrollableHeight);
        double current = sv.VerticalOffset;
        double diff = target - current;

        if (Math.Abs(diff) < SettleEpsilon)
        {
            sv.ScrollToVerticalOffset(target);
            StopAnimation(sv, state);
            return;
        }

        double alpha = 1.0 - Math.Exp(-SmoothingRate * dt);
        sv.ScrollToVerticalOffset(current + diff * alpha);
    }

    private static bool IsInsideOpenComboBox(DependencyObject element)
    {
        DependencyObject? curr = element;
        while (curr is not null)
        {
            if (curr is ComboBox cb && cb.IsDropDownOpen) return true;
            curr = VisualTreeHelper.GetParent(curr);
        }
        return false;
    }

    private static bool IsInsideScrollBar(DependencyObject element)
    {
        DependencyObject? curr = element;
        while (curr is not null)
        {
            if (curr is ScrollBar) return true;
            curr = VisualTreeHelper.GetParent(curr);
        }
        return false;
    }
}
