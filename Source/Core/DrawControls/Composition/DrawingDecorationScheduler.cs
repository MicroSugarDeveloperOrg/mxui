using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingDecorationMode { PreferNative, SharedOnly, RequireIndependent }
public enum DrawingDecorationState { Starting, Native, Shared, Suppressed, Stopped, AwaitingPresentation, Rejected }

/// <summary>Scene-owned fixed-decoration dispatch. Ordinary style animations use the subtree
/// path only through their explicit opt-in policy; the public APIs do not activate selectors.</summary>
public sealed class DrawingDecorationScheduler : IDisposable
{
    internal DrawingScene Scene { get; }
    internal Func<TimeSpan> Now { get; set; }
    private readonly List<DrawingDecorationAnimation> _sessions = new();
    private readonly HashSet<IDrawingElement> _suppressed = new(DrawingElementIdentityComparer.Instance);
    private bool _disposed, _dispatching;
    internal DrawingDecorationScheduler(DrawingScene scene, Func<TimeSpan>? now = null)
    {
        Scene = scene; Now = now ?? (() => TimeSpan.FromSeconds((double)MxuiApplication.Timestamp() / Stopwatch.Frequency));
        scene.Animations.CheckThread();
    }
    public int ActiveCount { get { Check(); return _sessions.Count; } }
    internal IndependentCompositionPresentation? ReadPresentation(DrawingElement target)
    { Check(); return _sessions.LastOrDefault(session => ReferenceEquals(session.Target, target))?.ReadPresentation(); }
    /// <summary>Use the same execution policy as declarative animations. The legacy overload
    /// keeps its original default; an explicit mode never changes the drawing backend.</summary>
    public DrawingDecorationAnimation StartSubtree(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingAnimationMode mode) => StartSubtree(target, declarations, DrawingComposition.DecorationMode(mode), DrawingShortAnimation.SharedReason(mode, declarations));
    /// <summary>Read-only bounds/stacking preflight, not backend readiness or a slot reservation.</summary>
    public DrawingSubtreeSnapshotAnalysis AnalyzeSubtree(DrawingElement target)
    { Check(); if (target is null) throw new ArgumentNullException(nameof(target)); return DrawingSubtreeSnapshot.Analyze(Scene, target); }
    /// <summary>Capture the complete noninteractive visual subtree with this scene's renderer.
    /// The framework owns suppression/restoration; no painter, IsVisible or local opacity edits are required.</summary>
    public DrawingDecorationAnimation StartSubtree(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingDecorationMode mode = DrawingDecorationMode.PreferNative) => StartSubtree(target, declarations, mode, null);
    private DrawingDecorationAnimation StartSubtree(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingDecorationMode mode, string? sharedReason)
    {
        Check();
        if (Scene.IsRendering) throw new InvalidOperationException("A subtree publication cannot reenter scene painting.");
        return StartCore(target, declarations, DrawingCompositionPublication.ForSubtree(Rect.Zero, Rect.Zero),
            _ => throw new InvalidOperationException("Snapshot preflight must precede capture."),
            CompositionContentRequirements.None, mode, true, sharedReason);
    }
    internal bool Suppresses(IDrawingElement element) => _suppressed.Count != 0 && _suppressed.Contains(element);
    internal DrawingDecorationAnimation? FindTargetSession(DrawingElement target)
        => _sessions.FirstOrDefault(session => ReferenceEquals(session.Target, target));
    // Automatic style dispatch must never cancel an application-owned session. The ordinary
    // Start APIs deliberately retain their explicit replacement semantics.
    internal DrawingDecorationAnimation? TryStartStyleSubtree(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingDecorationMode mode = DrawingDecorationMode.PreferNative)
    {
        Check();
        if (_dispatching || Scene.IsRendering || Scene.IsCompositionSurfaceChanging ||
            _sessions.Count >= 256 || _sessions.Any(session => ReferenceEquals(session.Target, target))) return null;
        return StartSubtree(target, declarations, mode);
    }
    internal void SuppressSnapshot(DrawingElement target)
    { _suppressed.Add(target); Scene.InvalidateSubtreeReplacement(); }
    internal void RestoreSnapshot(DrawingElement target)
    { if (_suppressed.Remove(target) && !Scene.IsDisposed) Scene.InvalidateSubtreeReplacement(); }
    // Withdrawn playbacks whose last pixels stay in front until the shared surface has painted the content again.
    private readonly List<RetiringPlayback> _retiring = new();
    internal void Retire(DrawingElement target, IDisposable playback, NativeCompositionLayerReservation slot)
    { slot.IsRetiring = true; _retiring.Add(new(this, target, playback, slot)); Scene.InvalidateSubtreeReplacement(); }
    internal bool HasUnpaintedRetirement => _retiring.Any(static item => !item.HasSharedPaint);
    internal void ReleaseRetired()
    {
        if (_retiring.Count == 0) return;
        var retired = _retiring.ToArray(); _retiring.Clear();
        var cleanup = new DrawingNotificationBatch();
        foreach (var item in retired) cleanup.Run(item.Dispose);
        cleanup.ThrowIfAny();
    }
    /// <summary>Another frame is needed: a layer was published but its backend has not processed it yet, or replaced
    /// pixels are still to be removed.</summary>
    internal bool IsAwaitingBackend { get { if (_retiring.Count != 0) return true; foreach (var session in _sessions) if (session.IsAwaitingBackend) return true; return _handovers.Any(static item => !item.IsRemoved); } }
    // Replacements that are not animations of one element, such as the prepared window of a scroll viewer.
    private readonly List<DrawingLayerHandover> _handovers = new();
    internal DrawingLayerHandover BeginHandover(IDrawingLayerReplacement replacement)
    {
        var handover = new DrawingLayerHandover(this, replacement); _handovers.Add(handover);
        try { handover.Begin(); return handover; } catch { _handovers.Remove(handover); throw; }
    }
    internal void CancelHandover(DrawingLayerHandover handover) => _handovers.Remove(handover);
    private void AdvanceHandovers(Action<DrawingLayerHandover> step)
    {
        if (_handovers.Count == 0) return;
        foreach (var handover in _handovers.ToArray())
        {
            if (!_handovers.Contains(handover)) continue;
            try { step(handover); }
            catch (Exception error) { _handovers.Remove(handover); handover.Replacement.Fail(error); }
        }
    }
    /// <summary>Before the shared frame is painted.</summary>
    internal void PrepareFrame()
    {
        if (_retiring.Count != 0 && _retiring.All(item => item.CanRemove(Now()))) ReleaseRetired();
        AdvanceHandovers(static handover => handover.BeforeFrame());
        if (_sessions.Count == 0) return;
        foreach (var session in _sessions.ToArray()) session.RevealRemoved();
    }
    /// <summary>After the shared frame: remove a subtree from the next one when its layer can take over. Never during a
    /// frame, because a host may have fixed the area it repaints before the scene is asked to draw.</summary>
    internal void PrepareNextFrame()
    {
        AdvanceHandovers(static handover => handover.AfterFrame());
        if (_sessions.Count == 0) return;
        foreach (var session in _sessions.ToArray()) session.PreparePresentation();
    }
    private sealed class RetiringPlayback : IDisposable
    {
        private readonly IDisposable _playback;
        private readonly NativeCompositionLayerReservation _slot;
        private TimeSpan? _first;
        private int _surface = -1;
        /// <summary>A shared frame that shows the content again was painted for the current surface size.</summary>
        internal bool HasSharedPaint => _surface == _slot.SurfaceChanges;
        internal void Replaced(TimeSpan now)
        { _first ??= now; if (_surface != _slot.SurfaceChanges) { _surface = _slot.SurfaceChanges; (_playback as IndependentCompositionPlayback)?.MarkSharedFrame(); } }
        /// <summary>One frame later is enough for ordinary changes; waiting longer would leave old pixels behind moving
        /// content. A resized surface first has to reach the screen.</summary>
        internal bool CanRemove(TimeSpan now) => _first is { } first && (now - first >= TimeSpan.FromMilliseconds(500) || now < first ||
            _surface == _slot.SurfaceChanges && (_surface == 0 || _playback is IndependentCompositionPlayback { IsSharedFrameShown: true }));
        private readonly DrawingDecorationScheduler _owner;
        private readonly DrawingElement _target;
        internal RetiringPlayback(DrawingDecorationScheduler owner, DrawingElement target, IDisposable playback, NativeCompositionLayerReservation slot)
        { _owner = owner; _target = target; _playback = playback; _slot = slot; slot.Revoked += Revoked; }
        /// <summary>The element left the scene or was hidden after its withdrawal: no shared pixels will replace the layer.</summary>
        internal bool IsObsolete => !IsShown(_owner, _target);
        private void Revoked(object? sender, EventArgs args) => _playback.Dispose();
        public void Dispose()
        {
            _slot.Revoked -= Revoked;
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(_playback.Dispose); cleanup.Run(_slot.Dispose); cleanup.ThrowIfAny();
        }
    }
    internal void Presented()
    {
        // An element that is gone disappears together with the shared content of this frame.
        if (_retiring.Count != 0 && (Scene.GetRenderFeature<MicroSugar.Mxui.Rendering.Composition.AtomicScenePresentation>() != null || _retiring.Any(item => item.IsObsolete))) ReleaseRetired();
        // Painted is not yet on screen: the backend may show a removal earlier than this frame. Leave it one more frame.
        foreach (var item in _retiring) item.Replaced(Now());
        // The frame that just ended may predate the removal: then its layer was not ready yet.
        AdvanceHandovers(handover => { if (handover.IsRemoved) { _handovers.Remove(handover); handover.Complete(); } });
        if (!_sessions.Any(static session => session.State == DrawingDecorationState.AwaitingPresentation)) return;
        foreach (var session in _sessions.ToArray()) session.ActivateSnapshot();
    }
    internal void PresentationFailed(Exception error)
    {
        ReleaseRetired();
        foreach (var handover in _handovers.ToArray()) if (_handovers.Remove(handover)) handover.Replacement.Fail(error);
        foreach (var session in _sessions.ToArray()) if (session.State == DrawingDecorationState.AwaitingPresentation) session.FailPresentation(error);
    }
    internal static bool IsShown(DrawingDecorationScheduler owner, DrawingElement target)
    {
        if (target.IsDisposed || !owner.Contains(target)) return false;
        for (IDrawingElement? node = target; node is not null; node = node.VisualParent) if (!node.IsVisible) return false;
        return true;
    }
    internal void Check()
    { Scene.Animations.CheckThread(); if (_disposed || Scene.IsDisposed) throw new ObjectDisposedException(nameof(DrawingDecorationScheduler)); }
    internal bool Contains(DrawingElement target)
    {
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        for (IDrawingElement? node = target; node is not null && seen.Count < 1024 && seen.Add(node); node = node.VisualParent)
            if (ReferenceEquals(node, Scene)) return true;
        return false;
    }
    /// <summary>The framework owns all native/shared resources. The returned control token is
    /// optional for cancellation, pause/resume and diagnostics; scene/target teardown ends it.
    /// One full group per target; a replacement stops the previous group before analyzing values.</summary>
    public DrawingDecorationAnimation Start(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingCompositionPublication publication, Action<IDrawingContext> painter,
        CompositionContentRequirements content = CompositionContentRequirements.None,
        DrawingDecorationMode mode = DrawingDecorationMode.PreferNative)
        => StartCore(target, declarations, publication, painter, content, mode, false, null);
    public DrawingDecorationAnimation Start(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingCompositionPublication publication, Action<IDrawingContext> painter, DrawingAnimationMode mode,
        CompositionContentRequirements content = CompositionContentRequirements.None)
        => StartCore(target, declarations, publication, painter, content, DrawingComposition.DecorationMode(mode), false, DrawingShortAnimation.SharedReason(mode, declarations));
    private DrawingDecorationAnimation StartCore(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        DrawingCompositionPublication publication, Action<IDrawingContext> painter, CompositionContentRequirements content,
        DrawingDecorationMode mode, bool subtree, string? fallback)
    {
        Check();
        if (_dispatching) throw new InvalidOperationException("Decoration startup cannot reenter dispatch.");
        if (Scene.IsCompositionSurfaceChanging) throw new InvalidOperationException("Decoration dispatch cannot reenter a surface transition.");
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (publication is null) throw new ArgumentNullException(nameof(publication));
        if (painter is null) throw new ArgumentNullException(nameof(painter));
        if (declarations is null) throw new ArgumentNullException(nameof(declarations));
        if (mode is not DrawingDecorationMode.PreferNative and not DrawingDecorationMode.SharedOnly and not DrawingDecorationMode.RequireIndependent) throw new ArgumentOutOfRangeException(nameof(mode));
        if (target.IsDisposed || !Contains(target)) throw new InvalidOperationException("A decoration target must belong to this live scene.");
        var requestedMode = mode;
        if (fallback is not null) mode = DrawingDecorationMode.SharedOnly;
        var frozen = declarations.ToArray();
        // Validate the full group before replacing a previous session; no application interpolation runs here.
        DrawingAnimationOffloadPlan.Analyze(frozen, target, content, DrawingAnimationControlRequirements.PauseResume);
        // A newly attached layout root may not have reached the next frame yet.
        // Capture preparation belongs to the scheduler, never to application code.
        if (subtree) Scene.UpdateLayout();
        _dispatching = true;
        try
        {
            foreach (var old in _sessions.ToArray()) if (ReferenceEquals(old.Target, target)) old.Dispose();
            // One managed owner per host: the pixels kept by an earlier withdrawal give way to the new group.
            ReleaseRetired();
            // Disposal notifications can detach the target or destroy the scene.
            Check();
            if (target.IsDisposed || !Contains(target)) throw new InvalidOperationException("The decoration target ended during replacement.");
            if (_sessions.Count >= 256) throw new InvalidOperationException("Scene decoration session budget exceeded.");
            if (subtree)
            {
                // Replacing our old shared session must clear its providers BEFORE qualification.
                if (frozen.Any(item => ReferenceEquals(item.Property, DrawingElement.RenderTransformProperty) || item.ProjectionAngle is not null))
                {
                    var translation = DrawingTransformSnapshotPlan.Analyze(Scene, target, frozen, true);
                    publication = translation.Publication;
                    painter = context => Scene.PaintSubtreeSnapshot(context, target, translation.LocalBounds, excludeRootTransform: true);
                    if (!translation.IsEligible) { mode = DrawingDecorationMode.SharedOnly; fallback ??= translation.Reason; }
                }
                else
                {
                    var liveOpacity = frozen.All(item => ReferenceEquals(item.Property, DrawingElement.OpacityProperty)) &&
                        Scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is IIndependentCompositionContentCapabilitiesProvider { SupportsContentUpdates: true };
                    var analysis = DrawingSubtreeSnapshot.Analyze(Scene, target, liveOpacity: liveOpacity);
                    publication = DrawingCompositionPublication.ForSubtree(analysis.SurfaceBounds, analysis.LocalBounds, liveOpacity);
                    painter = context => Scene.PaintSubtreeSnapshot(context, target, analysis.LocalBounds);
                    if (!analysis.IsEligible) { mode = DrawingDecorationMode.SharedOnly; fallback ??= analysis.Reason; }
                }
            }
            var session = new DrawingDecorationAnimation(this, target, frozen, subtree, fallback, requestedMode); _sessions.Add(session);
            if (!target.IsMotionEnabled) session.Dispose(); else session.Start(publication, painter, content, mode);
            return session;
        }
        finally { _dispatching = false; }
    }
    internal void Remove(DrawingDecorationAnimation session) => _sessions.Remove(session);
    internal void MotionPolicyChanged(DrawingElement target)
    { foreach (var session in _sessions.ToArray()) if (ReferenceEquals(session.Target, target)) session.Dispose(); }
    internal void StopAll()
    { foreach (var session in _sessions.ToArray()) session.Dispose(); ReleaseRetired(); }
    public void Dispose()
    { Scene.Animations.CheckThread(); if (_disposed) return; _disposed = true; StopAll(); }
}

