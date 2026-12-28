using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Snapshot diagnostics, not ownership of a native publication or an animation handle.</summary>
public sealed class DrawingStyleAnimationDispatchInfo
{
    public DrawingAnimationMode Mode { get; }
    public DrawingDecorationState State { get; }
    public IndependentCompositionRoute Route { get; }
    public string Reason { get; }
    public Exception? LastError { get; }
    internal DrawingStyleAnimationDispatchInfo(DrawingAnimationMode mode, DrawingDecorationState state, IndependentCompositionRoute route, string reason, Exception? error = null)
    { Mode = mode; State = state; Route = route; Reason = reason; LastError = error; }
}

/// <summary>One complete winning cascade group. Shared-only declarations remain in the original
/// per-rule machinery. A native attempt is latched for this activation: only an asynchronously attached surface can retry.</summary>
internal sealed class DrawingStyleAnimationDispatch : IDisposable
{
    internal readonly record struct Entry(DrawingStyleSession Session, int Rule, int Animation)
    {
        private readonly DrawingStyleAnimation? _cssDeclaration;
        internal Entry(DrawingStyleAnimation declaration) : this(null!, 0, 0) => _cssDeclaration = declaration;
        internal DrawingStyleAnimation Declaration => _cssDeclaration ?? Session.Sheet.Rules[Rule].Animations[Animation];
    }
    private readonly DrawingStyleCascade _cascade;
    private readonly DrawingControl _target;
    private Entry[] _group = Array.Empty<Entry>();
    private DrawingStyleAnimation[] _declarations = Array.Empty<DrawingStyleAnimation>();
    private DrawingScene? _scene;
    private bool _pending, _attempted, _disposed, _processing, _rejected;
    private DrawingAnimationMode _mode;
    private IDeferredCompositionSurface? _waiting;
    private long _generation;
    private bool _resuming;
    private DrawingDecorationAnimation? _competing;
    private string _reason = "Ordinary style animations use the shared scene clock.";
    internal DrawingDecorationAnimation? Playback { get; private set; }
    internal DrawingStyleAnimationDispatchInfo? Info => _group.Length == 0 && !_rejected ? null : new(_mode,
        _rejected ? DrawingDecorationState.Rejected : _pending ? DrawingDecorationState.Starting : _competing is { IsDisposed: false } ? DrawingDecorationState.Suppressed : Playback?.State ?? DrawingDecorationState.Shared,
        Playback?.Route ?? IndependentCompositionRoute.Shared, _pending ? "Queued for a safe frame boundary." : Playback?.Reason ?? _reason, Playback?.LastError);
    internal DrawingStyleAnimationDispatch(DrawingStyleCascade cascade, DrawingControl target)
    {
        _cascade = cascade; _target = target;
        target.Unloaded += Unloaded; target.Disposed += Ended;
        target.BindableContributorsChanged += PolicyContributorChanged;
    }
    private void PolicyContributorChanged(MicroSugar.Mxui.Data.BindableProperty property)
    {
        if (!_disposed && (ReferenceEquals(property, DrawingComposition.AnimationModeProperty) ||
            ReferenceEquals(property, DrawingComposition.RasterizationProperty) ||
            ReferenceEquals(property, DrawingComposition.PreferNativeStyleAnimationsProperty))) _cascade.Refresh();
    }

