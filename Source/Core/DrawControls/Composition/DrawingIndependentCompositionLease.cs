using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>UI-thread ownership of a qualified native publication. Explicit legacy publishers
/// certify fixed pixels. Framework subtree publishers may retain a painter for coalesced,
/// transactional content replacement; geometry/lifetime changes still revoke the lease.</summary>
public sealed class DrawingIndependentCompositionLease : IDisposable
{
    private readonly List<Action> _unsubscribe = new();
    private readonly List<AncestorSnapshot> _ancestors = new();
    private IndependentCompositionPlayback? _playback;
    private Func<DrawingCompositionPublicationAnalysis>? _validatePublication;
    private DrawingElement? _liveTarget;
    private Action<IDrawingContext>? _livePainter;
    private Func<bool>? _validateLiveContent;
    private DrawingStyleAnimation[] _liveDeclarations = [];
    private IDisposable? _contentWork;
    private IDisposable? _ancestorWork;
    private bool _checkingAncestor;
    private long _contentVersion;
    private DrawingTransformSnapshotPlan? _rasterPlan;
    private Point? _requestedDensity;
    private Func<DrawingTransform?>? _displayReader;
    private Func<IDrawingElement, Rect?>? _caretReader;
    private readonly Func<IndependentCompositionPresentation?> _readPresentation;
    private readonly Dictionary<long, (IDrawingElement? Editor, Rect? Bounds)> _caretVersions = new();
    private (IDrawingElement? Editor, Rect? Bounds) _preparedCaret;
    private bool _hasTextEditors;
    private bool _refreshingContent;
    private bool _hadDisplaySample;
    private bool _ended;
    private bool _physicalTransition;
    internal MicroSugar.Mxui.Animations.SpringMotionSample? SpringState { get; private set; }
    internal MicroSugar.Mxui.Animations.SpringMotionSample? ReadSpringState() => _playback?.SpringState ?? SpringState;
    internal TimeSpan? SpringDelay { get; private set; }
    internal TimeSpan? ReadSpringDelay() => _playback?.SpringDelay ?? SpringDelay;
    internal void RetargetSpring(double target) { if (!IsActive) throw new ObjectDisposedException(nameof(DrawingIndependentCompositionLease)); _playback!.RetargetSpring(target); }
    public bool IsActive => !_ended && _playback is { IsDisposed: false };
    public IndependentCompositionRoute Route { get; private set; } = IndependentCompositionRoute.Shared;
    public string? RevocationReason { get; private set; }
    /// <summary>Cleanup/notification failures are retained even when revocation is triggered
    /// by a native lifecycle callback, where throwing through the callback is unsafe.</summary>
    public Exception? LastError { get; private set; }
    /// <summary>Raised once after subscriptions and native ownership have been withdrawn.
    /// Dispose is silent. Handlers may start shared fallback after checking target/host lifetime.</summary>
    public event EventHandler? Revoked;
    private DrawingIndependentCompositionLease() { _readPresentation = ReadUnscopedPresentation; }
    internal static bool TryStartLive(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        CompositionContentRequirements content, IRenderSurfaceIndependentCompositionFeature? independent,
        DrawingCompositionPublication publication, Action<IDrawingContext> painter, out DrawingIndependentCompositionLease? lease,
        out string reason, out Exception? failure, IRenderSurfaceNativeCompositionFeature? native = null,
        DrawingAnimationControlRequirements controls = DrawingAnimationControlRequirements.None, Func<bool>? validateContent = null, IEnumerable<DrawingElement>? additionalContent = null)
        => TryStartCore(target, declarations, content, independent, publication, painter, out lease, out reason,
            out failure, native, controls, null, allowUnhosted: false, liveContent: true, validateContent: validateContent, additionalContent: additionalContent);

