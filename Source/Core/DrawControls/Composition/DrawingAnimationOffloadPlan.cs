using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

[Flags]
public enum DrawingAnimationControlRequirements
{
    None = 0, PauseResume = 1, Seek = 2, SpeedRatio = 4, Position = 8, CompletionTask = 16, All = 31
}

public enum DrawingAnimationOffloadReason
{
    Convertible, ContentRequiresScene, PlaybackRequiresScene, TargetDisposed, InteractiveContent,
    SemanticContent, UnknownContent, LocalOrBinding, ActiveAnimation, LayoutProperty,
    UnmappedProperty, CustomPropertyBehavior, UnsupportedTimeline, MultipleKeyframes, InfiniteTimeline,
    CustomEasing, InitiallyPaused, DelayWithoutBackwardFill, PartialAlternateCycle, InvalidNativeValue,
    TransformPublicationRequired, NonAxisAlignedTransform, ReflectedTransform
}

/// <summary>Read-only per-declaration explanation, never a retained target or running lease.</summary>
public sealed class DrawingAnimationOffloadEntry
{
    public BindableProperty Property { get; }
    public DrawingAnimationOffloadReason Reason { get; }
    public string Explanation { get; }
    public DrawingTransformAnimationAnalysis? TransformAnalysis { get; }
    internal DrawingAnimationOffloadEntry(BindableProperty property, DrawingAnimationOffloadReason reason,
        DrawingTransformAnimationAnalysis? transform = null)
    { Property = property; Reason = reason; TransformAnalysis = transform;
        Explanation = property.Name + ": " + reason + (transform is null ? "" : "; " + transform.Explanation); }
}

/// <summary>Pure, explicit preparation of fixed-pixel decorative declarations. It does NOT change
/// style dispatch, capture pixels, move a control, overwrite bindings, or start any animation.
/// IsEligible means requests are representable, NOT that any native backend is available.</summary>
public sealed class DrawingAnimationOffloadPlan
{
    public IReadOnlyList<DrawingAnimationOffloadEntry> Entries { get; }
    /// <summary>Empty if ANY declaration fails. Partial groups must not be silently offloaded.</summary>
    public IReadOnlyList<IndependentDoubleAnimation> Requests { get; }
    /// <summary>Captured underlying model values. Set BEFORE native animation to preserve cancel/fill.
    /// A later model/style/binding change requires reanalysis, not reuse of these snapshots.</summary>
    public IReadOnlyList<IndependentCompositionBaseline> Baselines { get; }
    public bool IsEligible { get; }
    public string Explanation { get; }
    public IndependentCompositionAnimationFeatures RequiredFeatures { get; }
    private IndependentSpringAnimation? _spring;
    private DrawingAnimationOffloadPlan(DrawingAnimationOffloadEntry[] entries, IndependentDoubleAnimation[] requests, IndependentCompositionBaseline[] baselines,
        IndependentCompositionAnimationFeatures required)
    {
        Entries = Array.AsReadOnly(entries); IsEligible = entries.All(entry => entry.Reason == DrawingAnimationOffloadReason.Convertible);
        Requests = Array.AsReadOnly(IsEligible ? requests : Array.Empty<IndependentDoubleAnimation>());
        Baselines = Array.AsReadOnly(IsEligible ? baselines : Array.Empty<IndependentCompositionBaseline>());
        Explanation = IsEligible ? "All declarations are representable; negotiate a current native feature before publication." :
            entries.First(entry => entry.Reason != DrawingAnimationOffloadReason.Convertible).Explanation;
        RequiredFeatures = required;
    }

