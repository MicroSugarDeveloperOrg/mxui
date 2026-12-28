using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XYFocus: arrow-key (and gamepad / remote direction) focus navigation between drawing elements.
/// Explicit Left/Right/Up/Down targets win; otherwise the strategy picks the nearest focusable element in that direction.
/// Keys the focused element handles itself (a text box caret, a list selection) are not taken.</summary>
public static class DrawingXYFocus
{
    public static readonly BindableProperty<DrawingElement, XYFocusNavigationModes> NavigationModesProperty =
        BindableProperty<DrawingElement, XYFocusNavigationModes>.CreateAttached(typeof(DrawingXYFocus), "NavigationModes", XYFocusNavigationModes.Disabled,
            validateValue: static (_, value) => (value & ~XYFocusNavigationModes.Enabled) == 0, inherits: true);
    public static XYFocusNavigationModes GetNavigationModes(DrawingElement element) => element.GetValue(NavigationModesProperty);
    public static void SetNavigationModes(DrawingElement element, XYFocusNavigationModes value) => element.SetValue(NavigationModesProperty, value);

    public static readonly BindableProperty<DrawingElement, IDrawingElement?> LeftProperty = Target("XYFocusLeft");
    public static readonly BindableProperty<DrawingElement, IDrawingElement?> RightProperty = Target("XYFocusRight");
    public static readonly BindableProperty<DrawingElement, IDrawingElement?> UpProperty = Target("XYFocusUp");
    public static readonly BindableProperty<DrawingElement, IDrawingElement?> DownProperty = Target("XYFocusDown");
    public static IDrawingElement? GetLeft(DrawingElement element) => element.GetValue(LeftProperty);
    public static void SetLeft(DrawingElement element, IDrawingElement? value) => element.SetValue(LeftProperty, value);
    public static IDrawingElement? GetRight(DrawingElement element) => element.GetValue(RightProperty);
    public static void SetRight(DrawingElement element, IDrawingElement? value) => element.SetValue(RightProperty, value);
    public static IDrawingElement? GetUp(DrawingElement element) => element.GetValue(UpProperty);
    public static void SetUp(DrawingElement element, IDrawingElement? value) => element.SetValue(UpProperty, value);
    public static IDrawingElement? GetDown(DrawingElement element) => element.GetValue(DownProperty);
    public static void SetDown(DrawingElement element, IDrawingElement? value) => element.SetValue(DownProperty, value);

    public static readonly BindableProperty<DrawingElement, XYFocusNavigationStrategy> LeftNavigationStrategyProperty = Strategy("LeftNavigationStrategy");
    public static readonly BindableProperty<DrawingElement, XYFocusNavigationStrategy> RightNavigationStrategyProperty = Strategy("RightNavigationStrategy");
    public static readonly BindableProperty<DrawingElement, XYFocusNavigationStrategy> UpNavigationStrategyProperty = Strategy("UpNavigationStrategy");
    public static readonly BindableProperty<DrawingElement, XYFocusNavigationStrategy> DownNavigationStrategyProperty = Strategy("DownNavigationStrategy");
    public static XYFocusNavigationStrategy GetLeftNavigationStrategy(DrawingElement element) => element.GetValue(LeftNavigationStrategyProperty);
    public static void SetLeftNavigationStrategy(DrawingElement element, XYFocusNavigationStrategy value) => element.SetValue(LeftNavigationStrategyProperty, value);
    public static XYFocusNavigationStrategy GetRightNavigationStrategy(DrawingElement element) => element.GetValue(RightNavigationStrategyProperty);
    public static void SetRightNavigationStrategy(DrawingElement element, XYFocusNavigationStrategy value) => element.SetValue(RightNavigationStrategyProperty, value);
    public static XYFocusNavigationStrategy GetUpNavigationStrategy(DrawingElement element) => element.GetValue(UpNavigationStrategyProperty);
    public static void SetUpNavigationStrategy(DrawingElement element, XYFocusNavigationStrategy value) => element.SetValue(UpNavigationStrategyProperty, value);
    public static XYFocusNavigationStrategy GetDownNavigationStrategy(DrawingElement element) => element.GetValue(DownNavigationStrategyProperty);
    public static void SetDownNavigationStrategy(DrawingElement element, XYFocusNavigationStrategy value) => element.SetValue(DownNavigationStrategyProperty, value);

    /// <summary>Standard XYFocus.IsFocusEngagementEnabled: the element is one stop for directional navigation until engaged (Enter);
    /// while engaged, arrows move only among its descendants and Escape returns to it.</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsFocusEngagementEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingXYFocus), "IsFocusEngagementEnabled", false);
    public static bool GetIsFocusEngagementEnabled(DrawingElement element) => element.GetValue(IsFocusEngagementEnabledProperty);
    public static void SetIsFocusEngagementEnabled(DrawingElement element, bool value) => element.SetValue(IsFocusEngagementEnabledProperty, value);
    /// <summary>Standard XYFocus.IsFocusEngaged (two-way): whether the element currently holds directional navigation.</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsFocusEngagedProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingXYFocus), "IsFocusEngaged", false, defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (element, _, engaged) => { if (engaged) _engaged = new(element); });
    public static bool GetIsFocusEngaged(DrawingElement element) => element.GetValue(IsFocusEngagedProperty);
    public static void SetIsFocusEngaged(DrawingElement element, bool value) => element.SetValue(IsFocusEngagedProperty, value);