    /// <summary>Analyze the current target, subscribe BEFORE publication, then publish/start
    /// transactionally. False returns a shared-path reason and any publication/cleanup error.
    /// Painter must exclude the animated opacity. Optional host must own the selected feature.</summary>
    public static bool TryStart(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        CompositionContentRequirements content, IRenderSurfaceIndependentCompositionFeature? independent,
        Rect bounds, Action<IDrawingContext> painter, out DrawingIndependentCompositionLease? lease,
        out string reason, out Exception? failure, IRenderSurfaceNativeCompositionFeature? native = null,
        DrawingAnimationControlRequirements controls = DrawingAnimationControlRequirements.None,
        IRenderSurfaceHost? host = null)
        // Compatibility contract: the old explicit publisher certifies fixed, opacity-free,
        // fully bounded surface-overlay pixels. It is never a visual-tree replacement API.
        => TryStartCore(target, declarations, content, independent,
            new DrawingCompositionPublication(bounds, new Rect(0, 0, bounds.Width, bounds.Height),
                DrawingCompositionPlacement.SurfaceOverlay, DrawingCompositionSnapshotGuarantees.FixedDecoration),
            painter, out lease, out reason, out failure, native, controls, host, allowUnhosted: true);

    /// <summary>Strict publisher entry: require explicit snapshot guarantees and verify current
    /// surface clipping/paint slot before allocation and again after observers are installed.
    /// Unknown conditions fall back without executing the painter. This is additive, not replacement.</summary>
    public static bool TryStart(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        CompositionContentRequirements content, IRenderSurfaceIndependentCompositionFeature? independent,
        DrawingCompositionPublication publication, Action<IDrawingContext> painter, out DrawingIndependentCompositionLease? lease,
        out string reason, out Exception? failure, IRenderSurfaceNativeCompositionFeature? native = null,
        DrawingAnimationControlRequirements controls = DrawingAnimationControlRequirements.None, IRenderSurfaceHost? host = null)
        => TryStartCore(target, declarations, content, independent, publication, painter, out lease, out reason,
            out failure, native, controls, host, allowUnhosted: false);