    public static DrawingAnimationOffloadPlan Analyze(IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingElement target, CompositionContentRequirements content,
        DrawingAnimationControlRequirements controls = DrawingAnimationControlRequirements.None)
        => Analyze(declarations, target, content, controls, false);
    internal static DrawingAnimationOffloadPlan Analyze(IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingElement target, CompositionContentRequirements content, DrawingAnimationControlRequirements controls, bool liveOpacity)
    {
        if (declarations is null) throw new ArgumentNullException(nameof(declarations));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (declarations.Count == 0) throw new ArgumentException("A complete declaration group is required.", nameof(declarations));
        if ((content & ~CompositionContentRequirements.All) != 0) throw new ArgumentOutOfRangeException(nameof(content));
        if ((controls & ~DrawingAnimationControlRequirements.All) != 0) throw new ArgumentOutOfRangeException(nameof(controls));
        var snapshot = new DrawingStyleAnimation[declarations.Count]; var properties = new HashSet<BindableProperty>();
        for (var i = 0; i < snapshot.Length; i++)
        {
            snapshot[i] = declarations[i] ?? throw new ArgumentException("Null declaration.", nameof(declarations));
            if (!properties.Add(snapshot[i].Property)) throw new ArgumentException("Duplicate declaration property.", nameof(declarations));
            snapshot[i].Property.ValidateOwner(target);
        }
        var common = target.IsDisposed ? DrawingAnimationOffloadReason.TargetDisposed :
            content != CompositionContentRequirements.None ? DrawingAnimationOffloadReason.ContentRequiresScene :
            (controls & ~DrawingAnimationControlRequirements.PauseResume) != 0 ? DrawingAnimationOffloadReason.PlaybackRequiresScene :
            CheckContent(target, liveOpacity);
        var entries = new DrawingAnimationOffloadEntry[snapshot.Length]; var requests = new IndependentDoubleAnimation[snapshot.Length];
        var baselines = new IndependentCompositionBaseline[snapshot.Length];
        for (var i = 0; i < snapshot.Length; i++)
        {
            var reason = common;
            DrawingTransformAnimationAnalysis? transform = null;
            if (reason == DrawingAnimationOffloadReason.Convertible) reason = Convert(snapshot[i], target, out requests[i], out baselines[i], out transform);
            entries[i] = new(snapshot[i].Property, reason, transform);
        }
        return new(entries, requests, baselines, (controls & DrawingAnimationControlRequirements.PauseResume) != 0 ?
            IndependentCompositionAnimationFeatures.PauseResume : IndependentCompositionAnimationFeatures.None) { _spring = snapshot.Length == 1 ? snapshot[0].SpringRequest : null };
    }

