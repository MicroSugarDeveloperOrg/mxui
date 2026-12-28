using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingCompositionCacheMode { Commands, None }

/// <summary>Declarative animation scheduling, independent of the selected software/GPU drawing backend.</summary>
public enum DrawingAnimationMode { Shared, Auto, IndependentRequired }

/// <summary>Exact preserves rerasterized pixels. CachedPixels explicitly allows platform texture
/// filtering of a capture at the current DPI, within 0.5..2 times that capture's scale.</summary>
public enum DrawingAnimationRasterization { Exact, CachedPixels }

/// <summary>Opt-in lightweight presentation handles. No native handler, layout or DataContext is introduced.</summary>
public static class DrawingComposition
{
    public static readonly BindableProperty<DrawingElement, DrawingAnimationRasterization> RasterizationProperty =
        BindableProperty<DrawingElement, DrawingAnimationRasterization>.CreateAttached("Rasterization", DrawingAnimationRasterization.Exact,
            validateValue: static (_, value) => value is DrawingAnimationRasterization.Exact or DrawingAnimationRasterization.CachedPixels,
            propertyChanged: static (element, _, _) => RefreshAnimationPolicy(element));
    public static DrawingAnimationRasterization GetRasterization(DrawingElement element) => element.GetValue(RasterizationProperty);
    public static void SetRasterization(DrawingElement element, DrawingAnimationRasterization value) => element.SetValue(RasterizationProperty, value);
    /// <summary>Not inherited. Shared preserves existing playback; Auto negotiates a complete
    /// group that plays longer than 0.3 seconds and keeps shorter ones shared; IndependentRequired rejects unsupported groups without UI-thread playback.
    /// Explicit values take precedence over the legacy PreferNativeStyleAnimations switch.</summary>
    public static readonly BindableProperty<DrawingElement, DrawingAnimationMode> AnimationModeProperty =
        BindableProperty<DrawingElement, DrawingAnimationMode>.CreateAttached("AnimationMode", DrawingAnimationMode.Shared,
            validateValue: static (_, value) => value is DrawingAnimationMode.Shared or DrawingAnimationMode.Auto or DrawingAnimationMode.IndependentRequired,
            propertyChanged: static (element, _, _) => RefreshAnimationPolicy(element));
    public static DrawingAnimationMode GetAnimationMode(DrawingElement element)
        => element.GetValueSource(AnimationModeProperty) != ValueSource.Default ? element.GetValue(AnimationModeProperty) :
            GetPreferNativeStyleAnimations(element) ? DrawingAnimationMode.Auto : DrawingAnimationMode.Shared;
    public static void SetAnimationMode(DrawingElement element, DrawingAnimationMode value)
    {
        element.SetValue(AnimationModeProperty, value);
        // An explicit Shared equal to the default can still override legacy Auto.
        RefreshAnimationPolicy(element);
    }
    private static void RefreshAnimationPolicy(DrawingElement element)
    {
        if (element is DrawingControl control && DrawingStyleCascade.TryGet(control, out var cascade)) cascade!.Refresh();
    }
    internal static DrawingDecorationMode DecorationMode(DrawingAnimationMode mode) => mode switch
    {
        DrawingAnimationMode.Shared => DrawingDecorationMode.SharedOnly,
        DrawingAnimationMode.IndependentRequired => DrawingDecorationMode.RequireIndependent,
        DrawingAnimationMode.Auto => DrawingDecorationMode.PreferNative,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };
    /// <summary>False by default. Only a newly activated, wholly representable style-animation
    /// group on a fixed noninteractive subtree may use native snapshot dispatch. Not inherited.
    /// Existing shared playback is never restarted merely to acquire a native slot.</summary>
    public static readonly BindableProperty<DrawingElement, bool> PreferNativeStyleAnimationsProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("PreferNativeStyleAnimations", false,
            propertyChanged: static (element, _, _) => RefreshAnimationPolicy(element));
    public static bool GetPreferNativeStyleAnimations(DrawingElement element) => element.GetValue(PreferNativeStyleAnimationsProperty);
    public static void SetPreferNativeStyleAnimations(DrawingElement element, bool value) => element.SetValue(PreferNativeStyleAnimationsProperty, value);
    /// <summary>A read-only diagnostic snapshot; applications do not own dispatch handles.</summary>
    public static DrawingStyleAnimationDispatchInfo? GetStyleAnimationDispatch(DrawingControl element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return DrawingStyleCascade.TryGet(element, out var cascade) ? cascade!.StyleDispatchInfo : null;
    }
    /// <summary>Read native input geometry without creating a publication. Source identifies
    /// the backend's submission/presentation observation; it is not a scanout fence.</summary>
    public static IndependentCompositionPresentation? GetPresentedGeometry(DrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return element.VisualRoot is DrawingScene scene ? scene.Decorations.ReadPresentation(element) : null;
    }
    public static DrawingStyleAnimationDispatchInfo? GetTransitionDispatch(DrawingElement element, BindableProperty property)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(element);
        return (element.VisualRoot as DrawingScene)?.Animations.GetTransitionDispatch(element, property);
    }
    public static readonly BindableProperty<DrawingElement, DrawingCompositionCacheMode> CacheModeProperty =
        BindableProperty<DrawingElement, DrawingCompositionCacheMode>.CreateAttached("CacheMode", DrawingCompositionCacheMode.Commands,
            validateValue: static (_, value) => value is DrawingCompositionCacheMode.Commands or DrawingCompositionCacheMode.None,
            options: BindablePropertyOptions.AffectsRender);
    public static DrawingCompositionCacheMode GetCacheMode(DrawingElement element)
        => element.GetValue(CacheModeProperty);
    public static void SetCacheMode(DrawingElement element, DrawingCompositionCacheMode value)
        => element.SetValue(CacheModeProperty, value);
    // Retain the original overloads while allowing interface-only participants and hosts.
    public static CompositionAnimationHandle StartAnimation(DrawingElement element, CompositionProperty<double> property,
        DrawingDoubleTimeline timeline, bool holdFinalValue = false)
        => StartAnimation((IDrawingElement)element, property, timeline, holdFinalValue);
    public static CompositionContainerVisual GetElementVisual(DrawingElement element) => GetElementVisual((IDrawingElement)element);
    public static CompositionContainerVisual? TryGetElementVisual(DrawingElement element) => TryGetElementVisual((IDrawingElement)element);
    public static void SetChildVisual(DrawingElement element, CompositionVisual? child) => SetChildVisual((IDrawingElement)element, child);
    /// <summary>Use an existing statically generated drawing timeline for a presentation token.
    /// This does not offload layout or change binding/animation-provider priority.</summary>
    public static CompositionAnimationHandle StartAnimation(IDrawingElement element, CompositionProperty<double> property,
        DrawingDoubleTimeline timeline, bool holdFinalValue = false)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        var visual = GetElementVisual(element);
        using var animation = visual.Compositor.CreateDoubleKeyFrameAnimation();
        animation.Duration = timeline.Duration; animation.Delay = timeline.Delay;
        animation.IterationCount = timeline.RepeatCount; animation.AutoReverse = timeline.AutoReverse;
        animation.HoldFinalValue = holdFinalValue; animation.Easing = timeline.Easing switch
        {
            DrawingEasing.EaseIn => CompositionEasing.EaseIn,
            DrawingEasing.EaseOut => CompositionEasing.EaseOut,
            DrawingEasing.EaseInOut => CompositionEasing.EaseInOut,
            _ => CompositionEasing.Linear
        };
        animation.InsertKeyFrame(0, timeline.From); animation.InsertKeyFrame(1, timeline.To);
        return visual.StartAnimation(property, animation);
    }
    public static CompositionContainerVisual GetElementVisual(IDrawingElement element)
        => TryGetElementVisual(element) ?? throw new InvalidOperationException("The element must be mounted in a rendering composition host.");
    public static CompositionContainerVisual? TryGetElementVisual(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) return null;
        for (IDrawingElement? current = element; current is not null; current = current.VisualParent)
            if (current is IDrawingCompositionHost scene) return scene.GetCompositionVisual(element);
        return null;
    }
    /// <summary>Noninteractive decorative visuals. Caller owns them; only one child slot is allowed.</summary>
    public static void SetChildVisual(IDrawingElement element, CompositionVisual? child)
    {
        var visual = GetElementVisual(element);
        if (child is not null)
        {
            child.CheckPublicAccess();
            if (!ReferenceEquals(child.Compositor, visual.Compositor)) throw new InvalidOperationException("Child visual belongs to another scene generation.");
            if (child.Parent is not null && !ReferenceEquals(child.Parent, visual)) throw new InvalidOperationException("Child visual already has a parent.");
            for (CompositionVisual? current = visual; current is not null; current = current.Parent)
                if (ReferenceEquals(current, child)) throw new InvalidOperationException("Composition cycle.");
        }
        using var update = visual.Compositor.BeginUpdate();
        visual.Children.Clear();
        if (child is not null) visual.Children.Add(child);
    }
}