    internal bool Update(Entry[] group, bool unsupportedCssMotion = false)
    {
        if (_disposed) return false;
        var mode = DrawingComposition.GetAnimationMode(_target);
        if (_mode != mode) { _mode = mode; _rejected = false; }
        DrawingScene? scene = null;
        for (IDrawingElement? node = _target; node is not null; node = node.VisualParent)
            if (node is DrawingScene root) { scene = root; break; }
        if (!ReferenceEquals(_scene, scene) || !_group.SequenceEqual(group))
        {
            Release(); _scene = scene; _group = group;
            _declarations = group.Select(entry => entry.Declaration).ToArray(); _attempted = false; _rejected = false;
        }
        if (_disposed || _target.IsDisposed) return false;
        if (!_target.IsMotionEnabled) { Release(); _attempted = false; _rejected = false; return false; }
        if (mode == DrawingAnimationMode.IndependentRequired && unsupportedCssMotion)
        { Release(); return Reject("CSS motion cannot be represented as one independent animation group."); }
        if (group.Length == 0 || scene is null) { _rejected = false; return false; }
        if (Playback is { IsDisposed: true })
        { Release(); _attempted = true; _reason = "The owned publication ended; continue ordinary shared playback."; }
        if (Playback is { State: DrawingDecorationState.Suppressed })
        { Release(); _attempted = true; _reason = "Preserved competing property contributions."; }
        var enabled = mode != DrawingAnimationMode.Shared;
        var sharedInputs = _cascade.RequiresAnimatedStyleInputs(_declarations);
        if (!enabled || sharedInputs) StopWaiting();
        if (Playback is { } playback)
        {
            playback.ChangeMode(DrawingComposition.DecorationMode(mode));
            if (!enabled) playback.Invalidate("Style native opt-in was disabled; retain shared playback position.");
            else if (sharedInputs) playback.Invalidate("Style selectors observe animated model values; preserve shared model updates.");
            return true;
        }
        if (_competing is { IsDisposed: true }) { _competing.StateChanged -= PlaybackChanged; _competing = null; }
        if (_competing is { IsDisposed: false }) return true;
        if (enabled && scene.Decorations.FindTargetSession(_target) is { } competing)
        {
            ObserveCompeting(competing); scene.RemoveStyleDispatch(_cascade); _pending = false; _attempted = true;
            return true;
        }
        if (!enabled)
        {
            if (_pending) { scene.RemoveStyleDispatch(_cascade); _pending = false; }
            _reason = "Style native opt-in is disabled; using ordinary shared playback.";
            return false;
        }
        if (DrawingShortAnimation.SharedReason(mode, _declarations) is { } shortReason)
        {
            scene.RemoveStyleDispatch(_cascade); _pending = false;
            _reason = shortReason;
            return false;
        }
        if (sharedInputs)
        {
            scene.RemoveStyleDispatch(_cascade); _pending = false; _attempted = true;
            _reason = "Style selectors observe animated model values; preserve shared model updates.";
            return mode == DrawingAnimationMode.IndependentRequired && Reject(_reason);
        }
        if (_rejected) return true;
        if (_pending) return true;
        if (_attempted || _processing) return mode == DrawingAnimationMode.IndependentRequired && Reject(_reason);
        _attempted = true;
        var plan = DrawingAnimationOffloadPlan.Analyze(_declarations, _target, CompositionContentRequirements.None,
            DrawingAnimationControlRequirements.PauseResume, _declarations.All(item => ReferenceEquals(item.Property, DrawingElement.OpacityProperty)) &&
                scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is IIndependentCompositionContentCapabilitiesProvider { SupportsContentUpdates: true });
        _reason = plan.Explanation;
        // This includes existing/shared/competing animation providers. Do not remove them to
        // force qualification, rewind an already running timeline, or offload a partial group.
        // Before attachment there is no capability declaration to check. Let the
        // dispatch boundary requalify after layout and create the shared clock if needed.
        if (!plan.IsEligible && scene.SurfaceInfo is not null &&
            !(scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is null && scene.DeferredSurface is { IsCompositionPending: true }))
        {
            // An ordinary mathematical matrix plan is not native permission. Only a feature
            // declaring the full new contract may attempt the stronger snapshot translation proof.
            var required = IndependentCompositionGroupGuarantees.ExactTranslation;
            if (_declarations.Any(item => item.ProjectionAngle is not null)) required = IndependentCompositionGroupGuarantees.ExactProjection;
            else if (DrawingComposition.GetRasterization(_target) == DrawingAnimationRasterization.CachedPixels)
                required &= ~IndependentCompositionGroupGuarantees.ExactTranslationPixels;
            bool Declared(object? feature) => feature is IIndependentCompositionGroupCapabilitiesProvider provider &&
                (provider.GroupGuarantees & required) == required;
            if (!Declared(scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>()) &&
                !Declared(scene.GetRenderFeature<IRenderSurfaceNativeCompositionFeature>()))
                return mode == DrawingAnimationMode.IndependentRequired && Reject(_reason);
            // A style can activate before the element has ever been laid out. Its bounds are only known at the dispatch
            // boundary, which updates layout first and then qualifies the complete group again.
            if (_target.LayoutRect is { Width: > 0, Height: > 0 })
            {
                var translation = DrawingTransformSnapshotPlan.Analyze(scene, _target, _declarations, true);
                _reason = translation.Reason;
                if (!translation.IsEligible) return mode == DrawingAnimationMode.IndependentRequired && Reject(_reason);
            }
        }
        _pending = true;
        try { if (scene.QueueStyleDispatch(_cascade, _declarations.All(item => item.Property == DrawingElement.OpacityProperty) ? _target : null)) return true; }
        catch { _pending = false; throw; }
        _pending = false; _reason = "Pending style dispatch budget exceeded; remain shared.";
        return mode == DrawingAnimationMode.IndependentRequired && Reject(_reason);
    }
    private bool Reject(string reason)
    {
        _rejected = true;
        if (!reason.StartsWith("Independent animation required:", StringComparison.Ordinal)) reason = "Independent animation required: " + reason;
        _reason = reason;
        return true; // Suppress ordinary per-rule playback; base/local/binding values stay intact.
    }
    internal void Process(DrawingScene scene)
    {
        if (!_pending || _disposed || !ReferenceEquals(scene, _scene)) return;
        _pending = false; _processing = true;
        try
        {
            if (_target.IsDisposed || !_target.IsMotionEnabled || DrawingComposition.GetAnimationMode(_target) == DrawingAnimationMode.Shared) return;
            if (_cascade.RequiresAnimatedStyleInputs(_declarations))
            { _reason = "Style selectors observe animated model values; preserve shared model updates."; if (_mode == DrawingAnimationMode.IndependentRequired) Reject(_reason); return; }
            // Startup can invoke application painters and change the cascade. Validate the
            // activation again before adopting the returned session; stale results are disposed.
            var group = _group;
            var resume = _resuming;
            _resuming = false;
            var position = TimeSpan.Zero;
            var paused = false;
            if (resume)
            {
                if (Playback is not { IsDisposed: false, IsCompleted: false } previous ||
                    previous.State is not (DrawingDecorationState.Shared or DrawingDecorationState.Rejected) ||
                    scene.SurfaceInfo?.Generation != _generation) return;
                position = previous.Position;
                paused = previous.IsPaused;
                previous.StateChanged -= PlaybackChanged;
                Playback = null;
                previous.Dispose();
                if (_disposed || !ReferenceEquals(group, _group) || !ReferenceEquals(scene, _scene)) return;
            }
            var waiting = !resume && scene.DeferredSurface is not null &&
                scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is null &&
                scene.DeferredSurface.IsCompositionPending;
            // Do not give the temporary coordinated layer ownership of this timeline.
            var mode = waiting && _mode == DrawingAnimationMode.Auto
                ? DrawingDecorationMode.SharedOnly : DrawingComposition.DecorationMode(_mode);
            var playback = scene.Decorations.TryStartStyleSubtree(_target, _declarations, mode);
            if (_disposed || !ReferenceEquals(_group, group) || !ReferenceEquals(_scene, scene))
            { playback?.Dispose(); return; }
            Playback = playback;
            if (playback is null)
            {
                _reason = "An explicit target session or dispatch boundary already owns publication; remain shared.";
                if (scene.Decorations.FindTargetSession(_target) is { } competing) ObserveCompeting(competing);
                else if (_mode == DrawingAnimationMode.IndependentRequired) Reject(_reason);
            }
            else
            {
                _rejected = false;
                if (resume) playback.ContinueAt(position, paused);
                if (waiting && scene.DeferredSurface is { } surface &&
                    playback.State is DrawingDecorationState.Shared or DrawingDecorationState.Rejected)
                {
                    _waiting = surface;
                    _generation = surface.Info.Generation;
                    surface.StateChanged += Ready;
                    scene.CompositionSurfaceChanging += Detaching;
                }
                playback.StateChanged += PlaybackChanged;
                playback.ChangeMode(DrawingComposition.DecorationMode(DrawingComposition.GetAnimationMode(_target)));
            }
        }
        finally { _processing = false; if (!_disposed && !_target.IsDisposed) _cascade.Refresh(); }
    }
    private void Ready(object? sender, EventArgs args)
    {
        if (_waiting is not { } surface || !ReferenceEquals(sender, surface) || _scene is not { } scene) return;
        if (surface.Info.Generation != _generation || Playback is not { IsDisposed: false, IsCompleted: false })
        { StopWaiting(); return; }
        if (scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is null) return;
        StopWaiting();
        _resuming = _pending = true;
        if (!scene.QueueStyleDispatch(_cascade)) _pending = _resuming = false;
    }
    private void Detaching(object? sender, EventArgs args) => StopWaiting();
    private void StopWaiting()
    {
        if (_waiting is { } surface)
        {
            surface.StateChanged -= Ready;
            _scene!.CompositionSurfaceChanging -= Detaching;
            _waiting = null;
        }
        if (_resuming)
        {
            _scene?.RemoveStyleDispatch(_cascade);
            _pending = _resuming = false;
        }
    }
    private void PlaybackChanged(object? sender, EventArgs args)
    {
        if (!_disposed && _scene is { IsDisposed: false } scene && !_target.IsDisposed &&
            (Playback is { State: DrawingDecorationState.Stopped or DrawingDecorationState.Suppressed or DrawingDecorationState.Rejected } || _competing is { IsDisposed: true }))
            scene.Animations.QueueStyleRefresh(_cascade, _target);
    }
    private void ObserveCompeting(DrawingDecorationAnimation competing)
    {
        _competing = competing; competing.StateChanged += PlaybackChanged;
        _reason = "Preserved the application's explicit target session; automatic style playback is suppressed.";
    }
    internal void CancelPending(DrawingScene scene)
    {
        if (!_pending || !ReferenceEquals(_scene, scene)) return;
        _pending = false; _reason = "The pending surface detached; remain shared.";
        if (_mode == DrawingAnimationMode.IndependentRequired) Reject(_reason);
        if (!_disposed && !_target.IsDisposed) _cascade.Refresh();
    }
    private void Unloaded(object? sender, EventArgs args) { Release(); _attempted = true; }
    private void Ended(object? sender, EventArgs args) => Dispose();
    private void Release()
    {
        StopWaiting();
        _scene?.RemoveStyleDispatch(_cascade); _pending = false;
        if (_competing is { } competing) { competing.StateChanged -= PlaybackChanged; _competing = null; }
        var playback = Playback; Playback = null;
        if (playback is not null) { playback.StateChanged -= PlaybackChanged; playback.Dispose(); }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _target.Unloaded -= Unloaded; _target.Disposed -= Ended;
        _target.BindableContributorsChanged -= PolicyContributorChanged;
        Release(); _group = Array.Empty<Entry>(); _declarations = Array.Empty<DrawingStyleAnimation>(); _scene = null;
    }
}