    // The most recently engaged element: focus moving outside it ends the engagement (as in the standard).
    private static WeakReference<DrawingElement>? _engaged;
    internal static void FocusCommitted(IDrawingElement focused)
    {
        if (_engaged is null || !_engaged.TryGetTarget(out var engaged)) return;
        if (ReferenceEquals(engaged, focused) || DrawingKeyboardNavigation.Within(focused, engaged)) return;
        _engaged = null;
        if (!engaged.IsDisposed) engaged.SetValue(IsFocusEngagedProperty, false);
    }

    /// <summary>The engaged element around (or at) <paramref name="focused"/>, if any.</summary>
    internal static DrawingElement? Engaged(IDrawingElement? focused)
    {
        for (var node = focused; node is not null; node = node.VisualParent)
            if (node is DrawingElement element && element.GetValue(IsFocusEngagedProperty)) return element;
        return null;
    }

    private static BindableProperty<DrawingElement, IDrawingElement?> Target(string name)
        => BindableProperty<DrawingElement, IDrawingElement?>.CreateAttached(typeof(DrawingXYFocus), name, null);
    private static BindableProperty<DrawingElement, XYFocusNavigationStrategy> Strategy(string name)
        => BindableProperty<DrawingElement, XYFocusNavigationStrategy>.CreateAttached(typeof(DrawingXYFocus), name, XYFocusNavigationStrategy.Auto,
            validateValue: static (_, value) => value is >= XYFocusNavigationStrategy.Auto and <= XYFocusNavigationStrategy.RectilinearDistance, inherits: true);

    /// <summary>The element to focus for an unhandled arrow key, or null to leave the key alone.</summary>
    internal static IDrawingElement? Next(IDrawingElement root, DrawingElement focused, Key key, IEnumerable<IDrawingElement> candidates)
    {
        if (focused.GetValue(NavigationModesProperty) == XYFocusNavigationModes.Disabled) return null;
        var (target, strategyProperty) = key switch
        {
            Key.Left => (LeftProperty, LeftNavigationStrategyProperty),
            Key.Right => (RightProperty, RightNavigationStrategyProperty),
            Key.Up => (UpProperty, UpNavigationStrategyProperty),
            Key.Down => (DownProperty, DownNavigationStrategyProperty),
            _ => default
        };
        if (target is null || strategyProperty is null) return null;
        if (focused.GetValue(target) is { IsDisposed: false } explicitTarget) return explicitTarget;
        // An engaged element keeps directional navigation among its descendants.
        if (Engaged(focused) is { } engaged) candidates = candidates.Where(candidate => DrawingKeyboardNavigation.Within(candidate, engaged));
        if (DrawingVisualGeometry.GetBounds(root, focused) is not { } from) return null;
        // From the engaged element itself, arrows enter it: measure from its leading edge in that direction.
        if (ReferenceEquals(Engaged(focused), focused))
            from = key switch
            {
                Key.Right => new Rect(from.Left, from.Top, 0, from.Height), Key.Left => new Rect(from.Right, from.Top, 0, from.Height),
                Key.Down => new Rect(from.Left, from.Top, from.Width, 0), _ => new Rect(from.Left, from.Bottom, from.Width, 0)
            };
        var strategy = focused.GetValue(strategyProperty);
        var horizontal = key is Key.Left or Key.Right;
        IDrawingElement? best = null, fallback = null;
        double bestScore = double.MaxValue, fallbackScore = double.MaxValue;
        foreach (var candidate in candidates)
        {
            if (ReferenceEquals(candidate, focused) || DrawingVisualGeometry.GetBounds(root, candidate) is not { } to || to.IsEmpty) continue;
            // Primary: the gap along the direction (the candidate must lie beyond the focused edge); across: center offset.
            var primary = key switch
            {
                Key.Right => to.Left - from.Right,
                Key.Left => from.Left - to.Right,
                Key.Down => to.Top - from.Bottom,
                _ => from.Top - to.Bottom
            };
            if (primary < -0.5) continue; // not in that direction
            primary = Math.Max(0, primary);
            var across = horizontal
                ? Math.Abs((to.Top + to.Bottom) / 2 - (from.Top + from.Bottom) / 2)
                : Math.Abs((to.Left + to.Right) / 2 - (from.Left + from.Right) / 2);
            var gapAcross = horizontal ? Gap(from.Top, from.Bottom, to.Top, to.Bottom) : Gap(from.Left, from.Right, to.Left, to.Right);
            var overlaps = gapAcross == 0 && (horizontal ? to.Top < from.Bottom && to.Bottom > from.Top : to.Left < from.Right && to.Right > from.Left);
            double score;
            if (strategy == XYFocusNavigationStrategy.RectilinearDistance) score = primary + gapAcross;
            else if (strategy == XYFocusNavigationStrategy.NavigationDirectionDistance) score = primary + across * 2;
            else if (overlaps) score = primary + across * 0.001;
            else
            {
                // Projection takes only overlapping candidates; Auto falls back to the direction distance.
                if (strategy == XYFocusNavigationStrategy.Auto && primary + across * 2 < fallbackScore) { fallback = candidate; fallbackScore = primary + across * 2; }
                continue;
            }
            if (score < bestScore) { best = candidate; bestScore = score; }
        }
        return best ?? fallback;
    }

    private static double Gap(double a0, double a1, double b0, double b1) => b1 < a0 ? a0 - b1 : b0 > a1 ? b0 - a1 : 0;
}
