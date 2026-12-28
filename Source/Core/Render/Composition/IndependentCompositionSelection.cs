namespace MicroSugar.Mxui.Rendering.Composition;

public enum IndependentCompositionRoute { Shared, Independent, NativeUiThread }

/// <summary>UI-thread preflight for a complete animation group. Does not publish pixels, mutate
/// the scene, poll readiness, retry or promise that a later native allocation succeeds.</summary>
public sealed class IndependentCompositionSelection
{
    private readonly IRenderSurfaceIndependentCompositionFeature? _independent;
    private readonly IRenderSurfaceNativeCompositionFeature? _native;
    private readonly IndependentDoubleAnimation[] _animations;
    private readonly bool _synchronized;
    private IndependentSpringAnimation? _spring;
    private double _scale;
    public IndependentCompositionRoute Route { get; }
    public string Reason { get; }
    public string? Backend => _independent?.Backend ?? _native?.Backend;
    private IndependentCompositionSelection(IndependentCompositionRoute route, string reason, IndependentDoubleAnimation[] animations,
        IRenderSurfaceIndependentCompositionFeature? independent = null, IRenderSurfaceNativeCompositionFeature? native = null, bool synchronized = false)
    { Route = route; Reason = reason; _animations = animations; _independent = independent; _native = native; _synchronized = synchronized; }

    /// <summary>Explicit shared-path decision made by a higher-level eligibility analyzer.
    /// No dummy native request or target is retained.</summary>
    public static IndependentCompositionSelection Shared(string reason)
        => new(IndependentCompositionRoute.Shared, reason ?? throw new ArgumentNullException(nameof(reason)), Array.Empty<IndependentDoubleAnimation>());

    public static IndependentCompositionSelection SelectSpring(IRenderSurfaceIndependentCompositionFeature? independent, IndependentSpringAnimation request)
        => SelectSpring(independent, request, null);