/// <summary>Framework-owned decorative playback, not a publication lease. Native revocation
/// hands the ORIGINAL declarations to the shared clock at the same logical elapsed position.
/// Native phase is inferred from a monotonic UI timestamp, not read back from the compositor.</summary>
public sealed class DrawingDecorationAnimation : IDisposable
{
    private readonly DrawingDecorationScheduler _owner;
    internal DrawingElement? Target { get; private set; }
    private DrawingStyleAnimation[] _declarations;
    private DrawingIndependentCompositionLease? _lease;
    private NativeCompositionLayerReservation? _reservation;
    private DrawingDeferredCompositionLayer? _deferred;
    private DrawingNativeSubtreePlan? _nativeTree;
    private DrawingElement? _suppressedTarget;
    private DrawingElement[] _suppressedForeground = [];
    internal MicroSugar.Mxui.Animations.SpringMotionSample? SpringState => _lease?.ReadSpringState() ?? _lastSpringState;
    private MicroSugar.Mxui.Animations.SpringMotionSample? _lastSpringState;
    internal TimeSpan? SpringDelay => _lease?.ReadSpringDelay() ?? _lastSpringDelay;
    private TimeSpan? _lastSpringDelay;
    internal void RetargetSpring(double target) => (_lease ?? throw new InvalidOperationException("No native spring owns this session.")).RetargetSpring(target);
    internal bool IsSubtreeReplacement { get; }
    internal IndependentCompositionPresentation? ReadPresentation() => _lease?.ReadUnscopedPresentation();
    private readonly List<DrawingValueAnimationHandle> _shared = new();
    private bool _starting, _mutating, _paused;
    public DrawingDecorationMode Mode { get; private set; }
    private string? _pendingFallback;
    private TimeSpan _origin, _accumulated;
    public DrawingDecorationState State { get; private set; } = DrawingDecorationState.Starting;
    public IndependentCompositionRoute Route { get; private set; } = IndependentCompositionRoute.Shared;
    public string Reason { get; private set; } = "Starting fixed decoration dispatch.";
    private Exception? _lastError;
    public Exception? LastError => _lastError is null ? _lease?.LastError : _lease?.LastError is not { } native || ReferenceEquals(_lastError, native)
        ? _lastError : new AggregateException(_lastError, native);
    public bool IsDisposed => State == DrawingDecorationState.Stopped;
    public bool IsPaused => _shared.Count > 0 ? _shared.All(handle => handle.IsPaused) : _paused;
    public bool IsCompleted => _shared.Count > 0 ? _shared.All(handle => handle.IsCompleted) :
        State == DrawingDecorationState.Native && _declarations.All(item =>
            (item.IndependentTimeline?.TotalDuration ?? item.TransformTimeline?.TotalDuration) is { } duration && LogicalPosition >= duration);
    public TimeSpan Position => _shared.Count > 0 ? _shared.Max(handle => handle.Position) : _accumulated +
        (State == DrawingDecorationState.Native && !_paused ? Nonnegative(_owner.Now() - _origin) : TimeSpan.Zero);
    private TimeSpan LogicalPosition => _accumulated + (State is not DrawingDecorationState.AwaitingPresentation and not DrawingDecorationState.Starting and not DrawingDecorationState.Rejected && !_paused ? Nonnegative(_owner.Now() - _origin) : TimeSpan.Zero);
    public event EventHandler? StateChanged;
    internal DrawingDecorationAnimation(DrawingDecorationScheduler owner, DrawingElement target, DrawingStyleAnimation[] declarations,
        bool subtree = false, string? fallback = null, DrawingDecorationMode mode = DrawingDecorationMode.PreferNative)
    {
        IsSubtreeReplacement = subtree; _pendingFallback = fallback; Mode = mode;
        _owner = owner; Target = target; _declarations = declarations; _origin = owner.Now();
        target.Disposed += TargetEnded; target.Unloaded += TargetEnded; target.AncestryChanged += AncestryChanged;
        target.BindableContributorsChanged += ContributorsChanged;
        owner.Scene.CompositionSurfaceChanging += SurfaceChanging;
    }
    internal void Start(DrawingCompositionPublication publication, Action<IDrawingContext> painter,
        CompositionContentRequirements content, DrawingDecorationMode mode)
    {
        _starting = true;
        try
        {
            var plan = DrawingAnimationOffloadPlan.Analyze(_declarations, Target!, content, DrawingAnimationControlRequirements.PauseResume, publication.LiveOpacity);
            var translation = publication.TransformPlan;
            if (mode == DrawingDecorationMode.SharedOnly || !plan.IsEligible && translation is not { IsEligible: true } || !_owner.Scene.CanPublishIndependentComposition)
            { _pendingFallback ??= mode == DrawingDecorationMode.SharedOnly ? "Shared decoration playback was explicitly selected." : plan.Explanation; return; }
            if (_owner.Scene.IndependentAnimationBlock(Target!) is { } blocked)
            { _pendingFallback = blocked; return; }
            var independent = _owner.Scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>();
            if (independent is not INativeCompositionLayerRegistryProvider) independent = null;
            var selection = translation?.SelectBackend(independent) ?? plan.SelectForSurface(independent, null, _owner.Scene.SurfaceInfo);
            IRenderSurfaceNativeCompositionFeature? native = null;
            if (selection.Route == IndependentCompositionRoute.Shared && Mode != DrawingDecorationMode.RequireIndependent)
            {
                native = _owner.Scene.GetRenderFeature<IRenderSurfaceNativeCompositionFeature>();
                if (native is not INativeCompositionLayerRegistryProvider) native = null;
                selection = translation?.SelectBackend(independent, native) ?? plan.SelectForSurface(independent, native, _owner.Scene.SurfaceInfo);
            }
            var provider = (selection.Route == IndependentCompositionRoute.Independent ? (object?)independent : native) as INativeCompositionLayerRegistryProvider;
            if (selection.Route == IndependentCompositionRoute.Shared || provider is null)
            { _pendingFallback = selection.Reason + " A registered native layer boundary is required."; return; }
            _nativeTree = IsSubtreeReplacement && selection.Route == IndependentCompositionRoute.Independent
                ? DrawingNativeSubtreePlan.Analyze(_owner.Scene, Target!, publication) : null;
            if (IsSubtreeReplacement && DrawingInterleavedSnapshotPlan.Analyze(_owner.Scene, Target!) is { Length: > 0 } && _nativeTree is null)
            { _pendingFallback = "The complete interleaved tree exceeds this publication's capabilities or resource budget."; return; }
            if (_nativeTree is { } contentTree) painter = contentTree.PaintRoot;
            var reserved = _nativeTree is not null ? provider.NativeLayers.TryReserveTree(out _reservation, out var reason)
                : provider.NativeLayers.TryReserve(out _reservation, out reason);
            if (!reserved) { _pendingFallback = reason; return; }
            _reservation!.Revoked += ReservationRevoked;
            // The registry, not the application, supplies the exclusivity proof for TargetOverlay.
            var coordinated = publication.WithNativeExclusivity();
            var independentProxy = selection.Route == IndependentCompositionRoute.Independent ? independent is IRenderSurfaceIndependentSpringFeature
                ? new ReservedSpringIndependent(independent, this) : new ReservedIndependent(independent!, this) : null;
            var nativeProxy = selection.Route == IndependentCompositionRoute.NativeUiThread ? new ReservedNative(native!, this) : null;
            if (!(IsSubtreeReplacement ? DrawingIndependentCompositionLease.TryStartLive(Target!, _declarations, content, independentProxy, coordinated, painter,
                out _lease, out reason, out var error, nativeProxy, DrawingAnimationControlRequirements.PauseResume, _nativeTree is { } validationTree ? validationTree.IsCurrent : null, _nativeTree?.ForegroundRoots) : DrawingIndependentCompositionLease.TryStart(Target!, _declarations, content, independentProxy, coordinated, painter,
                out _lease, out reason, out error, nativeProxy, DrawingAnimationControlRequirements.PauseResume)))
            { AddError(error); _pendingFallback ??= reason; return; }
            if (IsDisposed || _reservation.IsDisposed || _pendingFallback is not null) return;
            _lease!.OffersPlayback = IsSubtreeReplacement && _nativeTree is null;
            _lease.Revoked += NativeRevoked; _origin = _owner.Now(); _accumulated = TimeSpan.Zero;
            State = IsSubtreeReplacement ? DrawingDecorationState.AwaitingPresentation : DrawingDecorationState.Native;
            Route = _lease.Route; Reason = IsSubtreeReplacement ? "Snapshot is hidden until the shared removal frame is presented." : "Fixed decorative declarations were published in the coordinated native slot.";
            if (IsSubtreeReplacement) (_handover = new(_owner, new Snapshot(this))).Begin();
        }
        catch (Exception error) { AddError(error); _pendingFallback ??= error.Message; }
        finally
        {
            _starting = false;
            if (IsDisposed) ReleaseNative();
            else if (_pendingFallback is { } reason) { _pendingFallback = null; Fallback(reason); }
            else Notify();
        }
    }
    private IIndependentCompositionLayer Publish(Func<IIndependentCompositionLayer> create)
    {
        if (!IsSubtreeReplacement) return _reservation!.Publish(create);
        return _deferred = DrawingDeferredCompositionLayer.Create(_reservation!.PublishHidden(create));
    }
    private IIndependentCompositionLayer Publish(IRenderSurfaceIndependentCompositionFeature feature, Rect bounds, Action<IDrawingContext> painter)
        => _nativeTree is { } tree ? _deferred = DrawingDeferredCompositionLayer.Create(tree.Publish(feature, _reservation!))
            : Publish(() => feature.CreateLayer(bounds, painter));
    private DrawingLayerHandover? _handover;
    internal bool IsAwaitingBackend => State == DrawingDecorationState.AwaitingPresentation && _suppressedTarget is null;
    private void Suppress()
    {
        _suppressedTarget = Target; _owner.SuppressSnapshot(Target!);
        _suppressedForeground = _nativeTree?.ForegroundRoots.ToArray() ?? [];
        foreach (var foreground in _suppressedForeground) _owner.SuppressSnapshot(foreground);
    }
    // Interleaved trees reveal all their parts in one backend transaction when they start.
    private sealed class Snapshot(DrawingDecorationAnimation session) : IDrawingLayerReplacement
    {
        public IIndependentCompositionLayer Layer => session._deferred!;
        public bool CanReveal => session._nativeTree is null;
        public void Reveal() => session._deferred!.Reveal();
        public bool MovesAtOnce => false;
        public bool IsMotionPresented => true;
        public void RemoveShared() => session.Suppress();
        public void SharedRemoved() { }
        public void Activate() => session.ActivateSnapshot();
        public void Fail(Exception error) => session.FailPresentation(error);
    }
    internal void RevealRemoved() => AdvanceHandover(static handover => handover.BeforeFrame());
    internal void PreparePresentation() => AdvanceHandover(static handover => handover.AfterFrame());
    private void AdvanceHandover(Action<DrawingLayerHandover> step)
    {
        if (State != DrawingDecorationState.AwaitingPresentation || _starting || _mutating || _handover is not { } handover) return;
        _mutating = true;
        try { step(handover); }
        catch (Exception error) { AddError(error); _pendingFallback ??= "Snapshot preparation failed: " + error.Message; }
        finally
        {
            _mutating = false;
            if (_pendingFallback is { } reason) { _pendingFallback = null; Fallback(reason); }
        }
    }
    internal void ActivateSnapshot()
    {
        // The frame that just ended may predate the removal: its layer was not ready yet.
        if (State != DrawingDecorationState.AwaitingPresentation || _suppressedTarget is null) return;
        _mutating = true;
        try
        {
            _deferred!.Activate();
            if (IsDisposed || _pendingFallback is not null) return;
            _origin = _owner.Now(); State = DrawingDecorationState.Native;
            Reason = "The complete subtree snapshot replaced shared pixels after a successful presentation.";
        }
        catch (Exception error) { AddError(error); _pendingFallback ??= "Snapshot activation failed: " + error.Message; }
        finally
        {
            _mutating = false;
            if (_pendingFallback is { } reason) { _pendingFallback = null; Fallback(reason); }
            else if (!IsDisposed) Notify();
        }
    }
    internal void FailPresentation(Exception error)
    { AddError(error); Fallback("The shared removal frame failed; the original subtree was restored."); }
    private class ReservedIndependent(IRenderSurfaceIndependentCompositionFeature inner, DrawingDecorationAnimation owner)
        : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, IRenderSurfaceIndependentCompositionDiagnosticsFeature, IIndependentCompositionGroupCapabilitiesProvider
    {
        public string Backend => inner.Backend;
        public IndependentCompositionCapabilities IndependentCapabilities => ((IIndependentCompositionCapabilitiesProvider)inner).IndependentCapabilities;
        public IndependentCompositionGroupGuarantees GroupGuarantees => (inner as IIndependentCompositionGroupCapabilitiesProvider)?.GroupGuarantees ?? IndependentCompositionGroupGuarantees.None;
        public bool IsReady => (inner as IRenderSurfaceIndependentCompositionDiagnosticsFeature)?.IsReady ?? true;
        public Exception? RenderError => (inner as IRenderSurfaceIndependentCompositionDiagnosticsFeature)?.RenderError;
        public long PresentedFrames => (inner as IRenderSurfaceIndependentCompositionDiagnosticsFeature)?.PresentedFrames ?? 0;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => owner.Publish(inner, bounds, painter);
    }
    private sealed class ReservedNative(IRenderSurfaceNativeCompositionFeature inner, DrawingDecorationAnimation owner)
        : IRenderSurfaceNativeCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider
    {
        public string Backend => inner.Backend;
        public IndependentCompositionCapabilities IndependentCapabilities => ((IIndependentCompositionCapabilitiesProvider)inner).IndependentCapabilities;
        public IndependentCompositionGroupGuarantees GroupGuarantees => (inner as IIndependentCompositionGroupCapabilitiesProvider)?.GroupGuarantees ?? IndependentCompositionGroupGuarantees.None;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => owner.Publish(() => inner.CreateLayer(bounds, painter));
    }
    private sealed class ReservedSpringIndependent(IRenderSurfaceIndependentCompositionFeature inner, DrawingDecorationAnimation owner)
        : ReservedIndependent(inner, owner), IRenderSurfaceIndependentSpringFeature
    {
        public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer layer, IndependentSpringAnimation request)
            => ((IIndependentCompositionSpringLayer)layer).StartSpring(request);
    }
    private void ReservationRevoked(object? sender, EventArgs e)
    { if (_reservation is { } slot) Fallback(slot.RevocationReason ?? "The native slot was revoked."); }
    private void NativeRevoked(object? sender, EventArgs e)
    { if (_lease is { } lease) { AddError(lease.LastError); Fallback(lease.RevocationReason ?? "Native content changed."); } }
    /// <summary>One-way native-to-shared withdrawal, e.g. for external painter/resource changes.
    /// It never polls readiness or automatically promotes the session back to native.</summary>
    public void Invalidate(string reason = "The decorative publication changed.")
    { Check(); Fallback(reason ?? throw new ArgumentNullException(nameof(reason))); }
    private void Fallback(string reason)
    {
        if (IsDisposed) return;
        if (_starting) { _pendingFallback ??= reason; return; }
        if (_mutating) { _pendingFallback ??= reason; return; }
        if (State is DrawingDecorationState.Shared or DrawingDecorationState.Suppressed or DrawingDecorationState.Rejected) return;
        var wasNative = State == DrawingDecorationState.Native; var position = wasNative ? LogicalPosition : _accumulated;
        _mutating = true;
        try
        {
            ReleaseNative(wasNative ? Mode == DrawingDecorationMode.RequireIndependent ? Withdrawal.Restore : Withdrawal.Hold : Withdrawal.Remove);
            Route = IndependentCompositionRoute.Shared;
            if (Mode == DrawingDecorationMode.RequireIndependent)
            {
                ReleaseShared(); _accumulated = position;
                State = DrawingDecorationState.Rejected;
                Reason = "Independent animation required: " + reason;
                return;
            }
            var target = Target;
            if (target is null || target.IsDisposed || !_owner.Contains(target)) { Dispose(); return; }
            if (Blocked(target)) { State = DrawingDecorationState.Suppressed; Reason = "Preserved a local, binding or competing animation contribution: " + reason; return; }
            foreach (var declaration in _declarations)
            {
                var handle = declaration.Start(_owner.Scene, target); _shared.Add(handle);
                if (IsDisposed) { handle.Dispose(); _shared.Remove(handle); return; }
                if (wasNative || position > TimeSpan.Zero)
                {
                    handle.Seek(position);
                    var atHandoff = LogicalPosition;
                    // The next RenderFrame delta may include the entire native-only interval.
                    // Consume only the monotonic time AFTER handoff once, then return to scene deltas.
                    handle.SynchronizeFirstAdvance(() => Nonnegative(LogicalPosition - atHandoff));
                }
                if (_paused) handle.Pause();
                if (IsDisposed) { handle.Dispose(); return; }
            }
            if (Blocked(target)) { ReleaseShared(); State = DrawingDecorationState.Suppressed; Reason = "Preserved new property contributions during shared startup."; }
            else { State = DrawingDecorationState.Shared; Reason = reason; }
        }
        catch (Exception error)
        {
            AddError(error); ReleaseShared();
            if (!IsDisposed) { State = DrawingDecorationState.Suppressed; Reason = "Shared startup could not safely own the group: " + error.Message; }
        }
        finally { _mutating = false; _pendingFallback = null; if (!IsDisposed) Notify(); }
    }
    internal void ChangeMode(DrawingDecorationMode mode)
    {
        if (IsDisposed || Mode == mode) return;
        Mode = mode;
        if (mode == DrawingDecorationMode.RequireIndependent && Route != IndependentCompositionRoute.Independent)
        {
            var position = Position;
            ReleaseNative(State == DrawingDecorationState.Native ? Withdrawal.Restore : Withdrawal.Remove); ReleaseShared(); _accumulated = position;
            State = DrawingDecorationState.Rejected; Route = IndependentCompositionRoute.Shared;
            Reason = "Independent animation required: the current group is not independently scheduled; reactivate to negotiate again.";
            Notify();
        }
        else if (State == DrawingDecorationState.Rejected)
        {
            // Explicitly relaxing a rejected policy can start shared playback, but never polls
            // readiness or promotes a running shared animation to a native layer.
            State = DrawingDecorationState.Starting; _accumulated = TimeSpan.Zero; _origin = _owner.Now(); // shared playback starts anew
            Fallback("Independent-only policy was relaxed; starting shared playback.");
        }
        else if (mode == DrawingDecorationMode.SharedOnly)
            Invalidate("Shared animation was explicitly selected; preserving playback position.");
    }
    private bool Blocked(DrawingElement target) => _declarations.Any(item => item.ProjectionAngle is { } angle ? ProjectionBlocked(target, angle) :
        target.GetValueSourceWithoutAnimation(item.Property) is ValueSource.Local or ValueSource.Binding ||
        target.GetValueSource(item.Property) == ValueSource.Animation &&
            (_shared.FirstOrDefault(handle => !handle.IsDisposed && ReferenceEquals(handle.Property, item.Property)) is not { } owned ||
                target.HasOtherAnimation(item.Property, owned)));
    // A projection animates its Rotate3DTransform: local values there are the base; a binding, a replaced transform or
    // another animation of the same angle owns it.
    private bool ProjectionBlocked(DrawingElement target, BindableProperty angle)
        => target.RenderTransformSource is not Rotate3DTransform projection || projection.GetValueSourceWithoutAnimation(angle) == ValueSource.Binding ||
           projection.GetValueSource(angle) == ValueSource.Animation &&
               !_shared.Any(handle => !handle.IsDisposed && ReferenceEquals(handle.Property, angle) && ReferenceEquals(handle.ValueOwner, projection));
    private void ContributorsChanged(BindableProperty property)
    {
        if (_starting || _mutating || IsDisposed || Target is not { } target || State != DrawingDecorationState.Shared) return;
        if (!Blocked(target)) return;
        _mutating = true;
        try { ReleaseShared(); State = DrawingDecorationState.Suppressed; Reason = "Preserved a new local, binding or competing animation contribution."; }
        finally { _mutating = false; Notify(); }
    }
    internal void ContinueAt(TimeSpan position, bool paused)
    {
        if (paused) Pause();
        _accumulated = position;
        if (_deferred is not null) _deferred.InitialPosition = position;
        foreach (var handle in _shared.ToArray())
            if (!handle.IsDisposed) handle.Seek(position);
    }
    public void Pause()
    {
        Check(); if (IsPaused) return;
        _accumulated = LogicalPosition; _paused = true;
        try { _lease?.Pause(); _lease?.RequestRasterization(_accumulated); foreach (var handle in _shared.ToArray()) if (!handle.IsDisposed) handle.Pause(); }
        catch (Exception error) { AddError(error); Fallback("Native pause failed; preserving shared playback position."); }
    }
    public void Resume()
    {
        Check(); if (!IsPaused) return;
        try { _lease?.Resume(); } catch (Exception error) { AddError(error); Fallback("Native resume failed; preserving shared playback position."); }
        _origin = _owner.Now(); _paused = false;
        foreach (var handle in _shared.ToArray()) if (!handle.IsDisposed) handle.Resume();
    }
    private void SurfaceChanging(object? sender, EventArgs e) => Fallback("The scene surface changed; continuing on the shared clock.");
    private void TargetEnded(object? sender, EventArgs e) => Dispose();
    private void AncestryChanged(object? sender, EventArgs e)
    { if (Target is not { } target || !_owner.Contains(target)) Dispose(); }
    private void Check() { _owner.Check(); if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingDecorationAnimation)); }
    private static TimeSpan Nonnegative(TimeSpan value) => value < TimeSpan.Zero ? TimeSpan.Zero : value;
    private void AddError(Exception? error)
    { if (error is not null && !ReferenceEquals(_lastError, error)) _lastError = _lastError is null ? error : new AggregateException(_lastError, error); }
    private void Notify()
    {
        var handlers = StateChanged;
        if (handlers is not null)
            foreach (EventHandler handler in handlers.GetInvocationList())
                try { handler(this, EventArgs.Empty); } catch (Exception error) { AddError(error); }
    }
    /// <summary>Remove takes the layer away at once. The others keep its pixels in front of the scene until the shared
    /// frame shows the subtree again: moving on in step with shared playback, or back at the model values.</summary>
    private enum Withdrawal { Remove, Hold, Restore }
    private bool CanRetire(DrawingElement? target)
    {
        if (!IsSubtreeReplacement || _nativeTree is not null || target is null || target.IsDisposed || _reservation is not { IsDisposed: false } ||
            _owner.Scene.IsDisposed || !_owner.Scene.HasLiveCompositionSurface) return false;
        return DrawingDecorationScheduler.IsShown(_owner, target);
    }
    private void ReleaseNative(Withdrawal withdrawal = Withdrawal.Remove)
    {
        var target = Target ?? _suppressedTarget;
        var retire = withdrawal != Withdrawal.Remove && CanRetire(target);
        var suppressed = _suppressedTarget; _suppressedTarget = null;
        var foreground = _suppressedForeground; _suppressedForeground = [];
        _deferred = null; _nativeTree = null; _handover = null;
        var lease = _lease; _lease = null; var slot = _reservation; _reservation = null;
        try { _lastSpringState = lease?.ReadSpringState(); _lastSpringDelay = lease?.ReadSpringDelay(); } catch (Exception error) { AddError(error); }
        // A failing application invalidation handler must not prevent native ownership cleanup.
        if (suppressed is not null) try { _owner.RestoreSnapshot(suppressed); } catch (Exception error) { AddError(error); }
        foreach (var element in foreground) try { _owner.RestoreSnapshot(element); } catch (Exception error) { AddError(error); }
        if (lease is not null)
        {
            lease.Revoked -= NativeRevoked;
            var playback = retire ? lease.Withdraw() : null;
            try { lease.Dispose(); } catch (Exception error) { AddError(error); }
            AddError(lease.LastError);
            if (playback is { IsDisposed: false })
                try
                {
                    if (withdrawal == Withdrawal.Restore) playback.StopAtBaselines();
                    slot!.Revoked -= ReservationRevoked; _owner.Retire(target!, playback, slot); slot = null;
                }
                catch (Exception error) { AddError(error); try { playback.Dispose(); } catch (Exception cleanup) { AddError(cleanup); } }
        }
        if (slot is not null) { slot.Revoked -= ReservationRevoked; try { slot.Dispose(); } catch (Exception error) { AddError(error); } AddError(slot.LastError); }
    }
    private void ReleaseShared()
    {
        var handles = _shared.ToArray(); _shared.Clear();
        foreach (var handle in handles) try { handle.Dispose(); } catch (Exception error) { AddError(error); }
    }
    public void Dispose()
    {
        _owner.Scene.Animations.CheckThread(); if (IsDisposed) return;
        var wasNative = State == DrawingDecorationState.Native;
        _accumulated = Position; State = DrawingDecorationState.Stopped; Route = IndependentCompositionRoute.Shared;
        Reason = "The framework released decorative playback.";
        var target = Target; Target = null;
        if (target is not null)
        {
            target.Disposed -= TargetEnded; target.Unloaded -= TargetEnded; target.AncestryChanged -= AncestryChanged;
            target.BindableContributorsChanged -= ContributorsChanged;
        }
        _owner.Scene.CompositionSurfaceChanging -= SurfaceChanging; _owner.Remove(this);
        ReleaseNative(wasNative ? Withdrawal.Restore : Withdrawal.Remove); ReleaseShared(); _declarations = Array.Empty<DrawingStyleAnimation>();
        Notify(); StateChanged = null;
    }
}