    /// <summary>Reuses native capability/readiness negotiation only after the ENTIRE group passed.
    /// Neither this plan nor the selection reserves pixels or observes later model changes.</summary>
    public IndependentCompositionSelection SelectBackend(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native = null, IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => SelectForSurface(independent, native, null, diagnostics);

    internal IndependentCompositionSelection SelectForSurface(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, RenderSurfaceInfo? surface, IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => IsEligible ? _spring is { } spring ? IndependentCompositionSelection.SelectSpring(independent, spring, surface) : IndependentCompositionSelection.SelectExact(independent, native, Requests, requiredFeatures: RequiredFeatures, diagnostics: diagnostics) :
            IndependentCompositionSelection.Shared(Explanation);

    private static DrawingAnimationOffloadReason CheckContent(DrawingElement target, bool liveOpacity)
    {
        // A hit-test-transparent root suppresses pointer traversal, but not keyboard focus or semantics.
        if (!liveOpacity && target.IsHitTestVisible) return DrawingAnimationOffloadReason.InteractiveContent;
        var stack = new Stack<IDrawingElement>(); var seen = new HashSet<IDrawingElement>(); stack.Push(target);
        while (stack.Count != 0)
        {
            var node = stack.Pop();
            if (!seen.Add(node) || seen.Count > 1024 || node is not DrawingElement element || node.IsDisposed)
                return DrawingAnimationOffloadReason.UnknownContent;
            if (!liveOpacity && element.Focusable) return DrawingAnimationOffloadReason.InteractiveContent;
            if (!liveOpacity && node is IDrawingSemanticElement) return DrawingAnimationOffloadReason.SemanticContent;
            if (node is ICompositionContentRequirementsProvider { CompositionRequirements: not CompositionContentRequirements.None })
                return DrawingAnimationOffloadReason.ContentRequiresScene;
            if (node is IDrawingContainer container)
            {
                if (container.Children.Count > 1024 - seen.Count - stack.Count) return DrawingAnimationOffloadReason.UnknownContent;
                foreach (var child in container.Children)
                {
                    if (child is null || seen.Count + stack.Count >= 1024) return DrawingAnimationOffloadReason.UnknownContent;
                    stack.Push(child);
                }
            }
        }
        return DrawingAnimationOffloadReason.Convertible;
    }

    private static DrawingAnimationOffloadReason Convert(DrawingStyleAnimation declaration, DrawingElement target, out IndependentDoubleAnimation request,
        out IndependentCompositionBaseline baseline, out DrawingTransformAnimationAnalysis? transform)
    {
        request = null!;
        baseline = null!;
        transform = null;
        var property = declaration.Property;
        if (declaration.ProjectionAngle is { } angle)
        {
            // The element's RenderTransformSource is normally local; the animated value lives on its Rotate3DTransform,
            // whose local values are the base. A binding or a running animation on the angle keeps the group shared.
            if (target.RenderTransformSource is not Rotate3DTransform projection) return DrawingAnimationOffloadReason.UnmappedProperty;
            if (projection.GetValueSourceWithoutAnimation(angle) == ValueSource.Binding) return DrawingAnimationOffloadReason.LocalOrBinding;
            if (projection.GetValueSource(angle) == ValueSource.Animation) return DrawingAnimationOffloadReason.ActiveAnimation;
            transform = DrawingTransformAnimationAnalysis.AnalyzeProjection(declaration);
            return transform.Reason;
        }
        if (target.GetValueSourceWithoutAnimation(property) is ValueSource.Local or ValueSource.Binding) return DrawingAnimationOffloadReason.LocalOrBinding;
        if (target.GetValueSource(property) == ValueSource.Animation) return DrawingAnimationOffloadReason.ActiveAnimation;
        var metadata = property.GetEffectiveMetadata(target.GetType());
        if ((property.Options & (BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsArrange |
            BindablePropertyOptions.AffectsParentMeasure | BindablePropertyOptions.AffectsParentArrange)) != 0) return DrawingAnimationOffloadReason.LayoutProperty;
        if (!ReferenceEquals(property, DrawingElement.OpacityProperty) && !ReferenceEquals(property, DrawingElement.RenderTransformProperty))
            return DrawingAnimationOffloadReason.UnmappedProperty;
        if (metadata.CoerceValue is not null || metadata.DefaultValueCreator is not null || !ReferenceEquals(metadata.ValidateValue, property.Metadata.ValidateValue) ||
            !ReferenceEquals(metadata.PropertyChanged, property.Metadata.PropertyChanged) || !ReferenceEquals(metadata.PropertyChanging, property.Metadata.PropertyChanging))
            return DrawingAnimationOffloadReason.CustomPropertyBehavior;
        if (ReferenceEquals(property, DrawingElement.RenderTransformProperty))
        {
            transform = DrawingTransformAnimationAnalysis.Analyze(declaration);
            // Scalar compatibility alone is not a native publication proof. Never emit partial requests.
            return transform.Reason;
        }
        if (declaration.SpringRequest is { } spring)
        {
            request = new(CompositionVisual.OpacityProperty, spring.DisplayValue(TimeSpan.Zero), spring.To, spring.TotalDuration);
            baseline = new(CompositionVisual.OpacityProperty, (double)target.GetValueWithoutAnimation(property)!);
            return DrawingAnimationOffloadReason.Convertible;
        }
        var timeline = declaration.IndependentTimeline;
        if (timeline is null) return DrawingAnimationOffloadReason.UnsupportedTimeline;
        if (timeline.Keyframes.Count != 2) return DrawingAnimationOffloadReason.MultipleKeyframes;
        var timing = timeline.Timing;
        if (timing.IsInfinite) return DrawingAnimationOffloadReason.InfiniteTimeline;
        // Do not sample an arbitrary curve to approximate it, or call application delegates during analysis.
        if (timing.EasingFunction is not null || timeline.Keyframes[1].Easing is not null) return DrawingAnimationOffloadReason.CustomEasing;
        if (declaration.StartsPaused) return DrawingAnimationOffloadReason.InitiallyPaused;
        if (timing.Delay > TimeSpan.Zero && (declaration.FillMode & DrawingAnimationFillMode.Backward) == 0)
            return DrawingAnimationOffloadReason.DelayWithoutBackwardFill;
        var iterations = timing.RepeatCount; var reverse = timing.AutoReverse;
        if (timing.IterationsPerLeg && reverse)
        {
            if (iterations == 1) reverse = false;
            else if (iterations % 2 != 0) return DrawingAnimationOffloadReason.PartialAlternateCycle;
            else iterations /= 2;
        }
        var easing = timing.Easing switch
        {
            DrawingEasing.EaseIn => CompositionEasing.EaseIn, DrawingEasing.EaseOut => CompositionEasing.EaseOut,
            DrawingEasing.EaseInOut => CompositionEasing.EaseInOut, _ => CompositionEasing.Linear
        };
        var from = timeline.Keyframes[0].Value; var to = timeline.Keyframes[1].Value;
        if (timing.ReverseDirection)
        {
            (from, to) = (to, from);
            easing = easing switch { CompositionEasing.EaseIn => CompositionEasing.EaseOut, CompositionEasing.EaseOut => CompositionEasing.EaseIn, _ => easing };
        }
        try
        {
            request = new(CompositionVisual.OpacityProperty, from, to, timing.Duration, easing, timing.Delay, iterations, reverse,
                (declaration.FillMode & DrawingAnimationFillMode.Forward) != 0);
            baseline = new(CompositionVisual.OpacityProperty, (double)target.GetValueWithoutAnimation(property)!);
        }
        catch (ArgumentException) { return DrawingAnimationOffloadReason.InvalidNativeValue; }
        catch (OverflowException) { return DrawingAnimationOffloadReason.InvalidNativeValue; }
        return DrawingAnimationOffloadReason.Convertible;
    }
}