    internal static IndependentCompositionSelection SelectSpring(IRenderSurfaceIndependentCompositionFeature? independent, IndependentSpringAnimation request, RenderSurfaceInfo? surface)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (independent is null ||
            independent is IRenderSurfaceIndependentCompositionDiagnosticsFeature { IsReady: false } ||
            independent is IRenderSurfaceIndependentCompositionDiagnosticsFeature { RenderError: not null })
            return Shared("The selected renderer has no ready exact physical spring consumer.");
        if (independent is not IRenderSurfaceIndependentSpringFeature)
        {
            double scale = request.Property == CompositionVisual.OffsetXProperty ? surface?.ScaleX ?? 1 : surface?.ScaleY ?? 1;
            if (independent is not IIndependentCompositionCapabilitiesProvider provider ||
                provider.IndependentCapabilities.Execution == IndependentCompositionExecution.UiThread ||
                MotionTracks.Spring(request, scale) is not { } track ||
                !Supports(provider.IndependentCapabilities, new[] { track }, IndependentCompositionAnimationFeatures.PauseResume, true))
                return Shared("No compatible clock or spring exceeds the key frame budget.");
            return new(IndependentCompositionRoute.Independent, "Bounded spring on the platform clock.",
                new[] { track }, independent) { _spring = request, _scale = scale };
        }
        // The scalar request describes the baseline domain only; it is never used to
        // approximate the spring. TryStart invokes the physical consumer exclusively.
        var from = request.Property == CompositionVisual.OpacityProperty ? Math.Max(0, Math.Min(1, request.From)) : request.From;
        return new(IndependentCompositionRoute.Independent, "Exact physical spring on the selected renderer.",
            new[] { new IndependentDoubleAnimation(request.Property, from, request.To, request.TotalDuration) }, independent) { _spring = request };
    }

    public static IndependentCompositionSelection Select(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations,
        CompositionContentRequirements content = CompositionContentRequirements.None,
        IndependentCompositionAnimationFeatures requiredFeatures = IndependentCompositionAnimationFeatures.None,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => SelectCore(independent, native, animations, content, requiredFeatures, diagnostics, false);

    /// <summary>Declarative offload must preserve the shared easing curve. Ordinary Select keeps
    /// the existing direct native decoration semantics, including explicitly supported approximations.</summary>
    public static IndependentCompositionSelection SelectExact(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations,
        CompositionContentRequirements content = CompositionContentRequirements.None,
        IndependentCompositionAnimationFeatures requiredFeatures = IndependentCompositionAnimationFeatures.None,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => SelectCore(independent, native, animations, content, requiredFeatures, diagnostics, true);

    /// <summary>Exact pure-translation snapshot route. Both scalar curves AND the complete
    /// synchronization/coordinate/pixel contract must be explicitly declared by the feature.</summary>
    public static IndependentCompositionSelection SelectExactTranslationGroup(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations,
        IndependentCompositionAnimationFeatures requiredFeatures = IndependentCompositionAnimationFeatures.PauseResume,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => SelectCore(independent, native, animations, CompositionContentRequirements.None, requiredFeatures, diagnostics, true, true);

    /// <summary>Positive axis-aligned scale/translation, requiring separate scaling pixel proof.
    /// Scalar scale support alone never qualifies a shared subtree for this route.</summary>
    public static IndependentCompositionSelection SelectExactTransformGroup(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations,
        IndependentCompositionAnimationFeatures requiredFeatures = IndependentCompositionAnimationFeatures.PauseResume,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => SelectCore(independent, native, animations, CompositionContentRequirements.None, requiredFeatures, diagnostics, true, true, true);

    /// <summary>3D projection snapshot route: X / Y angle curves with fixed depth and center, translation and opacity.
    /// The feature must declare ExactProjection; scalar angle support alone never qualifies a subtree.</summary>
    public static IndependentCompositionSelection SelectExactProjectionGroup(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations,
        IndependentCompositionAnimationFeatures requiredFeatures = IndependentCompositionAnimationFeatures.PauseResume,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics = null)
        => SelectCore(independent, native, animations, CompositionContentRequirements.None, requiredFeatures, diagnostics, true, true, projection: true);

    /// <summary>Explicit texture transform policy: original-DPI pixels use the platform's texture
    /// filter. Timing and atomicity remain exact; this does not certify rerasterization equivalence.</summary>
    public static IndependentCompositionSelection SelectTextureTransformGroup(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations)
        => SelectCore(independent, native, animations, CompositionContentRequirements.None,
            IndependentCompositionAnimationFeatures.PauseResume, null, true, true, true, true);

    private static IndependentCompositionSelection SelectCore(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native, IReadOnlyList<IndependentDoubleAnimation> animations,
        CompositionContentRequirements content, IndependentCompositionAnimationFeatures requiredFeatures,
        IRenderSurfaceIndependentCompositionDiagnosticsFeature? diagnostics, bool exact, bool synchronized = false, bool scaling = false, bool texture = false,
        bool projection = false)
    {
        if (animations is null) throw new ArgumentNullException(nameof(animations));
        if (animations.Count == 0) throw new ArgumentException("An animation group is required.", nameof(animations));
        if ((content & ~CompositionContentRequirements.All) != 0) throw new ArgumentOutOfRangeException(nameof(content));
        if ((requiredFeatures & ~(IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames)) != 0) throw new ArgumentOutOfRangeException(nameof(requiredFeatures));
        var copy = new IndependentDoubleAnimation[animations.Count];
        var properties = new HashSet<CompositionProperty<double>>();
        for (var i = 0; i < copy.Length; i++)
        {
            copy[i] = animations[i] ?? throw new ArgumentException("Null animation.", nameof(animations));
            if (!properties.Add(copy[i].Property)) throw new ArgumentException("Duplicate property in an animation group.", nameof(animations));
        }
        if (content != CompositionContentRequirements.None)
            return new(IndependentCompositionRoute.Shared, "Input, semantics, layout or per-frame content requires the shared scene.", copy);
        if (synchronized && copy.Any(animation => !ReferenceEquals(animation.Property, CompositionVisual.OffsetXProperty) &&
            !ReferenceEquals(animation.Property, CompositionVisual.OffsetYProperty) && !ReferenceEquals(animation.Property, CompositionVisual.OpacityProperty) &&
            !(scaling && (ReferenceEquals(animation.Property, CompositionVisual.ScaleXProperty) || ReferenceEquals(animation.Property, CompositionVisual.ScaleYProperty))) &&
            !(projection && IndependentCompositionProjection.IsProjectionProperty(animation.Property))))
            return Shared("Only exact translation/opacity groups are supported; scale needs separate raster equivalence.");
        if (!projection && copy.Any(animation => IndependentCompositionProjection.IsProjectionProperty(animation.Property)))
            return Shared("3D projection curves require the synchronized projection group route.");
        diagnostics ??= independent as IRenderSurfaceIndependentCompositionDiagnosticsFeature;
        var reason = diagnostics?.RenderError is { } error ? "Independent initialization failed: " + error.Message :
            diagnostics is { IsReady: false } ? "Independent target is not ready." : exact ?
                "No declared compatible feature preserving the shared easing curve." : "No declared compatible independent feature.";
        if (diagnostics is null || diagnostics.IsReady && diagnostics.RenderError is null)
        {
            var caps = (independent as IIndependentCompositionCapabilitiesProvider)?.IndependentCapabilities;
            if (caps is not null && caps.Execution != IndependentCompositionExecution.UiThread && Supports(caps, copy, requiredFeatures, exact) &&
                (!synchronized || SupportsTransformGroup(independent, scaling, texture, projection)))
                return new(IndependentCompositionRoute.Independent, texture ? "Synchronized cached-pixel transform; platform texture filtering, not rerasterization equivalence." : "Declared independent decorative animation.", copy, independent, synchronized: synchronized);
        }
        var nativeCaps = (native as IIndependentCompositionCapabilitiesProvider)?.IndependentCapabilities;
        var nativeDiagnostics = native as IRenderSurfaceIndependentCompositionDiagnosticsFeature;
        if ((nativeDiagnostics is null || nativeDiagnostics.IsReady && nativeDiagnostics.RenderError is null) &&
            nativeCaps is not null && nativeCaps.Execution == IndependentCompositionExecution.UiThread && Supports(nativeCaps, copy, requiredFeatures, exact) &&
            (!synchronized || SupportsTransformGroup(native, scaling, texture, projection)))
            return new(IndependentCompositionRoute.NativeUiThread, reason + " Using a native UI-thread decoration, not independent offload.", copy, native: native, synchronized: synchronized);
        if (nativeDiagnostics?.RenderError is { } nativeError) reason += " Native initialization failed: " + nativeError.Message;
        else if (nativeDiagnostics is { IsReady: false }) reason += " Native target is not ready.";
        if (projection) reason += " ProjectiveTransform: an exact synchronized projection group is not declared.";
        else if (synchronized) reason += texture ? " Texture transform requires the complete synchronized group/coordinate contract." : scaling ? " TransformPublicationRequired: exact synchronized scale/translation pixels are not declared." :
            " TransformPublicationRequired: exact synchronized translation group/coordinates/pixels are not declared.";
        return new(IndependentCompositionRoute.Shared, reason + " Use the shared scene clock.", copy);
    }
    private static bool SupportsTransformGroup(object? feature, bool scaling, bool texture = false, bool projection = false)
    {
        var required = projection ? IndependentCompositionGroupGuarantees.ExactProjection : texture ? TransformTiming : scaling ? IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform : IndependentCompositionGroupGuarantees.ExactTranslation;
        return feature is IIndependentCompositionGroupCapabilitiesProvider group && (group.GroupGuarantees & required) == required;
    }
    // Cached pixels waive only raster equivalence, never timing, coordinate origin or restoration.
    // Keep this mask separate from ExactTranslation/ExactAxisAlignedTransform.
    private static IndependentCompositionGroupGuarantees TransformTiming =>
        IndependentCompositionGroupGuarantees.CommonTimeOrigin | IndependentCompositionGroupGuarantees.AtomicStart |
        IndependentCompositionGroupGuarantees.AtomicPauseResume | IndependentCompositionGroupGuarantees.AtomicCancelAndRestore |
        IndependentCompositionGroupGuarantees.LayerLocalTopLeft;
    private static bool Supports(IndependentCompositionCapabilities caps, IndependentDoubleAnimation[] animations,
        IndependentCompositionAnimationFeatures required, bool exact)
    {
        if ((caps.AnimationFeatures & required) != required) return false;
        foreach (var animation in animations) if (!(exact ? caps.SupportsExact(animation) : caps.Supports(animation))) return false;
        return true;
    }

    /// <summary>Transactional publication/start: partial groups are fully released on failure.
    /// False tells the caller to run its own shared fallback; this API never animates a control.
    /// Failure preserves publication/start and cleanup errors. Call on the feature's UI thread.</summary>
    public bool TryStart(Rect bounds, Action<IDrawingContext> painter, out IndependentCompositionPlayback? playback, out Exception? failure)
        => TryStart(bounds, painter, Array.Empty<IndependentCompositionBaseline>(), out playback, out failure);

    /// <summary>Publish a group with explicit model baselines BEFORE starting native playback.
    /// Caller must exclude the animated opacity from its published pixels to avoid applying it twice.</summary>
    public bool TryStart(Rect bounds, Action<IDrawingContext> painter, IReadOnlyList<IndependentCompositionBaseline> baselines,
        out IndependentCompositionPlayback? playback, out Exception? failure)
    {
        if (painter is null) throw new ArgumentNullException(nameof(painter));
        if (baselines is null) throw new ArgumentNullException(nameof(baselines));
        playback = null; failure = null;
        if (Route == IndependentCompositionRoute.Shared) return false;
        var values = new IndependentCompositionBaseline[baselines.Count]; var properties = new HashSet<CompositionProperty<double>>();
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = baselines[i] ?? throw new ArgumentException("Null baseline.", nameof(baselines));
            if (!properties.Add(values[i].Property) || !_animations.Any(animation => ReferenceEquals(animation.Property, values[i].Property)))
                throw new ArgumentException("Baselines must have unique properties from the negotiated animation group.", nameof(baselines));
        }
        var groupRequest = _synchronized ? new IndependentCompositionAnimationGroup(_animations, values) : null;
        IIndependentCompositionLayer? layer = null;
        var handles = new List<IIndependentCompositionAnimation>();
        try
        {
            layer = _independent is not null ? _independent.CreateLayer(bounds, painter) : _native!.CreateLayer(bounds, painter);
            if (_spring is { } spring)
            {
                foreach (var baseline in values) layer.SetValue(baseline.Property, baseline.Value);
                handles.Add(_independent is IRenderSurfaceIndependentSpringFeature exact ? exact.StartSpring(layer, spring) :
                    layer is IDeferredMotionLayer deferred ? deferred.StartDeferred(spring, _scale) :
                    new ClockSpring(layer, spring, _scale, _animations[0]));
            }
            else if (_synchronized)
            {
                var grouped = layer as IIndependentCompositionGroupLayer ?? throw new NotSupportedException("The layer did not implement its declared synchronized group operation.");
                handles.Add(grouped.StartAnimationGroup(groupRequest!) ?? throw new InvalidOperationException("The backend returned no group handle."));
            }
            else
            {
                foreach (var baseline in values) layer.SetValue(baseline.Property, baseline.Value);
                foreach (var animation in _animations) handles.Add(layer.StartAnimation(animation));
            }
            if (layer.IsDisposed) throw new ObjectDisposedException(nameof(IIndependentCompositionLayer));
            playback = new(layer, handles, _synchronized); return true;
        }
        catch (Exception error)
        {
            var errors = new List<Exception> { error };
            IndependentCompositionPlayback.Release(layer, handles, errors);
            failure = errors.Count == 1 ? error : new AggregateException(errors); return false;
        }
    }
}

/// <summary>Owns one published layer and its animation group, including held terminal values.
/// Native hide/unload/DPI invalidation makes IsDisposed true; caller must select and republish.
/// No host subscriptions, captured painter or per-frame callbacks are retained here.</summary>
public sealed class IndependentCompositionPlayback : IDisposable
{
    private IIndependentCompositionLayer? _layer;
    private readonly List<IIndependentCompositionAnimation> _animations;
    private readonly bool _synchronized;
    private bool _completed;
    public bool IsDisposed => _layer is null || _layer.IsDisposed;
    internal bool CanUpdateContent => _layer is IIndependentCompositionMutableContentLayer;
    internal long ContentVersion => (_layer as IIndependentCompositionContentVersionLayer)?.ContentVersion ?? 0;
    internal MicroSugar.Mxui.Animations.SpringMotionSample? SpringState => _animations.OfType<IIndependentSpringStateAnimation>().SingleOrDefault()?.CurrentState;
    internal TimeSpan? SpringDelay => _animations.OfType<IIndependentSpringStateAnimation>().SingleOrDefault()?.RemainingDelay;
    internal void RetargetSpring(double target) { Check(); (_animations.OfType<IIndependentSpringAnimation>().SingleOrDefault() ?? throw new NotSupportedException("No physical spring owns this playback.")).Retarget(target); _completed = false; }
    internal bool CanReadPresentedTransform => _layer is IIndependentCompositionPresentedInputCapabilities { SupportsPresentedTransforms: true };
    internal bool CanReadPresentedProjection => _layer is IIndependentCompositionPresentedProjectionCapabilities { SupportsPresentedProjections: true };
    internal bool TryGetPresentation(out IndependentCompositionPresentation presentation)
    {
        if (!IsDisposed && _layer is IIndependentCompositionPresentationLayer source) return source.TryGetPresentation(out presentation);
        presentation = default; return false;
    }
    internal bool CanRasterizeContent => _layer is IIndependentCompositionRasterizationLayer;
    internal Point? RasterScale => (_layer as IIndependentCompositionRasterizationLayer)?.RasterScale;
    internal void RasterizeContent(Point scale, Action<IDrawingContext> painter)
    {
        Check();
        (_layer as IIndependentCompositionRasterizationLayer ?? throw new NotSupportedException("This native layer does not support density replacement.")).RasterizeContent(scale, painter);
    }
    internal void UpdateContent(Action<IDrawingContext> painter)
    {
        Check();
        (_layer as IIndependentCompositionMutableContentLayer ?? throw new NotSupportedException("This native layer does not support live content replacement.")).UpdateContent(painter);
    }
    /// <summary>All members finished normally. Completion retains the terminal layer until Dispose.</summary>
    public bool IsCompleted => _completed || !IsDisposed && _animations.All(animation => animation.IsCompleted && !animation.IsCanceled);
    /// <summary>Raised once on the backend UI thread. Transient decorations may dispose here.</summary>
    public event EventHandler? Completed;
    internal IndependentCompositionPlayback(IIndependentCompositionLayer layer, List<IIndependentCompositionAnimation> animations, bool synchronized = false)
    {
        _layer = layer; _animations = animations; _synchronized = synchronized;
        var subscribed = new List<IIndependentCompositionAnimation>();
        try
        {
            foreach (var animation in animations) { subscribed.Add(animation); animation.Completed += MemberCompleted; }
        }
        catch (Exception error)
        {
            var errors = new List<Exception> { error };
            foreach (var animation in subscribed) try { animation.Completed -= MemberCompleted; } catch (Exception cleanup) { errors.Add(cleanup); }
            if (errors.Count > 1) throw new AggregateException(errors);
            throw;
        }
    }
    private void MemberCompleted(object? sender, EventArgs args)
    {
        if (_completed || IsDisposed || !IsCompleted) return;
        _completed = true;
        var callbacks = Completed; Completed = null;
        if (callbacks is null) return;
        foreach (EventHandler callback in callbacks.GetInvocationList())
            try { callback(this, EventArgs.Empty); }
            catch (Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
    }
    public void Pause() { Check(); foreach (var animation in _animations) if (!animation.IsCanceled && (_synchronized || !animation.IsCompleted)) animation.Pause(); }
    public void Resume() { Check(); foreach (var animation in _animations) if (!animation.IsCanceled && (_synchronized || !animation.IsCompleted)) animation.Resume(); }
    private void Check() { if (IsDisposed) throw new ObjectDisposedException(nameof(IndependentCompositionPlayback)); }
    internal void MarkSharedFrame() { if (!IsDisposed) (_layer as IIndependentCompositionVisibilityLayer)?.MarkSharedFrame(); }
    internal bool IsSharedFrameShown => IsDisposed || ((_layer as IIndependentCompositionVisibilityLayer)?.IsShown ?? true);
    /// <summary>End the motion but keep the pixels, back at the model values, until Dispose.</summary>
    internal void StopAtBaselines()
    {
        Check();
        _completed = IsCompleted;
        var owned = _animations.ToArray(); _animations.Clear();
        foreach (var animation in owned) { animation.Completed -= MemberCompleted; animation.Dispose(); }
    }
    public void Dispose()
    {
        _completed = IsCompleted;
        var layer = _layer; _layer = null; Completed = null;
        var errors = new List<Exception>();
        foreach (var animation in _animations.ToArray()) try { animation.Completed -= MemberCompleted; } catch (Exception error) { errors.Add(error); }
        Release(layer, _animations, errors);
        if (errors.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException(errors);
    }
    internal static void Release(IIndependentCompositionLayer? layer, List<IIndependentCompositionAnimation> animations, List<Exception> errors)
    {
        // Withdraw ownership before calling third-party code, including reentrant Dispose.
        var owned = animations.ToArray();
        animations.Clear();
        foreach (var animation in owned) try { animation.Dispose(); } catch (Exception error) { errors.Add(error); }
        try { layer?.Dispose(); } catch (Exception error) { errors.Add(error); }
    }
}