    private static bool TryStartCore(DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        CompositionContentRequirements content, IRenderSurfaceIndependentCompositionFeature? independent,
        DrawingCompositionPublication publication, Action<IDrawingContext> painter, out DrawingIndependentCompositionLease? lease,
        out string reason, out Exception? failure, IRenderSurfaceNativeCompositionFeature? native,
        DrawingAnimationControlRequirements controls, IRenderSurfaceHost? host, bool allowUnhosted, bool liveContent = false, Func<bool>? validateContent = null, IEnumerable<DrawingElement>? additionalContent = null)
    {
        if (painter is null) throw new ArgumentNullException(nameof(painter));
        if (publication is null) throw new ArgumentNullException(nameof(publication));
        // Validation errors belong to the caller, and occur before any subscriptions/allocation.
        if (declarations is null) throw new ArgumentNullException(nameof(declarations));
        var frozen = declarations.ToArray();
        var plan = DrawingAnimationOffloadPlan.Analyze(frozen, target, content, controls, (publication.LiveOpacity || publication.LiveTransform) && liveContent);
        var translation = publication.TransformPlan;
        lease = null; failure = null; reason = plan.Explanation;
        if (publication.LiveOpacity && (!liveContent || frozen.Any(item => !ReferenceEquals(item.Property, DrawingElement.OpacityProperty))))
        { reason = "Live input is restricted to opacity-only presentation with unchanged input geometry."; return false; }
        if (!plan.IsEligible && translation is not { IsEligible: true }) return false;
        var pending = new DrawingIndependentCompositionLease();
        pending._physicalTransition = frozen.Length == 1 && frozen[0].SpringRequest is not null;
        if (liveContent)
        {
            if (publication.LiveTransform)
            {
                var nodes = new Stack<IDrawingElement>(); nodes.Push(target);
                while (nodes.Count != 0)
                { var node = nodes.Pop(); if (node is ITextCaretSource) pending._hasTextEditors = true; if (node is IDrawingContainer container) foreach (var child in container.Children) nodes.Push(child); }
            }
            var paint = painter;
            painter = context =>
            {
                paint(context);
                if (pending._hasTextEditors && target.VisualRoot is DrawingScene scene) pending._preparedCaret = scene.CaptureCaretInSubtree(target);
            };
            pending._liveTarget = target; pending._livePainter = painter; pending._liveDeclarations = frozen;
            pending._validateLiveContent = () =>
            {
                for (IDrawingElement? node = target; node is not null; node = node.VisualParent)
                    if (node is DrawingScene scene)
                    {
                        var current = DrawingSubtreeSnapshot.Analyze(scene, target, publication.TransformPlan, publication.LiveOpacity);
                        return current.IsEligible && current.SurfaceBounds == publication.Bounds && current.LocalBounds == publication.SubtreeBounds && (validateContent?.Invoke() ?? true);
                    }
                return false;
            };
        }
        IndependentCompositionPlayback? playback = null;
        try
        {
            pending._validatePublication = () => publication.Analyze(target, host?.Surface.Info, allowUnhosted);
            var qualification = pending._validatePublication();
            if (!qualification.IsEligible) { reason = qualification.Explanation; return false; }
            pending.Observe(target, host, additionalContent);
            if (pending._ended) { reason = pending.RevocationReason!; return false; }
            // Snapshot contributions AFTER observers are installed, never reuse a stale plan.
            plan = DrawingAnimationOffloadPlan.Analyze(frozen, target, content, controls, (publication.LiveOpacity || publication.LiveTransform) && liveContent);
            if (translation is not null)
            {
                IDrawingElement? node = target;
                while (node is not null && node is not DrawingScene) node = node.VisualParent;
                if (node is not DrawingScene scene) { reason = "Translation target left its scene."; return false; }
                translation = DrawingTransformSnapshotPlan.Analyze(scene, target, frozen, translation.IncludesScale);
                if (!translation.IsEligible) { reason = translation.Reason; return false; }
            }
            qualification = pending._validatePublication!();
            if (!qualification.IsEligible) { reason = qualification.Explanation; return false; }
            var selection = translation?.SelectBackend(independent, native) ?? plan.SelectForSurface(independent, native, host?.Surface.Info);
            reason = selection.Reason;
            if (pending._ended) { reason = pending.RevocationReason!; return false; }
            if (!selection.TryStart(publication.Bounds, painter, translation?.Baselines ?? plan.Baselines, out playback, out failure)) return false;
            if (playback!.IsDisposed || pending._ended)
            { reason = pending.RevocationReason ?? "The published layer became stale during startup."; return false; }
            pending._playback = playback; playback = null;
            if (publication.LiveOpacity && !pending._playback.CanUpdateContent) { reason = "Interactive opacity requires a transactional live-content layer."; return false; }
            if (publication.LiveTransform)
            {
                if (!liveContent || translation is not { IsEligible: true } || !pending._playback.CanUpdateContent ||
                    !pending._playback.CanReadPresentedTransform || target.IndependentDisplayTransform is not null)
                { reason = "Interactive transforms require live content and authoritative submitted-frame geometry."; return false; }
                var local = publication.SubtreeBounds!.Value;
                var origin = new Point(publication.Bounds.X - local.X, publication.Bounds.Y - local.Y);
                if (translation.IsProjection)
                {
                    // The affine RenderTransform stays the model baseline; the presented homography replaces the projection.
                    if (pending._hasTextEditors || target.IndependentDisplayProjection is not null ||
                        !pending._playback.CanReadPresentedProjection)
                    { reason = "Interactive projections require presented homographies and no moving text editors."; return false; }
                    var baseline = translation.BaselineTransform;
                    pending._projectionReader = () => pending.ReadPresentedProjection(origin, local, baseline);
                    target.IndependentDisplayProjection = pending._projectionReader;
                }
                else
                {
                    pending._displayReader = () => pending.ReadPresentedTransform(origin, local);
                    target.IndependentDisplayTransform = pending._displayReader;
                }
                if (pending._hasTextEditors && !translation.IsProjection)
                {
                    if (pending._playback.ContentVersion <= 0) { reason = "Moving editors require versioned submitted content geometry."; return false; }
                    pending.RecordCaretVersion();
                    pending._caretReader = editor => pending.ReadPresentedCaret(editor);
                    target.IndependentCaretGeometry = pending._caretReader;
                }
            }
            if (liveContent && translation is { IncludesScale: true, Rasterization: DrawingAnimationRasterization.CachedPixels })
            { pending._rasterPlan = translation; pending._playback.Completed += pending.PlaybackCompleted; }
            pending.Route = selection.Route; lease = pending; return true;
        }
        catch (Exception error) { failure = error; reason = error.Message; return false; }
        finally
        {
            if (lease is null)
            {
                pending.End(reason, false);
                pending.StopObserving();
                try { playback?.Dispose(); } catch (Exception error) { failure = Combine(failure, error); }
                failure = Combine(failure, pending.LastError);
            }
        }
    }
    private Func<DrawingProjectiveTransform?>? _projectionReader;
    /// <summary>Element-local projection of the presented layer: surface = layout + baseline + projection(p), with the layer's
    /// image-local origin at the captured local bounds. Null keeps the model projection (no presented sample yet).</summary>
    private DrawingProjectiveTransform? ReadPresentedProjection(Point origin, Rect local, DrawingTransform baseline)
    {
        var state = DrawingPresentationScope.SampleValue(this, _readPresentation);
        return state is { Projection: { } shown }
            ? DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(-origin.X - baseline.OffsetX, -origin.Y - baseline.OffsetY))
                .Concat(shown).Concat(DrawingTransform.Translation(-local.X, -local.Y))
            : null;
    }
    private DrawingTransform? ReadPresentedTransform(Point origin, Rect local)
    {
        var state = DrawingPresentationScope.SampleValue(this, _readPresentation);
        return state is { } shown ? DrawingTransform.Translation(-origin.X, -origin.Y).Concat(shown.Transform).Concat(DrawingTransform.Translation(-local.X, -local.Y)) : null;
    }
    internal IndependentCompositionPresentation? ReadUnscopedPresentation()
    {
        if (_ended) return null;
        if (!IsActive) { End("The native input layer was retired; restoring shared input.", true); return null; }
        try
        {
            if (_playback!.TryGetPresentation(out var state))
            {
                _hadDisplaySample = true;
                return state;
            }
            if (_hadDisplaySample) End("The submitted input geometry is no longer available.", true);
        }
        catch (Exception error)
        {
            LastError = Combine(LastError, error);
            End("The native presented-input source failed; restoring shared coordinates.", true);
        }
        return null;
    }
    private Rect? ReadPresentedCaret(IDrawingElement editor)
    {
        var state = DrawingPresentationScope.SampleValue(this, _readPresentation);
        if (state is not { } shown) return null;
        if (_caretVersions.TryGetValue(shown.ContentVersion, out var caret)) return ReferenceEquals(editor, caret.Editor) ? caret.Bounds : null;
        End("The submitted text geometry is no longer retained; restoring shared input.", true); return null;
    }
    private void RecordCaretVersion()
    {
        if (!_hasTextEditors || _playback is not { } playback) return;
        _caretVersions[playback.ContentVersion] = _preparedCaret;
        if (_caretVersions.Count > 16)
        {
            var shown = playback.TryGetPresentation(out var current) ? current.ContentVersion : -1;
            foreach (var version in _caretVersions.Keys.OrderBy(value => value).Where(value => value != shown).Take(_caretVersions.Count - 16).ToArray()) _caretVersions.Remove(version);
        }
    }

    /// <summary>Explicit withdrawal for external painter/resources/bounds changes. Built-in
    /// scene resize/detach and optional host state changes are already observed. No auto-retry.</summary>
    public void Invalidate(string reason = "The decorative publication changed.")
        => End(reason ?? throw new ArgumentNullException(nameof(reason)), true);
    public void Pause() => Control(true);
    public void Resume() => Control(false);
    private void Control(bool pause)
    {
        if (!IsActive)
        { End("The native publication is no longer active.", true); throw new ObjectDisposedException(nameof(DrawingIndependentCompositionLease)); }
        try { if (pause) _playback!.Pause(); else _playback!.Resume(); }
        catch (Exception error)
        { LastError = error; End("Native playback control failed.", true); System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(LastError!).Throw(); }
    }
    public void Dispose()
    {
        var alreadyEnded = _ended;
        End("The publisher released the decoration.", false);
        Revoked = null;
        if (!alreadyEnded && LastError is { } error) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
    /// <summary>Framework sessions keep the withdrawn pixels until the shared frame replaces them. The playback is offered
    /// once, during Revoked or Withdraw; whatever is not taken is released before the call returns.</summary>
    internal bool OffersPlayback { get; set; }
    private IndependentCompositionPlayback? _offered;
    internal IndependentCompositionPlayback? TakePlayback() { var playback = _offered; _offered = null; return playback; }
    internal IndependentCompositionPlayback? Withdraw()
    {
        if (_ended) return TakePlayback();
        var offers = OffersPlayback; OffersPlayback = true; Withdrawing = true;
        try { End("The publisher released the decoration.", false); return TakePlayback(); }
        finally { OffersPlayback = offers; Withdrawing = false; Revoked = null; }
    }
    private bool Withdrawing { get; set; }
    private void End(string reason, bool notify)
    {
        if (_ended) return;
        _ended = true; RevocationReason = reason; Route = IndependentCompositionRoute.Shared;
        // Withdraw all ownership before invoking backend/application code, including reentrancy.
        var playback = _playback; _playback = null;
        try { if (playback is { IsDisposed: false }) { SpringState = playback.SpringState; SpringDelay = playback.SpringDelay; } } catch (Exception error) { LastError = Combine(LastError, error); }
        if (playback is not null) playback.Completed -= PlaybackCompleted;
        var handlers = notify && playback is not null ? Revoked : null; Revoked = null;
        StopObserving();
        if (OffersPlayback && playback is { IsDisposed: false } && (handlers is not null || Withdrawing)) _offered = playback;
        else Release(playback);
        if (handlers is not null)
            foreach (EventHandler handler in handlers.GetInvocationList())
                try { handler(this, EventArgs.Empty); } catch (Exception error) { LastError = Combine(LastError, error); }
        if (!Withdrawing) Release(TakePlayback());
    }
    private void Release(IndependentCompositionPlayback? playback)
    { try { playback?.Dispose(); } catch (Exception error) { LastError = Combine(LastError, error); } }
    private void StopObserving()
    {
        if (_liveTarget is { } target && ReferenceEquals(target.IndependentDisplayTransform, _displayReader)) target.IndependentDisplayTransform = null;
        if (_liveTarget is { } projected && ReferenceEquals(projected.IndependentDisplayProjection, _projectionReader)) projected.IndependentDisplayProjection = null;
        _projectionReader = null;
        if (_liveTarget is { } textTarget && ReferenceEquals(textTarget.IndependentCaretGeometry, _caretReader)) textTarget.IndependentCaretGeometry = null;
        _caretReader = null; _caretVersions.Clear(); _preparedCaret = default;
        _displayReader = null;
        var subscriptions = _unsubscribe.ToArray(); _unsubscribe.Clear(); _ancestors.Clear(); _validatePublication = null;
        var validation = _ancestorWork;
        _ancestorWork = null;
        try { validation?.Dispose(); } catch (Exception error) { LastError = Combine(LastError, error); }
        var work = _contentWork; _contentWork = null; _liveTarget = null; _livePainter = null; _validateLiveContent = null; _liveDeclarations = []; _rasterPlan = null; _requestedDensity = null;
        try { work?.Dispose(); } catch (Exception error) { LastError = Combine(LastError, error); }
        foreach (var unsubscribe in subscriptions)
            try { unsubscribe(); } catch (Exception error) { LastError = Combine(LastError, error); }
    }
    private static Exception? Combine(Exception? first, Exception? next)
        => first is null ? next : next is null || ReferenceEquals(first, next) ? first : new AggregateException(first, next);

    private void Observe(DrawingElement target, IRenderSurfaceHost? host, IEnumerable<DrawingElement>? additionalContent)
    {
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        var pending = new Stack<IDrawingElement>(); pending.Push(target);
        if (additionalContent is not null) foreach (var foreground in additionalContent) pending.Push(foreground);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!seen.Add(node) || seen.Count > 1024 || node is not DrawingElement element || node.IsDisposed)
            { End("The decoration subtree cannot be observed safely.", false); return; }
            ObserveElement(element, true);
            if (node is IDrawingContainer container)
            {
                if (container.Children.Count > 1024 - seen.Count - pending.Count)
                { End("The decoration observation budget was exceeded.", false); return; }
                if (container.Children is not IDrawingCollectionChangeNotifier changes)
                { End("The decoration child collection has no change notifications.", false); return; }
                changes.ContentsChanged += Changed; _unsubscribe.Add(() => changes.ContentsChanged -= Changed);
                foreach (var child in DrawingElementCollection.SnapshotOf(container.Children)) pending.Push(child);
            }
        }
        // Visual and appearance ancestry both affect the validity of the fixed pixels.
        pending.Push(target);
        var ancestors = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!ancestors.Add(node)) continue;
            if (ancestors.Count > 1024 || node is not DrawingElement element || node.IsDisposed)
            { End("The decoration ancestry cannot be observed safely.", false); return; }
            if (!seen.Contains(node)) ObserveElement(element, false);
            if (!seen.Contains(node) && node is IDrawingContainer { Children: IDrawingCollectionChangeNotifier membership })
            {
                membership.ContentsChanged += Changed;
                _unsubscribe.Add(() => membership.ContentsChanged -= Changed);
            }
            if (node is DrawingScene scene)
            {
                if (scene.GetRenderFeature<IRenderSurfacePresentedTextInputFeature>() is { } caretBridge)
                {
                    void CaretBridgeChanged(object? sender, EventArgs args)
                    { if (!caretBridge.IsBound) { LastError = Combine(LastError, caretBridge.LastError); End("The native IME-anchor bridge was unbound or failed.", true); } }
                    caretBridge.Changed += CaretBridgeChanged; _unsubscribe.Add(() => caretBridge.Changed -= CaretBridgeChanged);
                }
                if (!scene.CanPublishIndependentComposition)
                { End("The scene surface is unavailable or changing.", false); return; }
                scene.CompositionSurfaceChanging += Changed;
                _unsubscribe.Add(() => scene.CompositionSurfaceChanging -= Changed);
            }
            if (node.VisualParent is { } visual) pending.Push(visual);
            if (node.LogicalParent is { } logical) pending.Push(logical);
            if (node.TemplatedParent is { } template) pending.Push(template);
        }
        if (host is not null)
        {
            host.StateChanged += Changed; _unsubscribe.Add(() => host.StateChanged -= Changed);
            if (!host.IsVisible || !host.Surface.IsAvailable) End("The composition host is unavailable or hidden.", false);
        }
    }
    private void ObserveElement(DrawingElement element, bool content)
    {
        element.Disposed += Changed; _unsubscribe.Add(() => element.Disposed -= Changed);
        element.Unloaded += Changed; _unsubscribe.Add(() => element.Unloaded -= Changed);
        EventHandler sizeChanged = content ? ContentChanged : Changed;
        element.SizeChanged += sizeChanged; _unsubscribe.Add(() => element.SizeChanged -= sizeChanged);
        element.AncestryChanged += Changed; _unsubscribe.Add(() => element.AncestryChanged -= Changed);
        void ContributionChanged(BindableProperty property)
        {
            if (_physicalTransition && ReferenceEquals(element, _liveTarget) && ReferenceEquals(property, DrawingElement.OpacityProperty) &&
                element.GetValueSourceWithoutAnimation(property) is not (ValueSource.Local or ValueSource.Binding) && element.GetValueSource(property) != ValueSource.Animation) return;
            if (_livePainter is not null && content && (!ReferenceEquals(element, _liveTarget) || !_liveDeclarations.Any(item => ReferenceEquals(item.Property, property)))) ContentChanged(element, EventArgs.Empty);
            else ContributorsChanged(property);
        }
        element.BindableContributorsChanged += ContributionChanged;
        _unsubscribe.Add(() => element.BindableContributorsChanged -= ContributionChanged);
        if (content) { element.Invalidated += ContentChanged; _unsubscribe.Add(() => element.Invalidated -= ContentChanged); }
        else
        {
            _ancestors.Add(new(element));
            element.Invalidated += AncestorChanged; _unsubscribe.Add(() => element.Invalidated -= AncestorChanged);
        }
        if (element is IStyleable style)
        {
            EventHandler handler = content ? ContentChanged : AncestorStyleChanged;
            style.StyleChanged += handler; _unsubscribe.Add(() => style.StyleChanged -= handler);
        }
    }
    private void ContentChanged(object? sender, EventArgs args)
    {
        try { QueueContentRefresh(sender, args); }
        catch (Exception error) { LastError = Combine(LastError, error); End("Live content could not be validated or scheduled.", true); }
    }
    private void QueueContentRefresh(object? sender, EventArgs args)
    {
        if (_ended) return;
        if (_liveTarget is not { } target || _livePainter is null || _playback is not { CanUpdateContent: true }) { Changed(sender, args); return; }
        if (_validateLiveContent?.Invoke() != true) { End("The live subtree changed its content eligibility or capture bounds.", true); return; }
        _contentVersion++;
        if (_refreshingContent) return;
        if (_contentWork is not null) return;
        for (IDrawingElement? node = target; node is not null; node = node.VisualParent)
            if (node is DrawingScene scene)
            {
                _contentWork = scene.ScheduleBeforeRender(target, RefreshContent, () => End("Content refresh was canceled by the scene lifetime.", true));
                if (_contentWork is null) End("A live scene is required for content refresh.", true);
                return;
            }
        End("The live content left its scene.", true);
    }
    private void RefreshContent()
    {
        _contentWork = null;
        if (!IsActive || _livePainter is not { } painter) return;
        _refreshingContent = true;
        try
        {
            if (_validatePublication?.Invoke() is not { IsEligible: true } || _validateLiveContent?.Invoke() != true) { End("Live content no longer fits the published geometry or paint slot.", true); return; }
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var version = _contentVersion;
                void Capture(IDrawingContext context)
                {
                    painter(context);
                    if (!IsActive || version != _contentVersion || _validatePublication?.Invoke() is not { IsEligible: true } || _validateLiveContent?.Invoke() != true)
                        throw new InvalidOperationException("Content changed during native replacement; previous pixels were retained.");
                }
                try
                {
                    if (_requestedDensity is { } density) { _playback!.RasterizeContent(density, Capture); _requestedDensity = null; }
                    else _playback!.UpdateContent(Capture);
                    RecordCaretVersion(); return;
                }
                catch when (attempt == 0 && IsActive && version != _contentVersion) { }
            }
        }
        catch (Exception error) { LastError = Combine(LastError, error); }
        finally { _refreshingContent = false; }
    }
    private void PlaybackCompleted(object? sender, EventArgs args) => RequestRasterization(TimeSpan.MaxValue);
    internal void RequestRasterization(TimeSpan position)
    {
        if (!IsActive || _rasterPlan is not { } plan || _playback is not { CanRasterizeContent: true }) return;
        double Axis(CompositionProperty<double> property)
        {
            var baseline = plan.Baselines.FirstOrDefault(value => ReferenceEquals(value.Property, property))?.Value ?? 1;
            return plan.Requests.FirstOrDefault(value => ReferenceEquals(value.Property, property))?.Sample(position, baseline) ?? baseline;
        }
        var density = new Point(Math.Max(1, Math.Abs(Axis(CompositionVisual.ScaleXProperty))), Math.Max(1, Math.Abs(Axis(CompositionVisual.ScaleYProperty))));
        if (_playback.RasterScale is { } current && current.Equals(density)) return;
        _requestedDensity = density; ContentChanged(this, EventArgs.Empty);
    }
    private void Changed(object? sender, EventArgs e) => End("Decoration content, ancestry or host lifetime changed.", true);
    private void ContributorsChanged(BindableProperty property) => End("A decoration style or binding contributor changed.", true);
    private void AncestorStyleChanged(object? sender, EventArgs args)
    {
        // A style notification can precede layout without changing any published pixels.
        // Keep the current clock and layer until the settled presentation can be checked.
        if (_ended || _checkingAncestor || _ancestorWork is not null) return;
        var ancestor = sender as DrawingElement;
        IDrawingElement? root = ancestor;
        while (root is not null and not DrawingScene) root = root.VisualParent;
        if (ancestor is null || root is not DrawingScene scene)
        {
            Changed(sender, args);
            return;
        }
        try
        {
            _ancestorWork = scene.ScheduleBeforeRender(ancestor, RecheckAncestor,
                () => End("The ancestor validation lost its scene.", true));
            if (_ancestorWork is null) Changed(sender, args);
        }
        catch (Exception error)
        {
            LastError = Combine(LastError, error);
            End("Could not schedule ancestor validation.", true);
        }
    }

    private void RecheckAncestor()
    {
        _ancestorWork = null;
        if (!IsActive) return;
        _checkingAncestor = true;
        try { AncestorChanged(null, EventArgs.Empty); }
        finally { _checkingAncestor = false; }
    }

    private void AncestorChanged(object? sender, EventArgs e)
    {
        if (_ended) return;
        try
        {
            if (_validatePublication?.Invoke() is { IsEligible: false } qualification)
            { End(qualification.Explanation, true); return; }
            foreach (var snapshot in _ancestors)
                if (!snapshot.IsCurrent) { End("An ancestor layout or presentation transform changed.", true); return; }
        }
        catch (Exception error) { LastError = error; End("An ancestor presentation could not be validated.", true); }
    }
    private sealed class AncestorSnapshot
    {
        private readonly DrawingElement _element;
        private readonly Rect _bounds;
        private readonly DrawingTransform _model, _presentation;
        private readonly double _opacity;
        public AncestorSnapshot(DrawingElement element)
        {
            _element = element; _bounds = element.LayoutRect;
            _model = ((IDrawingResolvedTransform)element).EffectiveRenderTransform;
            _presentation = ((IDrawingPresentationState)element).PresentationTransform;
            _opacity = ((IDrawingPresentationState)element).PresentationOpacity;
        }
        public bool IsCurrent => !_element.IsDisposed && _element.LayoutRect.Equals(_bounds) &&
            ((IDrawingResolvedTransform)_element).EffectiveRenderTransform.Equals(_model) &&
            ((IDrawingPresentationState)_element).PresentationTransform.Equals(_presentation) &&
            ((IDrawingPresentationState)_element).PresentationOpacity.Equals(_opacity);
    }
}
