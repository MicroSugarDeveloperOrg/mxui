using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A handler-free drawing tree sharing one surface. UI-thread only.
/// Owns logical focus and per-pointer capture; native capture is supplied by the mounting adapter.</summary>
public sealed partial class DrawingScene : DrawingElement, IDrawingImageResourceHost, IDrawingContent, IDrawingCursorSource, IDrawingContinuationDamageSource, IDrawingRegionDamageSource,
    ITextInputTarget, ITextCaretSource, ITextEditingStateSource, ITextSelectionTarget,
    ITextCompositionRegionTarget, ITextEditMenuSource, IDrawingScene, IDrawingStyleScopeTarget, IDrawingScopedFrameScheduler, IDrawingFrameClock, IDrawingUpdateHost, IDrawingInvalidationHost, IDrawingDataTemplateFallbackHost, IDrawingTreeRevisionHost, IDrawingPointerPresence, IDrawingPointerPosition, IDrawingSemanticInvalidationSource
{
    private bool _semanticDirty = true;
    bool IDrawingSemanticInvalidationSource.ConsumeSemanticInvalidation()
    {
        var dirty = _semanticDirty;
        _semanticDirty = false;
        return dirty;
    }
    internal void InvalidateSemanticSnapshot()
    {
        _semanticDirty = true;
        if (!HasPendingDamage && !_frameContinuationRequested) RequestContinuationFrame();
    }
    public override Type? ChildClipStateOwner => typeof(DrawingScene);
    private readonly DrawingDamageTracker _damage = new();
    private long _visualTreeVersion;
    private long _geometryVersion;
    private bool _preparationDirty = true;
    internal long VisualTreeVersion => _visualTreeVersion;
    internal long GeometryVersion => _geometryVersion;
    internal IDisposable BeginDamageUpdate(IDrawingElement source) => _damage.BeginUpdate(this, source);
    private SceneRenderer? _activeSceneRenderer;
    private bool _detachingRenderer, _pendingRendererCleanup;
    internal bool IsRendering { get; private set; }
    [ThreadStatic] private static int _snapshotPaintDepth;
    internal static bool IsPaintingSnapshot => _snapshotPaintDepth != 0;
    private bool _subtreeReplacementFrame;
    internal event EventHandler? SharedContentPresented;
    internal event EventHandler? RenderSurfaceAttached;
    internal void InvalidateSubtreeReplacement()
    { _subtreeReplacementFrame = true; InvalidateFor(this); }
    internal void PaintSubtreeSnapshot(IDrawingContext context, DrawingElement target, Rect local, bool excludeRootTransform = false, bool ownContentOnly = false)
    {
        if (_activeSceneRenderer is null || SurfaceInfo is not { } info) throw new InvalidOperationException("A mounted renderer is required.");
        _activeSceneRenderer.PaintSnapshot(context, target, local, info, excludeRootTransform, ownContentOnly);
    }
    /// <summary>Paints what this region of the scene shows, optionally without some elements.</summary>
    internal void PaintRegion(IDrawingContext context, Rect region, IReadOnlyCollection<DrawingElement>? without = null)
    {
        if (_activeSceneRenderer is null || SurfaceInfo is not { } info) throw new InvalidOperationException("A mounted renderer is required.");
        _activeSceneRenderer.PaintRegion(context, region, info, without);
    }
    /// <summary>Paints what is behind the content, and returns the area around it that is known to be opaque.</summary>
    internal Rect? PaintBackdrop(IDrawingContext context, Rect region, DrawingElement content, IReadOnlyCollection<DrawingElement> without)
    {
        using var opaque = DrawingOpaqueFill.Watch(content, region);
        PaintRegion(context, region, without);
        return opaque.Area;
    }
    internal bool PrepareSubtreeSnapshot(IDrawingContext context, DrawingElement target)
        => _activeSceneRenderer?.PrepareSnapshot(context, target) ?? throw new InvalidOperationException("A mounted renderer is required.");
    void IDrawingTreeRevisionHost.VisualTreeChanged() => VisualTreeChanged();
    internal void VisualTreeChanged(IDrawingElement? changedOwner = null)
    { _visualTreeVersion++; _geometryVersion++; _preparationDirty = true; _activeSceneRenderer?.InvalidatePreparationTree(changedOwner); }
    private void ReleaseSurfaceDrawingResources(bool densityOnly)
    {
        _preparationDirty = true;
        using var boundary = new DrawingResourceReleaseScope(densityOnly);
        ReleaseDrawingResources();
    }
    private int _updateDepth;
    private int _layoutBatchDepth;
    private bool _updateInvalidated;
    private bool _frameContinuationRequested;
    internal IDisposable? EnterLayoutBatch()
    {
        if (IsDisposed || _layoutBatchDepth > 0) return null;
        _layoutBatchDepth++;
        var updates = BeginUpdate();
        var styles = DrawingStyles.BeginUpdate();
        return new LayoutBatchScope(this, updates, styles);
    }
    private sealed class LayoutBatchScope(DrawingScene owner, IDisposable updates, IDisposable styles) : IDisposable
    {
        private DrawingScene? _owner = owner;
        public void Dispose()
        {
            if (_owner is null) return;
            var scene = _owner; _owner = null;
            try { styles.Dispose(); }
            finally
            {
                try { updates.Dispose(); }
                finally { scene._layoutBatchDepth--; }
            }
        }
    }
    private bool _animationOnly;
    internal void RequestContinuationFrame(bool animation = false)
    {
        _animationOnly = animation && (!_frameContinuationRequested || _animationOnly);
        _frameContinuationRequested = true;
        InvalidateVisualFromDescendant();
    }
    /// <summary>Coalesce scene invalidation/input synchronization while changing a tree on the
    /// UI thread. Property, style and tree callbacks remain synchronous; damage is still recorded
    /// for every mutation. The outermost scope publishes one invalidation.</summary>
    public IDisposable BeginUpdate()
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
        if (++_updateDepth == 1) TrackOpenUpdate();
        return new UpdateScope(this);
    }
    protected override void OnInvalidated()
    {
        if (_updateDepth > 0) { _updateInvalidated = true; return; }
        base.OnInvalidated();
    }
    private sealed class UpdateScope(DrawingScene scene) : IDisposable
    {
        private DrawingScene? _scene = scene;
        public void Dispose()
        {
            var owner = _scene; _scene = null;
            if (owner is null) return;
            if (--owner._updateDepth != 0) return;
            owner.UntrackOpenUpdate();
            owner.PublishUpdate();
        }
    }
    private void PublishUpdate()
    {
        if (!_updateInvalidated) return;
        _updateInvalidated = false;
        // Before-paint invalidations may already be consumed. Animation/callback
        // continuation must survive even when opacity zero has no current ink.
        if (!IsDisposed && (_damage.HasPending || _frameContinuationRequested)) OnInvalidated();
    }
    /// <summary>Explicit, scene-local effect handlers. Register custom types before rendering them.</summary>
    public DrawingEffectRegistry EffectHandlers { get; } = BuiltInDrawingEffectHandlers.Create();
    /// <summary>Bounded decoded-image cache shared by image controls in this scene.</summary>
    public DrawingImageCache ImageCache { get; } = new();
    private IDrawingImageSourceLoader? _imageSourceLoader;
    private event EventHandler? _imageSourceLoaderChanged;
    event EventHandler? IDrawingImageResourceHost.ImageSourceLoaderChanged
    {
        add => _imageSourceLoaderChanged += value;
        remove => _imageSourceLoaderChanged -= value;
    }
    /// <summary>Optional scene-wide image loader inherited by drawing image controls.
    /// A control's own loader takes precedence. The caller retains ownership of the loader.</summary>
    public IDrawingImageSourceLoader? ImageSourceLoader
    {
        get => _imageSourceLoader;
        set
        {
            if (ReferenceEquals(_imageSourceLoader, value)) return;
            _imageSourceLoader = value;
            try
            {
                var notifications = new DrawingNotificationBatch();
                if (_imageSourceLoaderChanged is { } changed)
                    foreach (EventHandler handler in changed.GetInvocationList()) notifications.Run(() => handler(this, EventArgs.Empty));
                notifications.ThrowIfAny();
            }
            finally { InvalidateMeasure(); }
        }
    }
    private long _layerBudgetBytes = 256L * 1024 * 1024;
    /// <summary>Maximum estimated simultaneous full-surface RGBA layer bytes per frame.</summary>
    public long LayerBudgetBytes
    {
        get => _layerBudgetBytes;
        set
        {
            if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            _layerBudgetBytes = value;
            InvalidateVisual();
        }
    }
    /// <summary>Pending scene-space damage; null means a full repaint is required.</summary>
    public Rect? PendingDamage => _damage.Pending;
    IReadOnlyList<Rect>? IDrawingRegionDamageSource.PendingDamageRegions => _damage.PendingRegions;
    /// <summary>True when pixel damage (partial or full) is pending; false for continuation-only frames.</summary>
    public bool HasPendingDamage => _damage.HasPending;
    internal void RecordDamage(IDrawingElement source)
    {
        if (!DrawingElement.IsAppearanceOnlyInvalidation) { _semanticDirty = true; _preparationDirty = true; }
        if (!DrawingElement.IsBoundsInvariantInvalidation) _geometryVersion++;
        // Decorative visuals are not control children and may extend outside control ink bounds.
        // Until their bounds participate in partial-damage capture, force a full host clip while
        // still recording the real source for enclosing effect-epoch invalidation.
        if (_compositionElements.Count > 0) _damage.Record(this, this);
        if (_visualBrushTargets is { Count: > 0 } && AffectsVisualBrush(source)) _damage.Record(this, this);
        _damage.Record(this, source);
    }
    void IDrawingInvalidationHost.RecordInvalidation(IDrawingElement source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (!IsDisposed && !source.IsDisposed && ReferenceEquals(DrawingTree.GetVisualTreeRoot(source), this)) RecordDamage(source);
    }
    internal void InvalidateFor(IDrawingElement source)
    { RecordDamage(source); InvalidateVisualFromDescendant(); }
    public DrawingAnimationClock Animations { get; }
    /// <summary>Optional text clipboard override for self-drawn editors. The application owns it;
    /// the drawing scene does not create a native Controls dependency. When left <c>null</c>,
    /// consuming controls fall back to the application-level clipboard
    /// (<c>MxuiApplication.SharedApplication.Clipboard</c>) — an explicit assignment always wins
    /// (unit-test doubles / custom implementations).</summary>
    public ITextClipboard? TextClipboard { get; set; }
    /// <summary>Optional UI dispatcher for asynchronous clipboard completion. An initialized
    /// application dispatcher is used when this is null.</summary>
    public IMxuiDispatcher? TextClipboardDispatcher { get; set; }
    public DrawingElementCollection Children { get; }
    IDrawingElementCollection IDrawingContainer.Children => Children;
    private readonly Dictionary<int, PointerCapture> _captures = new();
    private sealed class PointerCapture(IDrawingElement target)
    {
        internal IDrawingElement Target = target;
        internal bool IsMouse;
        internal bool SuppressContactTap;
        internal int PressedButtons;
        internal bool Releasing;
    }
    private IDrawingElement? _hovered, _focused;
    private readonly List<IDrawingElement> _pointerOverPath = new();
    private int _pointerOverVersion;
    private readonly List<DrawingControl> _hoverStyleChain = new();
    // Native startup activation has no input modality yet. Preserve programmatic
    // focus, but let the first pointer input suppress its keyboard-only outline.
    private bool? _focusVisible;
    private Point? _cursorPosition;
    public Point? MousePosition => _cursorPosition;
    public CursorShape? CurrentCursor { get; private set; }
    public event EventHandler? CursorChanged;
    private Action? _validateStyleInput;
    private bool _pointerLayoutPending;
    private bool DeferStyleInput() => _cursorPosition is not null && DrawingStyleUpdateBatch.Defer(this, _validateStyleInput ??= ValidateInput);
    private void UpdateCursor()
    {
        if (DeferStyleInput()) return;
        CursorShape? cursor = null;
        if (_cursorPosition != null && !IsDisposed && IsVisible)
        {
            // Passive visuals can specify their own cursor only outside capture.
            for (var element = MouseCaptureTarget is null && _cursorPosition is Point point ? HitTestCore(point, forCursor: true) : _hovered; element != null; element = element.VisualParent)
            {
                if (element.Cursor.HasValue) { cursor = element.Cursor; break; }
                if (element is DrawingElement handle && DrawingOverlayPopup.GetIsMoveHandle(handle) &&
                    DrawingOverlayPopup.MoveOwner(_hovered) is not null) { cursor = CursorShape.SizeAll; break; }
            }
            cursor ??= Cursor;
        }
        if (CurrentCursor == cursor) return;
        CurrentCursor = cursor; CursorChanged?.Invoke(this, EventArgs.Empty);
    }
    /// <summary>Scene position of the latest pointer move or press, any device (standard Pointer popup placement).</summary>
    internal Point? LastPointerPosition { get; private set; }
    private int _mousePointerId;
    private IDrawingElement? MouseCaptureTarget =>
        _captures.TryGetValue(_mousePointerId, out var capture) && capture.IsMouse ? capture.Target : null;

    private void TrackCursor(PointerEventArgs? e)
    {
        if (e?.Device != PointerDeviceType.Mouse) return;
        _mousePointerId = e.PointerId ?? 0;
        _cursorPosition = e.X is double x && e.Y is double y &&
            new Rect(0, 0, LayoutRect.Width, LayoutRect.Height).Contains(x, y) ? new Point(x, y) : null;
    }
    private bool _validating, _rendererAttached;
    private bool _presented;
    /// <summary>Exclusive presentation lease shared by platform adapters, including hidden mounts.</summary>
    public IDisposable AcquirePresentation()
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
        if (_presented) throw new InvalidOperationException("Scene already mounted.");
        _presented = true; return new Presentation(this);
    }
    private sealed class Presentation(DrawingScene scene) : IDisposable
    {
        private bool _disposed;
        public void Dispose() { if (_disposed) return; _disposed = true; scene._presented = false; }
    }
    public IDrawingElement? FocusedElement => _focused;
    // SetHover commits the new leaf before dispatching exit/enter. Subtree chrome
    // must not interpret a sibling-to-sibling leaf exit as leaving the viewport.
    public bool IsMouseOver(IDrawingElement element)
    {
        if (DrawingTree.GetVisualRoot(element) is IDrawingPointerPresence peer && !ReferenceEquals(peer,this))
            return peer.IsMouseOver(element);
        for (var node = _hovered; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, element)) return true;
        return false;
    }
    public TextEditingState? EditingState => IsFocused && _focused is ITextEditingStateSource source &&
        Usable(_focused) ? source.EditingState : null;
    public void SelectText(int start, int end)
    {
        if (IsFocused && _focused is ITextSelectionTarget target && Usable(_focused))
            target.SelectText(start, end);
    }
    public bool SetCompositionRegion(int start, int end)
        => IsFocused && _focused is ITextCompositionRegionTarget target && Usable(_focused) &&
            target.SetCompositionRegion(start, end);
    public Rect? CaretBounds
    {
        get
        {
            using var presentation = DrawingPresentationScope.Enter();
            if (!IsFocused || _focused is not ITextCaretSource source || !Usable(_focused) ||
                (source.CaretBounds ?? (source as DrawingTextBox)?.InitialCaretBounds) is not Rect local)
                return null;
            IDrawingElement origin = _focused;
            for (IDrawingElement? node = _focused; node is not null; node = node.VisualParent)
                if (node is DrawingElement { IndependentCaretGeometry: { } read })
                { if (read(_focused) is not { } displayed) return null; local = displayed; origin = node; break; }
            var transform = DrawingTransform.Identity;
            for (var element = origin; element != null; element = element.VisualParent)
            {
                if (element != this)
                    transform = DrawingTransform.Translation(element.LayoutRect.X, element.LayoutRect.Y)
                        .Concat(TransformOf(element)).Concat(transform);
                else transform = TransformOf(element).Concat(transform);
            }
            var p1 = transform.TransformPoint(new Point(local.Left, local.Top));
            var p2 = transform.TransformPoint(new Point(local.Right, local.Top));
            var p3 = transform.TransformPoint(new Point(local.Left, local.Bottom));
            var p4 = transform.TransformPoint(new Point(local.Right, local.Bottom));
            var left = Math.Min(Math.Min(p1.X, p2.X), Math.Min(p3.X, p4.X));
            var top = Math.Min(Math.Min(p1.Y, p2.Y), Math.Min(p3.Y, p4.Y));
            var right = Math.Max(Math.Max(p1.X, p2.X), Math.Max(p3.X, p4.X));
            var bottom = Math.Max(Math.Max(p1.Y, p2.Y), Math.Max(p3.Y, p4.Y));
            return new Rect(left, top, right - left, bottom - top);
        }
    }
    internal (IDrawingElement? Editor, Rect? Bounds) CaptureCaretInSubtree(DrawingElement root)
    {
        if (!IsFocused || _focused is not ITextCaretSource source || source.CaretBounds is not { } local) return (_focused, null);
        var transform = DrawingTransform.Identity;
        for (var element = _focused; element is not null; element = element.VisualParent)
        {
            if (ReferenceEquals(element, root)) return (_focused, DrawingEffectBounds.Transform(transform, local));
            transform = DrawingTransform.Translation(element.LayoutRect.X, element.LayoutRect.Y).Concat(TransformOf(element)).Concat(transform);
        }
        return (null, null);
    }
    /// <summary>Whether the current focused leaf should display a keyboard focus indicator.</summary>
    public bool FocusVisible => IsFocused && _focused != null && _focusVisible != false;
    /// <summary>The sole captured target, or null if none or multiple pointers are captured.</summary>
    public IDrawingElement? CapturedElement => _captures.Count == 1 ? _captures.Values.First().Target : null;
    public int CaptureCount => _captures.Count;
    public IDrawingElement? GetCapturedElement(int? pointerId)
        => _captures.TryGetValue(pointerId ?? 0, out var capture) ? capture.Target : null;
    private readonly DrawingApplicationScope? _applicationScope;
    private readonly IMxuiApplication? _templateApplication;
    public IMxuiApplication? Application => _templateApplication;
    private IReadOnlyList<DrawingStyleScope> _templatePageScopes = Array.Empty<DrawingStyleScope>();
    private IReadOnlyList<IDrawingDataTemplateHost> _templateFallbackHosts = Array.Empty<IDrawingDataTemplateHost>();
    public IReadOnlyList<IDrawingDataTemplateHost> DataTemplateFallbackHosts => _templateFallbackHosts;
    private void UpdateTemplateFallbackHosts()
    {
        var count = _templatePageScopes.Count + (_templateApplication is null ? 0 : 1);
        if (count == 0) { _templateFallbackHosts = Array.Empty<IDrawingDataTemplateHost>(); return; }
        var hosts = new IDrawingDataTemplateHost[count];
        for (var i = 0; i < _templatePageScopes.Count; i++)
            hosts[i] = _templatePageScopes[_templatePageScopes.Count - 1 - i];
        if (_templateApplication is not null) hosts[count - 1] = _templateApplication;
        _templateFallbackHosts = Array.AsReadOnly(hosts);
    }
    private DrawingPageScope? _pageScope;
    public void SetNativeStyleScopes(IReadOnlyList<DrawingStyleScope> scopes)
    {
        if (scopes is null) throw new ArgumentNullException(nameof(scopes));
        if (IsDisposed) return;
        if (scopes.Count == 0 && _pageScope is null) return;
        using var styles = DrawingStyleUpdateBatch.IsActive ? null : DrawingStyles.BeginUpdate();
        (_pageScope ??= new DrawingPageScope(this, _applicationScope is not null)).SetScopes(scopes);
        if (!_templatePageScopes.SequenceEqual(scopes))
        { _templatePageScopes = scopes.ToArray(); UpdateTemplateFallbackHosts(); OnAncestryChanged(); }
    }
    private readonly IDisposable? _localizationSubscription;
    public DrawingScene() : this(MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null) { }

    /// <summary>Create a scene in an explicit application scope, or pass null for an isolated scene.</summary>
    public DrawingScene(IMxuiApplication? application)
    {
        _templateApplication = application;
        NestedWait.Register();
        if (Localization.ControlTextResources.For(application) is { } textSource)
        {
            _localizationSubscription = new MicroSugar.Mxui.Data.WeakEventSubscription<Localization.IControlTextSource, DrawingScene>(textSource, this,
                static (source, handler) => source.Changed += handler, static (source, handler) => source.Changed -= handler,
                static (scene, _, _) => { if (!scene.IsDisposed) scene.InvalidateVisual(); });
        }
        _imageSourceLoader = DrawingImageLoaderRegistration.Get(application);
        UpdateTemplateFallbackHosts();
        EffectHandlers.Changed += (_, _) => InvalidateVisual();
        Animations = new DrawingAnimationClock(this);
        Children = new DrawingElementCollection(this);
        Unloaded += (_, _) => CancelAnimationFrames();
        VisualRootChanged += (_, e) =>
        { if (e.OldRoot is not null && !ReferenceEquals(e.OldRoot, e.NewRoot)) CancelFrameParticipants(); };
        Focusable = true;
        Invalidated += (_, _) => ValidateInput();
        FocusRequested += (sender, _) => { if (sender is IDrawingElement element && element != this) SetFocus(element); };
        if (application is not null) _applicationScope = new DrawingApplicationScope(this, application);
    }
    public IRenderSurfaceRenderer CreateRenderer() => new SceneRenderer(this);

    internal IRenderSurfaceTextLayoutFeature? TextLayoutOutsideFrame => !IsRendering
        ? _activeSceneRenderer?.TextLayoutOutsideFrame ?? _preShowTextLayout : null;
    private readonly BindableInheritedReadScope _geometryReads = new();
    public IDrawingElement? HitTest(Point point)
        => HitTestCore(point, forCursor: false);
    private IDrawingElement? HitTestCore(Point point, bool forCursor)
    {
        using var presentation = DrawingPresentationScope.Enter();
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Input.HitTest", nameof(DrawingScene));
        // Layout and traversal share only this pass; writes still invalidate contributions.
        using var reads = BindableInheritedReadScope.Current is null ? _geometryReads.Enter() : null;
        using (RenderPerformanceDiagnostics.Begin("Scene.Input.PrepareHitTest", nameof(DrawingScene)))
        {
            UpdateLayout();
            RefreshAdorners();
            RefreshPopups();
        }
        using var traversal = RenderPerformanceDiagnostics.Begin("Scene.Input.HitTraversal", nameof(DrawingScene));
        // Reuse only inherited property contributions within this read pass.
        // Writes/reparenting invalidate the existing scope; virtual input policy
        // (including CanExecute) is still queried live. Reentrant hits borrow it.
        return IsDisposed || !new Rect(0, 0, LayoutRect.Width, LayoutRect.Height).Contains(point.X, point.Y)
            ? null : Hit(this, point.X, point.Y, EffectHandlers, forCursor);
    }
    /// <summary>Request a short-lived edit menu from a hit editor at a scene-space point.
    /// A platform may present it using its native menu UI; this scene never owns a native view.</summary>
    public bool TryGetTextEditMenu(Point point, out TextEditMenu? menu)
    {
        menu = null;
        for (var target = HitTest(point); target is not null && !ReferenceEquals(target, this); target = target.VisualParent)
        {
            if (target is not ITextEditMenuSource source || !Usable(target)) continue;
            if (source is ITextEditMenuBoundary { OwnsTextEditMenu: false }) continue;
            var local = Local(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Unknown) { X = point.X, Y = point.Y }, target);
            // The nearest editor owns focus and stale document validation, including refusal.
            if (source.TryGetTextEditMenu(new Point(local.X!.Value, local.Y!.Value), out menu) && menu is not null && Usable(target)) return true;
            menu = null; return false;
        }
        return false;
    }
    private static DrawingTransform TransformOf(IDrawingElement element)
        => DrawingPresentation.GetTransform(element);
    private static int ZIndexOf(IDrawingElement element)
        => element is IDrawingVisualState state ? state.ZIndex : 0;
    private static double OpacityOf(IDrawingElement element)
    {
        var opacity = DrawingPresentation.GetOpacity(element);
        DrawingOpacity.Validate(opacity);
        return opacity;
    }
    private static IDrawingEffectChain EffectsOf(IDrawingElement element)
        => element is IDrawingEffectState state
            ? state.Effects ?? throw new InvalidOperationException("Drawing effects cannot be null.")
            : DrawingEffectChain.Empty;
    // 绘制/命中顺序：具体集合走集合内按结构+ZIndex 版本缓存的排序快照（稳态零分配），
    // 自定义 IDrawingElementCollection 实现保持一次性排序。
    private static IDrawingElement[] PaintOrder(IDrawingContainer panel)
        => panel.Children is DrawingElementCollection specific
            ? specific.GetPaintOrder()
            : panel.Children.OrderBy(ZIndexOf).ToArray();
    private static IDrawingElement? Hit(IDrawingElement element, double x, double y,
        DrawingEffectRegistry handlers, bool forCursor)
    {
        if (element.IsDisposed || !element.IsVisible || !element.IsHitTestVisible) return null;
        // Framework transforms are validated at assignment. Reject their clipped
        // bounds before recursively querying enabled ancestors for every sibling.
        // Foreign elements keep the original input-gate-before-transform contract.
        if (!forCursor && element is not DrawingElement && !element.IsInputEnabled) return null;
        var transform = TransformOf(element);
        if (!transform.IsIdentity)
        {
            var point = transform.Inverse().TransformPoint(new Point(x, y));
            x = point.X; y = point.Y;
        }
        // 3D projection: map back to the element plane; points outside it (behind the viewer, edge-on) miss.
        if (DrawingPresentation.GetProjection(element) is { } projection)
        {
            if (!projection.TryUnproject(new Point(x, y), out var source)) return null;
            x = source.X; y = source.Y;
        }
        // Bounds are a cheap rejection only after the local inverse transform.
        // Unclipped overflow still descends; precise clips/effects still decide
        // every surviving point, including rounded corners and custom templates.
        var inside = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height).Contains(x, y);
        if (!inside && (element.ClipToBounds || element is IDrawingRoot)) return null;
        if (!forCursor && element is DrawingElement drawing && !drawing.IsInputEnabledForChildren) return null;
        foreach (var effect in EffectsOf(element))
            if (handlers.TryGet(effect, out var handler) && !handler.ContainsPoint(effect, new Point(x, y))) return null;
        if (element is IDrawingGeometryClip geometryClip && !geometryClip.ContainsClipPoint(new Point(x, y))) return null;
        if (element is IDrawingPresentationClip { PresentationClip: { } presentationClip } && !presentationClip.Contains(x, y)) return null;
        // Disabled controls still own cursor metadata, but never receive input.
        // Stop at their boundary so an enabled-looking template part (e.g. a clear
        // button) cannot replace the disabled owner's cursor. Plain disabled panels
        // continue into children, whose inherited :disabled styles remain usable.
        if (forCursor && inside && !element.IsInputEnabled &&
            (element is IDrawingTemplatedControl || element.Cursor.HasValue)) return element;
        if (element is IDrawingContainer panel)
        {
            var children = PaintOrder(panel);
            for (var i = children.Length - 1; i >= 0; i--)
            {
                var child = children[i];
                if (!ReferenceEquals(child.VisualParent, panel)) continue;
                var result = Hit(child, x - child.LayoutRect.X, y - child.LayoutRect.Y, handlers, forCursor);
                if (result != null) return result;
            }
            // A background, even a transparent one, makes the empty space of a panel hit-testable, as in WPF and Avalonia.
            if (element is IDrawingTemplatedControl or IDrawingScrollViewer or DrawingElement { Background: not null } || HasContextMenu(element) || DrawingWindow.GetChromeRole(element) != WindowChromeRole.Auto)
                return inside && (forCursor || element.IsInputEnabled) ? element : null;
            // A leaf that hosts inline children (a text block with InlineUIContainer elements) keeps its own hit rule.
            if (element is not IDrawingInlineChildHost && element is not IDrawingHitTestElement)
                return null; // Without a background, empty space belongs to what is behind the panel.
        }
        return (inside || !element.ClipToBounds && element is IDrawingHitTestElement) &&
            (element is not IDrawingHitTestElement precise || precise.ContainsPoint(new Point(x, y))) ? element : null;
    }
    private bool Usable(IDrawingElement element)
    {
        for (IDrawingElement? p = element; p != null; p = p.VisualParent)
        {
            if (p.IsDisposed || !p.IsVisible || !p.IsHitTestVisible) return false;
            var acceptsInput = !ReferenceEquals(p, element) && p is DrawingElement ancestor
                ? ancestor.IsInputEnabledForChildren : p.IsInputEnabled;
            if (!acceptsInput) return false;
            if (p == this) return true;
        }
        return false;
    }
    private void ValidateInput()
    {
        if (IsDisposed || _validating) return;
        _validating = true;
        try
        {
            foreach (var capture in _captures.ToArray())
                if (!Usable(capture.Value.Target)) CancelCapture(capture.Key);
            if (_focused != null && (!Usable(_focused) || !_focused.Focusable)) ClearFocus();
            if (_hovered != null && !Usable(_hovered)) SetHover(null, null);
            // Keep capture/focus retirement immediate, but hit-test the final
            // style allocation after cascade and presentation work has settled.
            if (DeferStyleInput()) return;
            // A layout invalidation must retire invalid input owners now, but the
            // stationary pointer can be retested once against the next frame's
            // settled geometry. Real pointer events still hit-test immediately.
            if (_cursorPosition is not null && _rendererAttached && !IsRendering && HasPendingLayout)
            {
                _pointerLayoutPending = true;
                return;
            }
            _pointerLayoutPending = false;
            if (_cursorPosition is Point point)
                SetHover(HoverTarget(HitTest(point), point), null);
            else UpdateCursor(); // SetHover already refreshes the cursor after its callbacks.
        }
        finally { _validating = false; }
    }
    private static PointerEventArgs Local(PointerEventArgs e, IDrawingElement target, PointerPhase? phase = null)
    {
        double? x = e.X, y = e.Y;
        if (x is double sourceX && y is double sourceY)
        {
            var chain = new Stack<IDrawingElement>();
            for (IDrawingElement? current = target; current is not null; current = current.VisualParent)
                chain.Push(current);
            var point = new Point(sourceX, sourceY);
            while (chain.Count > 0)
            {
                var element = chain.Pop();
                if (element.VisualParent is not null)
                    point = new Point(point.X - element.LayoutRect.X, point.Y - element.LayoutRect.Y);
                var transform = TransformOf(element);
                if (!transform.IsIdentity)
                    point = transform.Inverse().TransformPoint(point);
                if (DrawingPresentation.GetProjection(element) is { } projection && projection.TryUnproject(point, out var source)) point = source;
            }
            x = point.X; y = point.Y;
        }
        else
            for (var current = target; current.VisualParent is not null; current = current.VisualParent)
            { x -= current.LayoutRect.X; y -= current.LayoutRect.Y; }
        return new PointerEventArgs(phase ?? e.Phase, e.Device)
        {
            X = x, Y = y, Button = e.Button, PointerId = e.PointerId, Modifiers = e.Modifiers,
            DeltaX = e.DeltaX, DeltaY = e.DeltaY, IsPreciseWheel = e.IsPreciseWheel, Timestamp = e.Timestamp, Pressure = e.Pressure,
            ContactWidth = e.ContactWidth, ContactHeight = e.ContactHeight, TiltX = e.TiltX, TiltY = e.TiltY,
            Twist = e.Twist, NativeEvent = e.NativeEvent, ReleaseNativeCapture = e.ReleaseNativeCapture
        };
    }
    private IDrawingElement? Target(PointerEventArgs? e)
        => e?.X is double x && e.Y is double y ? HitTest(new Point(x, y)) : null;

    private void DispatchPointer(IDrawingElement target, DrawingRoutedEvent<DrawingRoutedPointerEventArgs> routedEvent,
        PointerEventArgs e, bool outsideDefaultTarget = false, DrawingRoutingStrategy? phases = null)
    {
        var owner = PointerOwner(target);
        var pointer = Local(e, target);
        var defaultPointer = owner is not null && !ReferenceEquals(owner, target) ? Local(e, owner) : pointer;
        pointer.IsOutsidePointerTarget = defaultPointer.IsOutsidePointerTarget = outsideDefaultTarget;
        DrawingInputRoutedEvents.RaisePointer(target, routedEvent, pointer, owner, defaultPointer, phases);
        e.Handled |= pointer.Handled;
    }

    private static int PointerButtonMask(PointerEventArgs e)
        => 1 << (int)(PrimaryPress(e) ? MouseButton.Left : e.Button);
    private static IDrawingElement? PointerOwner(IDrawingElement? hit)
    {
        for (var current = hit; current is not null; current = current.VisualParent)
        {
            if (current is IDrawingPointerInputOwner owner)
                return owner.OwnsPointerInput ? current : hit;
            if (current.Focusable) return hit;
        }
        return hit;
    }
    public override void OnPointerPressed(PointerEventArgs? e = null)
    {
        using var commandRefresh = _commandSources;
        using var presentation = DrawingPresentationScope.Enter();
        if (e?.X is double pressedX && e.Y is double pressedY) LastPointerPosition = new Point(pressedX, pressedY);
        using var inputTiming = RenderPerformanceDiagnostics.Begin("Scene.Input.PointerPressed", nameof(DrawingScene));
        // Publish the settled interaction once: focus, template states and editor
        // text remain synchronous, but the native host need not synchronize each
        // intermediate invalidation separately.
        using var update = IsDisposed ? null : BeginUpdate();
        HideAccessKeyHints();
        if (e != null) SetFocusModality(false);
        CancelContextPress();
        if (e is not null && HandleWindowChrome(e)) { e.Handled = true; return; }
        if (e is null || e.Device == PointerDeviceType.Mouse && e.Button == MouseButton.None) return;
        var pointerId = e.PointerId ?? 0;
        var button = PointerButtonMask(e);
        if (_captures.TryGetValue(pointerId, out var existing) && !existing.Releasing)
        {
            if ((existing.PressedButtons & button) != 0 || !CanUsePointerTarget(existing.Target) ||
                PreviewPointerPress(existing.Target, e)) return;
            if (existing.IsMouse && e.X.HasValue && e.Y.HasValue)
            {
                TrackCursor(e);
                RefreshMouseHover(pointerId, e);
            }
            // Preview handlers can release or replace the capture synchronously.
            if (!_captures.TryGetValue(pointerId, out var active) || !ReferenceEquals(active, existing) ||
                existing.Releasing || (existing.PressedButtons & button) != 0 || !CanUsePointerTarget(existing.Target)) return;
            existing.PressedButtons |= button;
            DispatchPointer(existing.Target, DrawingInputRoutedEvents.PointerPressed, e, phases: DrawingRoutingStrategy.Bubble);
            return;
        }

        if (PrimaryPress(e)) RefreshPopups();
        // Tunnel phase first (Avalonia-style): before popup dismissal, data drag and capture.
        var target = Target(e);
        // a press that arrives without a preceding move (synthetic or teleported input) still leaves the
        // previous hover target, exactly as the move would have, before anything else sees the press.
        if (e.Device == PointerDeviceType.Mouse) { TrackCursor(e); SetHover(HoverTarget(target, _cursorPosition), e); }
        if (target is not null && PreviewPointerPress(target, e)) return;
        if (PrimaryPress(e))
        {
            if (DismissPopup(e)) return;
            CaptureTouchDrag(e);
            if (SelectionDragModifiers is { } dragModifiers && dragModifiers != ModifierKeys.None &&
                e.Modifiers == dragModifiers && BeginDataDrag(e)) return;
            // Dismissal or capture can change what is under the pointer; a new target gets its own tunnel phase.
            if (Target(e) is var current && !ReferenceEquals(current, target))
            {
                target = current;
                if (target is not null && PreviewPointerPress(target, e)) return;
            }
        }
        if (target is null) return;
        if (!CanUsePointerTarget(target) || !Usable(target) ||
            (_captures.TryGetValue(pointerId, out var currentCapture) && !currentCapture.Releasing)) return;
        var capture = new PointerCapture(target)
        {
            IsMouse = e.Device == PointerDeviceType.Mouse,
            PressedButtons = button,
            SuppressContactTap = DrawingInputRoutedEvents.IsContactPointer(e.Device) && IsScrollingInertiaActive(target)
        };
        _captures[pointerId] = capture;
        try
        {
            DispatchPointer(target, DrawingInputRoutedEvents.PointerPressed, e, phases: DrawingRoutingStrategy.Bubble);
            capture.SuppressContactTap |= e.Handled;
            if (PrimaryPress(e) && ReferenceEquals(GetCapturedElement(pointerId), target) && CanUsePointerTarget(target))
            {
                TrackContextPress(target, e);
                TrackHold(target, e);
                TrackTapPress(target, e);
            }
            else if (e.Button == MouseButton.Right && !e.Handled && e.X is double contextX && e.Y is double contextY)
            {
                RaiseRightTapped(e);
                (_toolTips ??= new(this)).Toggle(Target(e), ToolTipTrigger.ContextMenu);
                e.Handled |= TryOpenContextMenu(new Point(contextX, contextY));
            }
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw());
            // A transferred capture belongs to this press, but a reentrant new press does not.
            if (_captures.TryGetValue(pointerId, out var current) && ReferenceEquals(current, capture))
                cleanup.Run(() => CancelCapture(pointerId));
            cleanup.ThrowIfAny(); throw;
        }
    }
    /// <summary>The tunnel phase of <see cref="DrawingInputRoutedEvents.PointerPressed"/>; true when a handler took the press.</summary>
    private bool PreviewPointerPress(IDrawingElement target, PointerEventArgs e)
    {

        DispatchPointer(target, DrawingInputRoutedEvents.PointerPressed, e, phases: DrawingRoutingStrategy.Tunnel);
        return e.Handled;
    }

    public override void OnPointerMoved(PointerEventArgs? e = null)
    {
        using var presentation = DrawingPresentationScope.Enter();
        if (e == null) return;
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Input.PointerMoved", nameof(DrawingScene));
        using var update = IsDisposed ? null : BeginUpdate();
        if (MoveDataDrag(e)) return;
        if (_focusVisible is null && e.Device == PointerDeviceType.Mouse) SetFocusModality(false);
        MoveContextPress(e);
        MoveHold(e);
        if (e.X is double movedX && e.Y is double movedY) LastPointerPosition = new Point(movedX, movedY);
        if (e.Device != PointerDeviceType.Touch && e.X is double awayX && e.Y is double awayY) _popups?.DismissPointerAway(new Point(awayX, awayY));
        TrackCursor(e);
        var pointerId = e.PointerId ?? 0;
        TrackContactTapMovement(pointerId, e);
        var captured = GetCapturedElement(pointerId);
        if (captured is not null && !CanUsePointerTarget(captured))
        {
            CancelCapture(pointerId);
            captured = null;
        }
        // Keep the physical hit for input routing, but restrict the hover path during capture.
        var hit = captured is null || e.Device == PointerDeviceType.Mouse ? Target(e) : null;
        var target = captured ?? hit;
        if (e.Device == PointerDeviceType.Mouse) { SetHover(HoverTarget(hit, _cursorPosition), e); TrackToolTip(_hovered); }
        if (target is not null && CanUsePointerTarget(target) &&
            (captured is null || ReferenceEquals(GetCapturedElement(pointerId), captured)))
            DispatchPointer(target, DrawingInputRoutedEvents.PointerMoved, e);
    }
    public override void OnPointerReleased(PointerEventArgs? e = null)
    {
        using var commandRefresh = _commandSources;
        using var presentation = DrawingPresentationScope.Enter();
        using var inputTiming = RenderPerformanceDiagnostics.Begin("Scene.Input.PointerReleased", nameof(DrawingScene));
        if (e is null) return;
        using var update = IsDisposed ? null : BeginUpdate();
        var pointerId = e.PointerId ?? 0;
        var primary = PrimaryPress(e);
        if (primary)
        {
            _touchDrag = null;
            CancelContextPress();
            if (ReleaseDataDrag(e)) return;
        }
        _captures.TryGetValue(pointerId, out var capture);
        if (primary) EndHold(pointerId, completed: true);
        if (capture is null || capture.Releasing ||
            !_captures.TryGetValue(pointerId, out var current) || !ReferenceEquals(current, capture)) return;
        var button = PointerButtonMask(e);
        if ((capture.PressedButtons & button) == 0) return;
        if (!CanUsePointerTarget(capture.Target)) { CancelCapture(pointerId); return; }

        if (capture.IsMouse && e.X.HasValue && e.Y.HasValue) TrackCursor(e);
        capture.PressedButtons &= ~button;
        var final = capture.PressedButtons == 0;
        capture.Releasing = final;
        if (!final && capture.IsMouse)
        {
            RefreshMouseHover(pointerId, e);
            if (!_captures.TryGetValue(pointerId, out var active) || !ReferenceEquals(active, capture)) return;
        }
        TapPress? tapPress = primary && _tapPresses.TryGetValue(pointerId, out var press) ? press : null;
        if (primary) _tapPresses.Remove(pointerId);
        var target = capture.Target;
        var hit = Target(e);
        var owner = PointerOwner(target);
        bool withinOwner = false;
        for (var node = hit; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, owner)) { withinOwner = true; break; }
        var dragging = false;
        for (var node = target; node is not null; node = node.VisualParent)
            if (node is IDrawingDragCaptureElement { IsPointerDragging: true } || DrawingGestureRecognizer.HasContacts(node)) { dragging = true; break; }
        try
        {
            DispatchPointer(target, DrawingInputRoutedEvents.PointerReleased, e, outsideDefaultTarget: !withinOwner);
            if (primary && withinOwner)
                CompleteTap(target, e, dragging, tapPress, capture.SuppressContactTap || e.Handled);
            if (primary) (_toolTips ??= new(this)).ToggleClick(hit);
        }
        finally
        {
            if (final)
            {
                if (_captures.TryGetValue(pointerId, out current) && ReferenceEquals(current, capture))
                    _captures.Remove(pointerId);
                try { RaiseCaptureLost(target, pointerId); }
                finally { if (capture.IsMouse) RefreshMouseHover(pointerId, e); }
            }
        }
    }
    public override void OnPointerEntered(PointerEventArgs? e = null)
    {
        using var presentation = DrawingPresentationScope.Enter(); if (e?.Device == PointerDeviceType.Mouse) { if (_focusVisible is null) SetFocusModality(false); TrackCursor(e); var hit = Target(e); SetHover(HoverTarget(hit, _cursorPosition), e); TrackToolTip(_hovered); } }
    public override void OnPointerWheelChanged(PointerEventArgs? e = null)
    {
        using var presentation = DrawingPresentationScope.Enter(); using var timing = RenderPerformanceDiagnostics.Begin("Scene.Input.Wheel", nameof(DrawingScene));
        using var update = IsDisposed ? null : BeginUpdate();
        HideToolTip(); var target = e is null ? null : GetCapturedElement(e.PointerId) ?? Target(e); if (e != null && target != null && CanUsePointerTarget(target))
        {
            var local = Local(e, target); local.Handled = e.Handled;
            DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.PointerWheelChanged, local);
            e.Handled |= local.Handled;
        } }
    public override void OnPointerExited(PointerEventArgs? e = null)
    {
        if (e == null || e.Device == PointerDeviceType.Mouse) { _toolTips?.Track(null); _cursorPosition = null; SetHover(null, e); } }
    public override void OnPointerCancelled(PointerEventArgs? e = null)
    {
        _touchDrag = null;
        var id = e?.PointerId ?? _mousePointerId;
        var restore = id == _mousePointerId && MouseCaptureTarget is not null;
        try
        {
            if (e?.PointerId is int pointerId) CancelCapture(pointerId);
            else CancelAllCaptures();
        }
        finally { if (restore) RefreshMouseHover(id, e); }
    }
    private void CancelAllCaptures()
    {
        CancelContextPress();
        var batch = new DrawingNotificationBatch();
        foreach (var pointerId in _captures.Keys.ToArray())
            batch.Run(() => CancelCapture(pointerId));
        batch.ThrowIfAny();
    }
    private void CancelCapture(int pointerId)
    {
        _captures.TryGetValue(pointerId, out var capture);
        _captures.Remove(pointerId);
        _tapPresses.Remove(pointerId);
        var dataDrag = _dataDrag; var hadDataDrag = dataDrag?.PointerId == pointerId;
        if (hadDataDrag) _dataDrag = null;
        if (_contextPressTarget is not null && _contextPressId == pointerId) CancelContextPress();

        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => EndHold(pointerId, completed: false));
        if (hadDataDrag) { cleanup.Run(ClearDragPreview); cleanup.Run(() => RouteDataDrag(DragPhase.Leave, dataDrag!, dataDrag!.Origin)); }
        if (capture is { Releasing: false, Target.IsDisposed: false })
        {
            var target = capture.Target;
            var cancelled = new PointerEventArgs(PointerPhase.Cancelled, PointerDeviceType.Unknown) { PointerId = pointerId };
            cleanup.Run(() => DispatchPointer(target, DrawingInputRoutedEvents.PointerCancelled, cancelled));
            cleanup.Run(() => RaiseCaptureLost(target, pointerId));
        }
        cleanup.ThrowIfAny();
    }
    private void RefreshMouseHover(int pointerId, PointerEventArgs? e)
    {
        if (IsDisposed || pointerId != _mousePointerId) return;
        SetHover(_cursorPosition is Point point ? HoverTarget(HitTest(point), point) : null, e);
        TrackToolTip(_hovered);
    }

    private IDrawingElement? HoverTarget(IDrawingElement? hit, Point? position)
    {
        var physical = hit ?? (position is Point point &&
            new Rect(0, 0, LayoutRect.Width, LayoutRect.Height).Contains(point.X, point.Y) ? this : null);
        if (physical is null || MouseCaptureTarget is not { } owner || ReferenceEquals(owner, physical))
            return physical;

        // Only nodes on both visual paths retain hover. No per-move allocations.
        static int Depth(IDrawingElement node)
        {
            var depth = 0;
            while (node.VisualParent is { } parent) { depth++; node = parent; }
            return depth;
        }
        var delta = Depth(physical) - Depth(owner);
        while (delta > 0) { physical = physical.VisualParent!; delta--; }
        while (delta < 0) { owner = owner.VisualParent!; delta++; }
        while (!ReferenceEquals(physical, owner))
        {
            if (physical.VisualParent is not { } left || owner.VisualParent is not { } right) return null;
            physical = left;
            owner = right;
        }
        return physical;
    }

    private void SetHover(IDrawingElement? next, PointerEventArgs? e)
    {
        if (next is not null && !CanUsePointerTarget(next)) next = null;
        if (HoverPathMatches(next)) { UpdateCursor(); return; }
        // Coalesce the style updates on the final physical path, independently
        // of the source used for captured events.
        using var styles = DrawingStyles.BeginUpdate();
        _hovered = next;
        var version = unchecked(++_pointerOverVersion);
        var previousPath = _pointerOverPath.ToArray();
        _pointerOverPath.Clear();
        for (var node = next; node is not null; node = node.VisualParent)
            _pointerOverPath.Add(node);

        var nextPath = _pointerOverPath.ToArray();
        var oldIndex = previousPath.Length - 1;
        var newIndex = nextPath.Length - 1;
        while (oldIndex >= 0 && newIndex >= 0 && ReferenceEquals(previousPath[oldIndex], nextPath[newIndex]))
        { oldIndex--; newIndex--; }

        var nextChain = nextPath.OfType<DrawingControl>().ToList();
        var nextSet = new HashSet<DrawingControl>(nextChain);
        var changed = new List<DrawingControl>();
        foreach (var control in _hoverStyleChain)
            if (!nextSet.Contains(control) && control.SetPointerOverStyle(false)) changed.Add(control);
        foreach (var control in nextChain)
            if (control.SetPointerOverStyle(true)) changed.Add(control);
        _hoverStyleChain.Clear();
        _hoverStyleChain.AddRange(nextChain);
        e ??= new(PointerPhase.Moved, PointerDeviceType.Unknown);
        try
        {
            for (var i = 0; i <= oldIndex && _pointerOverVersion == version; i++)
                if (previousPath[i] is { IsDisposed: false } left)
                    DrawingInputRoutedEvents.RaisePointer(left, DrawingInputRoutedEvents.PointerExited, Local(e, left, PointerPhase.Exited));
            for (var i = 0; i <= newIndex && _pointerOverVersion == version; i++)
                if (CanUsePointerTarget(nextPath[i]))
                    DrawingInputRoutedEvents.RaisePointer(nextPath[i], DrawingInputRoutedEvents.PointerEntered, Local(e, nextPath[i], PointerPhase.Entered));
        }
        finally
        {
            var notifications = new DrawingNotificationBatch();
            foreach (var control in changed) notifications.Run(control.RefreshPointerStyleStates);
            // A deferred input callback cannot reenter an active validation.
            // Settle the hover styles before resolving its physical cursor.
            if (_validating) notifications.Dispose(styles);
            notifications.Run(UpdateCursor); notifications.ThrowIfAny();
        }
    }
    private bool HoverPathMatches(IDrawingElement? node)
    {
        var index = 0;
        for (; node is not null; node = node.VisualParent)
            if (index >= _pointerOverPath.Count || !ReferenceEquals(node, _pointerOverPath[index++])) return false;
        return index == _pointerOverPath.Count;
    }

    internal long TemplateFocusVersion => _focusRequestVersion;
    // Preserve native activation and focus ownership while keeping the current viewport.
    internal bool RequestFocusWithoutReveal(IDrawingElement element)
    {
        if (!Usable(element) || !element.Focusable) return false;
        SetFocus(element, reveal: false);
        return ReferenceEquals(_focused, element);
    }
    /// <summary>Restore logical focus without activating a native window or scrolling.
    /// Must be called on the scene's UI thread.</summary>
    public bool RestoreLogicalFocus(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (!Usable(element) || !element.Focusable) return false;
        SetFocus(element, reveal: false, requestNativeFocus: false);
        return ReferenceEquals(_focused, element);
    }
    private long? _pendingFocusRequestVersion;
    private bool _deferredHostFocusRestore;
    private IDrawingElement? _focusOrigin;
    /// <summary>While an element handles GotFocus during a transfer, the element that held focus before it.</summary>
    internal IDrawingElement? FocusOrigin => _focusOrigin;
    private void SetFocus(IDrawingElement element, bool reveal = true, bool requestNativeFocus = true, bool reverse = false)
    {
        if (!Usable(element) || !element.Focusable) return;
        if (requestNativeFocus && element is DrawingNativeViewHost native)
        {
            var previousTransfer = _nativeFocusTransfer; _nativeFocusTransfer = native;
            try { if (native.TryEnterNativeFocus(reverse)) { if (reveal) RevealFocus(element); return; } }
            finally { _nativeFocusTransfer = previousTransfer; }
        }
        var request = ++_focusRequestVersion;
        var previousRequest = _pendingFocusRequestVersion;
        _pendingFocusRequestVersion = request;
        bool restoreHostFocus;
        try
        {
            ApplyFocusRequest(element, request, reveal, requestNativeFocus);
            restoreHostFocus = previousRequest is null && _deferredHostFocusRestore;
        }
        finally
        {
            _pendingFocusRequestVersion = previousRequest;
            if (previousRequest is null) _deferredHostFocusRestore = false;
        }
        if (restoreHostFocus && IsFocused && !IsDisposed && _focused is null) RestoreFocusOnHostGain();
    }

    private void ApplyFocusRequest(IDrawingElement element, long request, bool reveal, bool requestNativeFocus)
    {
        if (element is DrawingTemplatedControl { TemplateRoot: null,
            Template: DrawingControlTemplate { DeferUntilVisible: true } } templated)
        {
            // Factory/activation callbacks may redirect focus, detach or disable
            // the target. Revalidate only when this request has to prepare parts.
            if (!templated.PrepareInitialTemplateForInput() || request != _focusRequestVersion ||
                !Usable(element) || !element.Focusable) return;
        }
        if (_focused == element)
        {
            // A borrowed leaf may unload/reload during a template swap while
            // scene invalidations are batched. Its identity is retained, but
            // OnUnloaded has withdrawn GotFocus; restore the receipt as well.
            if (IsFocused && !element.IsFocused) element.OnGotFocus(EventArgs.Empty);
            if (request != _focusRequestVersion || !ReferenceEquals(_focused, element) || !Usable(element) || !element.Focusable) return;
            if (!IsFocused && requestNativeFocus) Focus();
            if (reveal) RevealFocus(element);
            if (requestNativeFocus && request == _focusRequestVersion && ReferenceEquals(_focused, element) && Window is { } window)
                WindowTextInputFocus.For(window).Clear();
            return;
        }
        if (!ConfirmFocusChange(_focused, element) || request != _focusRequestVersion || !Usable(element) || !element.Focusable) return;
        using var focusChange = BeginFocusChange(element);
        EnterInputSession(element);
        if (request != _focusRequestVersion || !Usable(element) || !element.Focusable) return;
        var origin = _focused;
        ClearFocus();
        if (request != _focusRequestVersion || _focused is not null || !Usable(element) || !element.Focusable) return; // Respect callback reentry/removal.
        _focused = element;
        if (IsFocused)
        {
            var outer = _focusOrigin; _focusOrigin = origin;
            try { element.OnGotFocus(EventArgs.Empty); }
            finally { _focusOrigin = outer; }
        }
        else if (requestNativeFocus) Focus(); // Ask the adapter for actual native focus, not a handler on the element.
        if (ReferenceEquals(_focused, element)) DrawingFocus.RememberFocus(element);
        if (ReferenceEquals(_focused, element)) (_toolTips ??= new(this)).TrackFocus(element);
        if (reveal && ReferenceEquals(_focused, element)) RevealFocus(element);
        if (requestNativeFocus && ReferenceEquals(_focused, element) && Window is { } owner) WindowTextInputFocus.For(owner).Clear();
    }
    private static void RevealFocus(IDrawingElement element)
    {
        for (var parent = element.VisualParent; parent is not null; parent = parent.VisualParent)
            if (parent is IDrawingContentScrollViewer viewer && !parent.IsDisposed && !element.IsDisposed && parent is not DrawingScrollViewer { BringIntoViewOnFocusChange: false })
            {
                if (viewer is DrawingScrollViewer drawingViewer) drawingViewer.RevealViewportFocus(element);
                else if (viewer is IDrawingContentRegionScrollViewer precise && element is ITextCaretSource { CaretBounds: { } caret }) precise.BringIntoView(element, caret);
                else viewer.BringIntoView(element);
            }
    }
    private void ClearFocus()
    {
        using var focusChange = BeginFocusChange(null);
        var old = _focused; _focused = null;
        old?.OnLostFocus(EventArgs.Empty);
        _toolTips?.TrackFocus(null);
    }
    private void SetFocusModality(bool keyboard)
    {
        if (_focusVisible == keyboard) return;
        _focusVisible = keyboard;
        _focused?.InvalidateVisual();
        SyncFocusAdorner();
    }
    internal bool FocusFirstIn(IDrawingElement root)
    {
        if (root.Focusable && IsSequentialTabStop(root) && RequestFocusWithoutReveal(root)) return true;
        return root is IDrawingContainer container &&
            TabOrderElements(container).FirstOrDefault(element => element.Focusable && IsSequentialTabStop(element) && Usable(element)) is { } first &&
            RequestFocusWithoutReveal(first);
    }

    internal void FocusSequentialElement(IDrawingElement element, bool reverse)
    {
        SetFocusModality(true); SetFocus(element, reverse: reverse);
        if (ReferenceEquals(_focused, element) && element is IDrawingSequentialFocusNavigation entered) entered.EnterSequentialFocus(reverse);
    }
    private static void InvalidateFocusPath(IDrawingElement? leaf)
    {
        for (var current = leaf; current != null; current = current.VisualParent)
            current.InvalidateVisual();
    }
    public override void OnGotFocus(EventArgs e)
    {
        var gainingHostFocus = !IsFocused;
        base.OnGotFocus(e);
        if (!IsFocused) return;
        if (_focused is { } focused) { focused.OnGotFocus(e); InvalidateFocusPath(_focused); }
        else if (_pendingFocusRequestVersion == _focusRequestVersion)
        {
            // Let the element request settle before restoring a default. A duplicate
            // receipt already inside that activation cannot schedule another restore.
            _deferredHostFocusRestore |= gainingHostFocus;
        }
        else
        {
            _deferredHostFocusRestore = false;
            RestoreFocusOnHostGain();
        }
        SyncFocusAdorner();
    }

    private void RestoreFocusOnHostGain()
    {
        // Native activation restores logical focus, not a navigation request.
        // Revealing the first/remembered leaf here would undo manual scrolling,
        // including when the leaf is outside a nested viewport or in overscan.
        var next = DrawingFocus.GetFocusedElement(this);
        if (next is null || !next.Focusable || !Usable(next))
            next = Elements(this).FirstOrDefault(x => x.Focusable && Usable(x) && IsSequentialTabStop(x));
        if (next != null) SetFocus(next, reveal: false, requestNativeFocus: false);
    }

    public override void OnLostFocus(EventArgs e)
    {
        if (Window is null) TextCompositionKeys.CancelHeld(this);
        PopupKeyboardRoot._popupEscapeHeld = false;
        _touchDrag = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => CancelFrameParticipants(focusLost: true));
        cleanup.Run(HideToolTip);
        // Messages keep their own lifetime across deactivation; the scene disposes them.
        if (!HasNativePopups) cleanup.Run(CancelInputSessions);
        cleanup.Run(ClosePopupsForFocusLoss); cleanup.Run(HideAccessKeyHints);
        cleanup.Run(CancelAllCaptures);
        // Native popup focus is a keyboard handoff, not a mouse exit. Keep the
        // owner's pointer location until its surface reports an actual exit;
        // otherwise hover menus schedule their own close while opening.
        if (!HasNativePopups)
        { _cursorPosition = null; cleanup.Run(() => SetHover(null, null)); }
        if (HasNativePopups) cleanup.Run(() => _focused?.OnLostFocus(e)); else cleanup.Run(ClearFocus);
        cleanup.Run(() => base.OnLostFocus(e)); cleanup.Run(SyncFocusAdorner); cleanup.ThrowIfAny();
    }
    private KeyEventArgs? _routingRootKey;
    /// <summary>Raises one key-down phase at the focused element, or at the scene when nothing is focused.</summary>
    private void RaiseKeyDownPhase(IDrawingElement? focused, KeyEventArgs e, DrawingRoutingStrategy phase)
    {
        if (focused is not null) { DrawingInputRoutedEvents.RaiseKeyDown(focused, e, phase); return; }
        var previous = _routingRootKey; _routingRootKey = e;
        try { DrawingInputRoutedEvents.RaiseKeyDown(this, e, phase); }
        finally { _routingRootKey = previous; }
    }
    public override void OnKeyDown(KeyEventArgs e)
    {
        using var commandRefresh = _commandSources;
        if (ReferenceEquals(e, _routingRootKey)) { base.OnKeyDown(e); return; }
        using var presentation = DrawingPresentationScope.Enter();
        using var update = IsDisposed ? null : BeginUpdate();
        HideToolTip();
        if (!IsFocused) return;
        if ((e.IsComposing || e.Key == Key.ImeProcessed) && _focused is ITextInputTarget nativeCompositionTarget) TextCompositionKeys.CancelExternal(nativeCompositionTarget);
        if (_dataDrag is { } dataDrag && TrySceneCommand(e, DrawingSceneCommands.CancelDataDrag, () => { CancelCapture(dataDrag.PointerId); return true; })) { e.Handled = true; return; }
        if (TextCompositionKeys.KeyDown(_focused as ITextInputTarget, e, (object?)Window ?? this)) return;
        if (EditingState is { } editing)
        {
            e.IsComposing |= editing.Composition is not null;
            e.IsTextInputReserved |= KeyboardCommandPolicy.IsEditorKey(e);
        }
        if (e.IsComposing || e.Key == Key.ImeProcessed) return;
        if (e.Handled) return;
        // Tunnel phase first (Avalonia-style): application handlers see the key before the scene's own defaults
        // (popup Escape, focus traversal, access keys, context menu key) and before the focused element.
        RaiseKeyDownPhase(_focused, e, DrawingRoutingStrategy.Tunnel);
        if (e.Handled) return;
        if (e.Key == Key.Escape && e.Modifiers == ModifierKeys.None && PopupKeyboardRoot._popupEscapeHeld) { e.Handled = true; return; }
        if (e.Key != Key.Escape && DismissNativePopupKey(e)) return;
        if (IsFocusNavigationKey(e.Key)) SetFocusModality(true);
        if (!e.Handled && (HandleContextMenuKey(e) || HandleInputSessionKey(e))) { SetFocusModality(true); e.Handled = true; return; }
        // Closing a native popup can restore focus to an unrelated scope before
        // the forwarded Tab reaches this scene. Continue from the popup's scope.
        var traversal = MatchSceneCommand(e, DrawingSceneCommands.MoveFocusNext, DrawingSceneCommands.MoveFocusPrevious);
        var tabScope = traversal is not null ? PopupTabScope ?? SequentialFocusScope(_focused) : null;
        var keyRouted = false;
        if (e.Key == Key.Escape && e.IsRepeat && (DismissPopup(e) || DismissNativePopupKey(e))) return;
        if (e.Key == Key.Escape)
        {
            RaiseKeyDownPhase(_focused, e, DrawingRoutingStrategy.Bubble);
            keyRouted = true;
            if (e.Handled) { RememberPopupKey(e); return; }
        }
        if (DismissPopup(e)) return;
        if (e.Key == Key.Escape && DismissNativePopupKey(e)) return;
        UpdateAccessKeyHints(e);
        if (e.Key == Key.Tab && (e.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0 && _focused is not null)
        {
            DrawingInputRoutedEvents.RaiseKeyDown(_focused, e, DrawingRoutingStrategy.Bubble);
            keyRouted = true;
            if (e.Handled) return;
        }
        // Composite editors get the routed key before default traversal. Their
        // functional editing/navigation policy must not require a replacement editor template.
        if (traversal is not null && _focused is not null && !keyRouted)
        {
            DrawingInputRoutedEvents.RaiseKeyDown(_focused,e,DrawingRoutingStrategy.Bubble);keyRouted=true;
            if(e.Handled)return;
        }
        // The built-in traversal below runs only when the command's default runs; an application scene binding that
        // handles MoveFocusNext/Previous itself takes the key instead.
        var traverse = false;
        if (traversal is not null && !e.IsRepeat && RunSceneCommand(traversal, e, () => traverse = true) && !traverse) { e.Handled = true; return; }
        if (traverse)
        {
            var reverse = ReferenceEquals(traversal, DrawingSceneCommands.MoveFocusPrevious);
            tabScope?.LeaveSequentialFocusScope();
            if (_focused is IDrawingSequentialFocusNavigation within && within.MoveFocusWithin(reverse)) { e.Handled = true; return; }
            var origin = _focused;
            // Standard KeyboardNavigation.TabNavigation: None / Once reshape the order before stepping.
            var items = DrawingKeyboardNavigation.Apply(TabOrderElements(this).Where(x => x.Focusable && Usable(x)).ToArray(), _focused, reverse);
            var index = Array.FindIndex(items, item => ReferenceEquals(item, _focused));
            if (tabScope is not null)
            {
                var boundary = reverse ? Array.FindIndex(items, item => ReferenceEquals(SequentialFocusScope(item), tabScope))
                    : Array.FindLastIndex(items, item => ReferenceEquals(SequentialFocusScope(item), tabScope));
                if (boundary >= 0) index = boundary;
            }
            var step = reverse ? -1 : 1;
            var next = index + step;
            while (next >= 0 && next < items.Length && !IsSequentialTabStop(items[next])) next += step;
            // Cycle wraps and Contained stops at the edges of the nearest such container around the focus.
            if (DrawingKeyboardNavigation.Boundary(_focused) is { } edge &&
                (next < 0 || next >= items.Length || !DrawingKeyboardNavigation.Within(items[next], edge.Container)))
            {
                if (edge.Mode == KeyboardNavigationMode.Contained) { e.Handled = true; return; }
                var inside = Enumerable.Range(0, items.Length)
                    .Where(i => DrawingKeyboardNavigation.Within(items[i], edge.Container) && IsSequentialTabStop(items[i])).ToArray();
                if (inside.Length > 0) next = reverse ? inside[^1] : inside[0];
            }
            if (next >= 0 && next < items.Length) { SetFocus(items[next], reverse: reverse); if (ReferenceEquals(_focused, items[next]) && _focused is IDrawingSequentialFocusNavigation entered) entered.EnterSequentialFocus(reverse); e.Handled = true; }
            if (origin != null && !keyRouted) DrawingInputRoutedEvents.RaiseKeyDown(origin, e, DrawingRoutingStrategy.Bubble);
            return; // Boundary Tab remains native navigation.
        }
        if (_focused != null && !keyRouted) DrawingInputRoutedEvents.RaiseKeyDown(_focused, e, DrawingRoutingStrategy.Bubble);
        // Routed keys already offered every element's bindings on the way up; only an unrouted key needs the scan.
        if (!e.Handled && _focused is null && !keyRouted) HandleInputBindings(e);
        // Standard XYFocus engagement: Enter engages an element that requires it; Escape returns to the engaged element.
        if (!e.Handled && !e.IsRepeat && _focused is DrawingElement engageable &&
            engageable.GetValue(DrawingXYFocus.IsFocusEngagementEnabledProperty) && !engageable.GetValue(DrawingXYFocus.IsFocusEngagedProperty) &&
            TrySceneCommand(e, DrawingSceneCommands.EngageFocus, () => { engageable.SetValue(DrawingXYFocus.IsFocusEngagedProperty, true); return true; }))
            e.Handled = true;
        if (!e.Handled && DrawingXYFocus.Engaged(_focused) is { } engagedElement &&
            TrySceneCommand(e, DrawingSceneCommands.DisengageFocus, () => { engagedElement.SetValue(DrawingXYFocus.IsFocusEngagedProperty, false); SetFocus(engagedElement); return true; }))
            e.Handled = true;
        // Standard XYFocus: a direction key the focused element left unhandled moves focus in that direction.
        if (!e.Handled && _focused is DrawingElement xyOrigin && MatchSceneCommand(e, DrawingSceneCommands.MoveFocusLeft, DrawingSceneCommands.MoveFocusRight,
                DrawingSceneCommands.MoveFocusUp, DrawingSceneCommands.MoveFocusDown) is { } direction)
        {
            var directionKey = ReferenceEquals(direction, DrawingSceneCommands.MoveFocusLeft) ? Key.Left : ReferenceEquals(direction, DrawingSceneCommands.MoveFocusRight) ? Key.Right
                : ReferenceEquals(direction, DrawingSceneCommands.MoveFocusUp) ? Key.Up : Key.Down;
            if (RunSceneCommand(direction, e, () => DrawingXYFocus.Next(this, xyOrigin, directionKey, TabOrderElements(this).Where(x => x.Focusable && Usable(x))) is { } xyTarget
                    && SetFocusAndConfirm(xyTarget)))
                e.Handled = true;
        }
        if (!e.Handled) HandleControlHotKey(e);
        if (!e.Handled) TryHandleAccessKey(e);
        if (!e.Handled) HandleDefaultCancelButton(e);
    }
    private static bool PrimaryPress(PointerEventArgs e) => e.IsPrimaryPress;
    private static bool IsSequentialTabStop(IDrawingElement element) => element is not IDrawingTabStop stop || stop.IsTabStop;
    internal static IDrawingSequentialFocusScope? SequentialFocusScope(IDrawingElement? element)
    {
        for (var depth = 0; element is not null && depth < 16384; depth++, element = element.LogicalParent ?? element.VisualParent ?? element.TemplatedParent)
            if (element is IDrawingSequentialFocusScope scope) return scope;
        return null;
    }
    private bool SetFocusAndConfirm(IDrawingElement target) { SetFocus(target); return ReferenceEquals(_focused, target); }
    private static bool IsFocusNavigationKey(Key key) => key is Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or
        Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Space or Key.Return;
    public override void OnKeyUp(KeyEventArgs e)
    {
        using var commandRefresh = _commandSources;
        using var update = IsDisposed ? null : BeginUpdate();
        if (e.Key == Key.Escape) PopupKeyboardRoot._popupEscapeHeld = false;
        if (TextCompositionKeys.KeyUp(e, (object?)Window ?? this)) return;
        if (e.Key is Key.Menu or Key.LeftAlt or Key.RightAlt) HideAccessKeyHints();
        if (IsFocused && _focused != null) DrawingInputRoutedEvents.RaiseKeyUp(_focused, e);
    }
    /// <summary>Routes committed text to the focused element while the host has keyboard focus.</summary>
    /// <remarks>When driving a scene directly, call <c>scene.OnGotFocus(EventArgs.Empty)</c>
    /// and focus an enabled text input before sending text. HeadlessSceneHost supplies host
    /// focus on construction. Restore it after simulating focus loss.</remarks>
    public void OnTextInput(TextInputEventArgs e)
    {
        using var commandRefresh = _commandSources;
        if (IsFocused && _focused is { } focused && Usable(focused) && RouteTextInput(focused, e)) return;
        if (IsFocused && _focused is ITextInputTarget target && Usable(_focused))
        { SetFocusModality(true); target.OnTextInput(e); }
    }
    public void OnTextComposition(TextCompositionEventArgs e)
    {
        using var commandRefresh = _commandSources;
        if (IsFocused && _focused is ITextInputTarget target && Usable(_focused)) target.OnTextComposition(e);
    }
    private static IEnumerable<IDrawingElement> Elements(IDrawingContainer panel)
    {
        foreach (var child in panel.Children)
        { yield return child; if (child is IDrawingContainer nested) foreach (var item in Elements(nested)) yield return item; }
    }
    /// <summary>Tab traversal order: depth-first, with siblings stably ordered by TabIndex
    /// (standard XAML semantics). Without TabIndex values this equals <see cref="Elements"/>.</summary>
    private static IEnumerable<IDrawingElement> TabOrderElements(IDrawingContainer panel)
    {
        IEnumerable<IDrawingElement> children = panel.Children;
        var ordered = children.Any(child => child is DrawingElement { TabIndex: not int.MaxValue })
            ? children.Select((child, index) => (child, index))
                .OrderBy(item => item.child is DrawingElement element ? element.TabIndex : int.MaxValue).ThenBy(item => item.index)
                .Select(item => item.child)
            : children;
        foreach (var child in ordered)
        { yield return child; if (child is IDrawingContainer nested) foreach (var item in TabOrderElements(nested)) yield return item; }
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(WithdrawFocusAdorner);
        cleanup.Run(() => Window = null);
        cleanup.Dispose(_localizationSubscription);
        if (Content is { } content) content.Disposed -= RootContentDisposed;
        cleanup.Run(CancelFrameWork);
        cleanup.Run(ClearDragPreview); cleanup.Run(ClearDataDropPreview);
        if (_nativeDrag is { } drag) cleanup.Run(() => SystemDragCompleted(drag, DragEffect.None, true));
        _preparedHandle = null; _preparedDragSource = null;
        cleanup.Run(() => CancelFrameParticipants());
        if (_activeSceneRenderer is { } renderer) cleanup.Run(renderer.Detach);
        _detachedText?.Scope.Retire(); _detachedText = null; _detachedTextBackend = null; _surfaceText = null;
        cleanup.Run(DetachComposition);
        cleanup.Run(CancelStyleDispatch);
        if (_decorations is not null) cleanup.Run(_decorations.Dispose);
        cleanup.Run(HideToolTip);
        cleanup.Dispose(_toolTips); _toolTips = null;
        cleanup.Dispose(_messages); _messages = null;
        cleanup.Dispose(_popups); _popups = null;
        cleanup.Run(ReleaseNativeHosts);
        cleanup.Run(ClearDrawingInputPanes);
        cleanup.Dispose(_postLayout); _postLayout = null;
        _templatePageScopes = Array.Empty<DrawingStyleScope>();
        _templateFallbackHosts = Array.Empty<IDrawingDataTemplateHost>();
        if (_pageScope is not null) cleanup.Run(_pageScope.Dispose);
        if (_applicationScope is not null) cleanup.Run(_applicationScope.Dispose);
        cleanup.Run(Animations.Dispose);
        cleanup.Run(ImageCache.Clear);
        cleanup.Run(() => OnLostFocus(EventArgs.Empty));
        cleanup.Run(() => base.OnDispose());
        cleanup.ThrowIfAny();
    }

    private sealed partial class SceneRenderer(DrawingScene scene) : IRenderSurfaceRenderer, IAnimationContinuation
    {
        bool IAnimationContinuation.AnimationOnly => scene._frameContinuationRequested && scene._animationOnly;
        // Created on Attach; the draw callback uses damage negotiated after the native lock.
        private DrawingRenderer? _renderer;
        private IRenderSurface? _surface;
        private bool _attached;
        private bool _paintingSession, _resizing, _surfaceSized;
        private RenderSurfaceInfo? _lastInfo;
        private bool _pendingRendererDetach;
        private long _attachmentVersion;
        private IDrawingElement[] _preparationParts = Array.Empty<IDrawingElement>();
        private long _preparationTreeVersion = -1;
        private bool _preparationTreeReusable;
        // Cache only current scene branches, not every element in a large tree.
        private const int MaximumPreparationBranches = 64;
        private readonly Dictionary<IDrawingElement, IDrawingElement[]> _preparationBranches =
            new(DrawingElementIdentityComparer.Instance);
        private bool IsCurrent(long version) => _attached && _attachmentVersion == version &&
            !scene.IsDisposed && ReferenceEquals(scene._activeSceneRenderer, this);
        internal IRenderSurfaceTextLayoutFeature? TextLayoutOutsideFrame =>
            !_paintingSession && !_resizing && _lastInfo is not null && _surface is { IsAvailable: true } surface
                ? surface.GetFeature<IRenderSurfaceTextLayoutFeature>() : null;
        // Available from the moment the backend knows its size until painting starts, and between frames.
        internal IRenderSurfaceTextLayoutFeature? TextLayoutFeature => _paintingSession ? null : SurfaceTextFeature;
        // Identifies the owner of existing layouts, which stay valid while the scene paints.
        internal IRenderSurfaceTextLayoutFeature? SurfaceTextFeature =>
            _surfaceSized && _surface is { IsAvailable: true } surface
                ? surface.GetFeature<IRenderSurfaceTextLayoutFeature>() : null;
        internal bool IsPainting => _paintingSession;
        public void Attach(IRenderSurface surface)
        {
            if (_paintingSession || _pendingRendererDetach || _resizing || scene._detachingRenderer || scene._pendingRendererCleanup)
                throw new InvalidOperationException("Cannot attach during drawing-session cleanup.");
            if (scene.IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
            if (scene._rendererAttached) throw new InvalidOperationException("Scene already attached to a surface.");
            scene.RetireDetachedText();
            _renderer ??= new((context, info, frame) =>
            {
                using var text = scene.EnterTextContext(context);
                try
                {
                    Paint(context, scene, scene, info, true,
                        repaintDamage: frame.Damage, repaintRegions: frame.DamageRegions,
                        cull: scene._compositionElements.Count > 0 ? null :
                            frame.Damage ?? new Rect(0, 0, scene.LayoutRect.Width, scene.LayoutRect.Height));
                }
                catch (Exception error)
                {
                    RenderSurfaceController.MarkContentError(error);
                    throw;
                }
            });
            _renderer.Attach(surface);
            _surface = surface;
            try { scene.AttachComposition(surface); }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(_renderer.Detach); cleanup.Run(scene.DetachComposition); cleanup.ThrowIfAny(); throw;
            }
            scene._damage.TracksRegions = surface.GetFeature<IRenderSurfaceRegionDamageFeature>() is not null;
            scene._rendererAttached = _attached = true;
            scene._activeSceneRenderer = this;
            scene._frameThread = Environment.CurrentManagedThreadId;
            _attachmentVersion++;
            try { scene.RenderSurfaceAttached?.Invoke(scene, EventArgs.Empty); scene.RequestWaitingFrames(); }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(Detach); cleanup.ThrowIfAny(); throw;
            }
        }
        public void Resize(RenderSurfaceInfo info)
        {
            if (!_attached) throw new InvalidOperationException("The renderer is detached.");
            if (_paintingSession || scene.IsRendering || _resizing) throw new InvalidOperationException("Cannot resize during drawing.");
            if (info is null) throw new ArgumentNullException(nameof(info));
            scene._geometryVersion++;
            scene._preparationDirty = true;
            var attachment = _attachmentVersion;
            _resizing = true;
            _surfaceSized = false;
            var changing = scene._compositionSurfaceChanging; scene._compositionSurfaceChanging = true;
            try
            {
                // Retiring density/generation resources invalidates many descendants.
                // Publish input geometry only after the final allocation is installed.
                using var update = scene.BeginUpdate();
                using var reads = BindableInheritedReadScope.Current is null ? scene._geometryReads.Enter() : null;
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(scene.NotifyCompositionSurfaceChanging);
                // All subscribers see the boundary even if one fails. Reentrant detach wins over resize.
                if (IsCurrent(attachment))
                {
                    cleanup.Run(() => _renderer!.Resize(info));
                    if (_lastInfo is { } previous && (previous.Generation != info.Generation ||
                        previous.ScaleX != info.ScaleX || previous.ScaleY != info.ScaleY))
                        cleanup.Run(() => scene.ReleaseSurfaceDrawingResources(previous.Generation == info.Generation));
                    _lastInfo = info;
                    _surfaceSized = IsCurrent(attachment);
                    if (IsCurrent(attachment)) cleanup.Run(() => scene.UpdateLayoutScale(info));
                    if (IsCurrent(attachment)) cleanup.Run(() => scene.ResizeComposition(info));
                    if (IsCurrent(attachment)) cleanup.Run(() =>
                    {
                        try { scene.Arrange(new Rect(info.LogicalSize)); }
                        catch (Exception error)
                        {
                            RenderSurfaceController.MarkContentError(error);
                            throw;
                        }
                    });
                }
                cleanup.ThrowIfAny();
            }
            finally { scene._compositionSurfaceChanging = changing; _resizing = false; }
        }
        public void Render(RenderFrame frame)
        {
            scene.ValidateWindowPresentation?.Invoke();
            if (scene.IsRendering) throw new InvalidOperationException("Scene rendering cannot be reentered.");
            if (scene._flushingStyleDispatch) throw new InvalidOperationException("Scene rendering cannot reenter style capture.");
            using var processing = DispatcherProcessing.Disable();
            try
            {
                using (RenderPerformanceDiagnostics.Begin("Scene.Style.Flush", nameof(DrawingScene))) scene.FlushStyleDispatch();
                scene.IsRendering = true;
                RenderCore(frame);
            }
            catch (Exception error) { scene._decorations?.PresentationFailed(error); throw; }
            finally { scene.IsRendering = false; }
            // Native slots move after drawing so both follow the same layout/scroll state of this frame.
            scene.SyncNativeHosts();
        }
        private void RenderCore(RenderFrame frame)
        {
            scene._frameContinuationRequested = false;
            using var popupFrame = scene.NativePopupNavigationRoot is not null && RenderPerformanceDiagnostics.Sink is not null
                ? RenderPerformanceDiagnostics.Begin("Popup.Frame", $"{scene.LayoutRect.Size}; delta={frame.Delta.TotalMilliseconds:F3}; animations={scene.Animations.HasActiveAnimations}; participants={scene._frameParticipants.Count}; focused={scene.IsFocused}") : default;
            using var update = scene.BeginUpdate();
            var attachment = _attachmentVersion;
            if (scene._compositionCallbackError is { } callbackError)
            { scene._compositionCallbackError = null; System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(callbackError).Throw(); }
            scene._decorations?.PrepareFrame();
            // Composition changes may move decoration outside previous damage bounds.
            if (scene._subtreeReplacementFrame)
            {
                frame = new(frame.Number, frame.Timestamp, frame.Delta, null, frame.DisplayTiming);
                scene._subtreeReplacementFrame = false;
            }
            scene.DispatchAnimationFrames(frame.Timestamp);
            if (!IsCurrent(attachment)) return;
            scene.AdvanceComposition(frame.Delta < TimeSpan.Zero ? TimeSpan.Zero : frame.Delta);
            scene.Animations.Tick(frame.Delta < TimeSpan.Zero ? TimeSpan.Zero : frame.Delta);
            scene.AdvanceFrameParticipants(frame.Delta);
            if (!IsCurrent(attachment)) return;
            scene.AdvanceToolTip(frame.Delta < TimeSpan.Zero ? TimeSpan.Zero : frame.Delta);
            scene.AdvanceHold();
            scene.AdvanceContextPress();
            scene._commandSources?.Flush();
            if (!IsCurrent(attachment)) return;
            scene.FlushFrameWork();
            if (IsCurrent(attachment) && scene._pointerLayoutPending) scene.ValidateInput();
            // A before-render callback can unmount/dispose its host. Cancellation is
            // allowed to interrupt this frame without touching a detached renderer.
            if (!IsCurrent(attachment)) return;
            long? paintVersion = !frame.AllowsSkippingPaint || scene._damage.HasPending || scene._preparationDirty
                ? PaintFrame(frame, scene) : null;
            if (!IsCurrent(attachment)) return;
            scene.PublishWindowInputRegion();
            if (!IsCurrent(attachment)) return;
            scene.CommitComposition();
            if (paintVersion is long version)
            {
                scene._decorations?.Presented();
                scene.SharedContentPresented?.Invoke(scene, EventArgs.Empty);
                using (RenderPerformanceDiagnostics.Begin("Scene.Damage", nameof(DrawingScene)))
                    scene._damage.Capture(scene, _preparedDamageVersion ?? version, _retainBoundedRepair);
                if (_retainBoundedRepair) scene.InvalidateVisualFromDescendant();
                else if (_needsDamageRepair) scene.InvalidateFor(scene);
            }
            if (scene.Animations.HasActiveAnimations) scene.Animations.RequestNextFrame();
            scene.RequestParticipantFrames();
            scene.RequestCompositionFrames();
            scene._decorations?.PrepareNextFrame();
            if (scene._toolTips?.IsPending == true || scene._decorations?.IsAwaitingBackend == true) scene.RequestContinuationFrame();
        }

        private long PaintFrame(RenderFrame frame, DrawingScene scene)
        {
            var damageFeature = _surface?.GetFeature<IRenderSurfaceDamageFeature>();
            // Without a native clip the frame can still grow: only SetDamage limits it.
            var growing = damageFeature is not null || _surface is IRenderSurfaceDamageHost and not IRenderSurfaceExposeHost;
            var initial = frame.AllowsSkippingPaint ? default(Rect) : frame.Damage;
            if (frame.DamageRegions is null && initial is Rect prior && scene._damage.HasPending &&
                (prior.IsEmpty || growing))
            {
                // Deferred viewport work can invalidate pixels after the display link started, and an element that moves in
                // a frame callback leaves the damage that asked for the frame. Retained software targets acquire their clip below.
                var live = scene._damage.Pending is { } dirty ? DrawingEffectBounds.Union(prior, dirty) : (Rect?)null;
                if (live != prior)
                {
                    frame = new RenderFrame(frame.Number, frame.Timestamp, frame.Delta, live, frame.DisplayTiming);
                    if (damageFeature is null) (_surface as IRenderSurfaceDamageHost)?.SetDamage(live);
                }
            }
            damageFeature?.SetDamage(frame.Damage);
            var version = scene._damage.Version;
            _preparedDamageVersion = null;
            _needsDamageRepair = false;
            _retainBoundedRepair = false;
            scene.CurrentRenderFrame = frame;
            _paintingSession = true;
            try
            {
                using var timing = RenderPerformanceDiagnostics.Begin("Scene.PaintAndSubmit", nameof(DrawingScene));
                _renderer!.Render(frame);
            }
            catch (Exception error)
            {
                _paintingSession = false;
                scene.CurrentRenderFrame = null;
                CompleteDeferredDetach(error);
                throw;
            }
            finally { _paintingSession = false; scene.CurrentRenderFrame = null; }
            CompleteDeferredDetach();
            return version;
        }
        public void Detach()
        {
            if (!_attached) return;
            _attached = false; _surface = null; scene._rendererAttached = false; _lastInfo = null; _surfaceSized = false;
            scene._surfaceText = null;
            scene._activeSceneRenderer = null;
            scene._pointerLayoutPending = false;
            _attachmentVersion++;
            InvalidatePreparationTree();
            // DrawingRenderer forbids mid-session detach. Stop all scene work now,
            // then release the backend/resources after its current session has ended.
            if (_paintingSession) _pendingRendererDetach = scene._pendingRendererCleanup = true;
            scene._damage.Reset();
            var detaching = scene._detachingRenderer; scene._detachingRenderer = true;
            try
            {
                var cleanup = new DrawingNotificationBatch();
                cleanup.Run(scene.CancelStyleDispatch);
                cleanup.Run(scene.HideToolTip);
                cleanup.Run(scene.ClosePopups);
                cleanup.Run(scene.CancelFrameWork);
                cleanup.Run(() => scene.CancelFrameParticipants(detaching: !scene.IsDisposed));
                cleanup.Run(scene.CancelInputSessions);
                if (!_paintingSession) cleanup.Run(() => _renderer!.Detach());
                cleanup.Run(scene.DetachComposition);
                if (!_paintingSession) cleanup.Run(() => scene.ReleaseSurfaceDrawingResources(false));
                cleanup.ThrowIfAny();
            }
            finally { scene._detachingRenderer = detaching; }
        }
        private void CompleteDeferredDetach(Exception? drawingError = null)
        {
            if (!_pendingRendererDetach) return;
            _pendingRendererDetach = false;
            try
            {
                var cleanup = new DrawingNotificationBatch();
                if (drawingError is not null) cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(drawingError).Throw());
                cleanup.Run(() => _renderer!.Detach());
                cleanup.Run(() => scene.ReleaseSurfaceDrawingResources(false));
                cleanup.ThrowIfAny();
            }
            finally { scene._pendingRendererCleanup = false; }
        }
        private static void UpdateRootLayout(IDrawingElement element, DrawingScene scene)
        {
            using var reads = BindableInheritedReadScope.Current is null ? scene._geometryReads.Enter() : null;
            using var timing = RenderPerformanceDiagnostics.Begin("Scene.Layout", nameof(DrawingScene));
            element.UpdateLayout(); scene.RefreshAdorners(); scene.RefreshPopups();
        }
        private long? _preparedDamageVersion;
        private bool _needsDamageRepair;
        private bool _retainBoundedRepair;
        private void Paint(IDrawingContext context, DrawingScene scene, IDrawingElement element,
            RenderSurfaceInfo info, bool root = false, int activeLayers = 0,
            DrawingTransform parentTransform = default, Rect? cull = null, DrawingElement? snapshotRoot = null, bool excludeRootTransform = false,
            Rect? inheritedClip = null, Rect? repaintDamage = null, IReadOnlyList<Rect>? repaintRegions = null)
        {
            var attachment = _attachmentVersion;
            if (!IsCurrent(attachment)) return;
            var preparationSettled = false;
            if (root)
            {
                using var preparation = RenderPerformanceDiagnostics.Begin("Scene.Prepare", nameof(DrawingScene));
                UpdateRootLayout(element, scene);
                // Backend resources belong to their elements, not a catalogue of text controls.
                // Bound convergence; invalidation requests another frame if a custom layout
                // keeps changing. Tree replacement also requires a new preparation pass.
                for (var pass = 0; pass < 3 && IsCurrent(attachment); pass++)
                {
                    if (!PrepareRender(context, attachment)) { preparationSettled = true; break; }
                    if (!IsCurrent(attachment)) return;
                    UpdateRootLayout(element, scene);
                }
            }
            if (!IsCurrent(attachment)) return;
            if (root)
            {
                var pending = scene._damage.Pending;
                scene.InvalidateDamagedBackdrops(pending);
                _needsDamageRepair = repaintDamage is { } acquired && scene._damage.HasPending &&
                    (pending is not { } dirty || (repaintRegions is { } clips
                        ? scene._damage.PendingRegions is { } regions
                            ? regions.Any(region => !RenderDamageRegion.Covers(clips, region))
                            : !RenderDamageRegion.Covers(clips, dirty)
                        : dirty.Left < acquired.Left || dirty.Top < acquired.Top ||
                          dirty.Right > acquired.Right || dirty.Bottom > acquired.Bottom));
                // A retained target can repair known preparation damage with the
                // recorded bounds. Unknown damage and paint-time mutations still
                // require the conservative full repaint.
                _retainBoundedRepair = _needsDamageRepair && preparationSettled && pending is not null &&
                    _surface?.GetFeature<IRenderSurfaceDamageFeature>() is not null;
                if (preparationSettled && (!_needsDamageRepair || _retainBoundedRepair))
                    _preparedDamageVersion = scene._damage.Version;
            }
            using var traversal = RenderPerformanceDiagnostics.Begin("Scene.Traverse", nameof(DrawingScene));
            // The negotiated exact clip can cull disconnected ordinary ink.
            // Keep the rectangle-count guard independent of native band splitting.
            var sparse = _backdropPath.Count == 0 && repaintRegions is { Count: > 1 and <= RenderDamageRegion.MaximumRectangles } &&
                _surface?.GetFeature<IRenderSurfaceSparseTraversalFeature>() is not null ? repaintRegions : null;
            PaintCore(context, scene, element, info, root, activeLayers, parentTransform, cull,
                snapshotRoot, excludeRootTransform, inheritedClip, sparse: sparse);
        }
        // A wide paint walk repeats every frame. Reuse retained entries and the direct slots
        // without regrowing an oversized dictionary after every paint.
        private readonly BindableInheritedReadScope _paintReads = new(maximumEntries: BindableInheritedReadScope.RetainedEntryLimit);
        private void PaintCore(IDrawingContext context, DrawingScene scene, IDrawingElement element,
            RenderSurfaceInfo info, bool root = false, int activeLayers = 0,
            DrawingTransform parentTransform = default, Rect? cull = null, DrawingElement? snapshotRoot = null,
            bool excludeRootTransform = false, Rect? inheritedClip = null, bool ownContentOnly = false, bool nativeChildPosition = false,
            IReadOnlyList<Rect>? sparse = null)
        {
            // Reuse tracked ancestor contributions only within this synchronous
            // paint walk. Writes/reparenting invalidate the existing read scope;
            // defaults and virtual user policy remain live, including in OnDraw.
            using var reads = BindableInheritedReadScope.Current is null ? _paintReads.Enter() : null;
            if (element.IsDisposed || !element.IsVisible || snapshotRoot is null && scene._decorations?.Suppresses(element) == true ||
                _excluded?.Contains(element) == true ||
                scene.ConnectedFlights.Count != 0 && !ReferenceEquals(element, snapshotRoot) && scene.IsInFlight(element)) return;
            // An empty bounds clip suppresses the entire subtree, including rounded
            // clips whose path builder correctly rejects zero-area geometry.
            if (element.ClipToBounds && (element.LayoutRect.Width <= 0 || element.LayoutRect.Height <= 0)) return;

            // —— 托管侧累计变换（与下方 context 的 Concat 镜像，供剔除与子树传播）——
            // 组合顺序与 DamageTracker.Visit 完全一致：Concat(next) 中 next 先作用于点。
            var captureRoot = ReferenceEquals(element, snapshotRoot);
            var layout = element.LayoutRect;
            var moved = !root && !captureRoot && (layout.X != 0 || layout.Y != 0);
            var elementTransform = captureRoot && excludeRootTransform ? DrawingTransform.Identity : TransformOf(element);
            // root 是变换链的起点（全零 default 不参与 Concat —— 那是奇异矩阵，Validate 必抛）。
            var sceneTransform = root || captureRoot ? elementTransform : !moved ? parentTransform : new DrawingTransform(
                parentTransform.M11, parentTransform.M12, parentTransform.M21, parentTransform.M22,
                parentTransform.M11 * layout.X + parentTransform.M21 * layout.Y + parentTransform.OffsetX,
                parentTransform.M12 * layout.X + parentTransform.M22 * layout.Y + parentTransform.OffsetY);
            if (root || captureRoot) sceneTransform.Validate();
            else if (!elementTransform.IsIdentity) sceneTransform = sceneTransform.Concat(elementTransform);
            // 3D projection (Rotate3DTransform): an edge-on plane draws nothing. Inside a projection the scene-space
            // cull and clip bounds no longer apply, so the subtree is drawn conservatively and composited through it.
            var projection = captureRoot && excludeRootTransform ? null : DrawingPresentation.GetProjection(element);
            if (projection is { } plane)
            {
                if (!plane.TryInvert(out _)) return;
                cull = null; sparse = null; inheritedClip = null; activeLayers++;
            }

            var clipGeometry = (element as IDrawingGeometryClip)?.Clip;
            var geometryBounds = clipGeometry is not null ? clipGeometry.Bounds ?? Rect.Zero : (Rect?)null;
            if (geometryBounds is { IsEmpty: true }) return;
            // A geometry clip caps even raster output, so its bounds can safely reject the subtree.
            if (geometryBounds is { } clippedBounds && cull is { } clipCull &&
                DrawingEffectBounds.Intersect(SceneBounds(sceneTransform, clippedBounds), clipCull).IsEmpty) return;

            // 效果链单趟扫描（替代 Any/Any/Sum 三次枚举 + 闭包），语义与逐个判定完全一致。
            var effects = EffectsOf(element);
            var hasRaster = false;
            var suppresses = false;
            var effectLayers = 0;
            for (var i = 0; i < effects.Count; i++)
            {
                var handler = scene.EffectHandlers.Resolve(effects[i]);
                if (handler is BuiltInDrawingEffectHandlers.ShaderHandler &&
                    context is not IShaderEffectLayerDrawingContext { SupportsShaderEffects: true }) continue;
                if (handler is BuiltInDrawingEffectHandlers.PixelHandler &&
                    context is not IPixelEffectLayerDrawingContext) continue;
                if (handler.IsRaster) hasRaster = true;
                if (handler.SuppressesDrawing(effects[i])) suppresses = true;
                effectLayers += handler.LayerCount;
            }

            // —— 阶段三：脏区剔除 ——
            // 两档：SkipSubtree（ClipToBounds 且布局界不碰脏区，子树被父裁剪锁死）连递归
            // 一起省；ShouldSkipDraw 只跳过自身绘制，子树递归照常（子元素可经 RenderTransform
            // 越出父界，各有自己的判定）。栅格效果元素永不剔除（合成输出越出墨迹界）。
            // Cold text can have zero provisional height until its backend measures it in Draw.
            // Do not suppress that measurement; positive-size offscreen subtrees can be skipped.
            var skipOwnContent = false;
            if (cull is { } region && element.LayoutRect.Width > 0 && element.LayoutRect.Height > 0)
            {
                // sceneTransform 已包含布局位置；裁剪判定必须使用元素局部边界，避免重复偏移。
                var layoutBounds = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
                if (element.ClipToBounds)
                {
                    if (SceneCuller.ShouldSkipDraw(sceneTransform, layoutBounds, hasRaster, region, sparse)) return;
                    // Clipped ink is this same layout bound: a second leaf test
                    // cannot reject anything the subtree test just accepted.
                }
                else if (element is not IDrawingContainer or IDrawingInlineChildHost && SceneCuller.ShouldSkipDraw(sceneTransform,
                    (element as IDrawingInkBounds)?.LocalInkBounds, hasRaster, region, sparse))
                    return; // Containers must still visit overflowing children.
                else if (!element.ClipToBounds && element.GetType() == typeof(DrawingBorder))
                    // This exact painter only draws its bounded chrome when unclipped;
                    // OnDraw does not change the state inherited by children. Cull its
                    // own ink (including box shadows), while still visiting overflow.
                    // Custom painters and raster-effect sources remain conservative.
                    skipOwnContent = SceneCuller.ShouldSkipDraw(sceneTransform,
                        ((IDrawingInkBounds)element).LocalInkBounds, hasRaster, region, sparse);
            }

            using var state = context.Save();
            // Template roots commonly fill their owner at (0,0). An identity
            // layout translation changes no state, but costs a native matrix or
            // a Wasm command at every wrapper/presenter in every retained frame.
            if (moved && !nativeChildPosition) context.ConcatTransform(DrawingTransform.Translation(layout.X, layout.Y));
            if (!elementTransform.IsIdentity) context.ConcatTransform(elementTransform);
            using var projectionLayer = projection is { } projected ? scene.PushProjection(context, element, projected, snapshotRoot) : null;
            // Template wrappers commonly repeat the owner's exact clip. Keep a
            // conservative scene-space bound of the active clip and omit only a
            // rectangle that contains it completely under an axis-aligned transform.
            // Rotated/skewed clips still take the native path, as do snapshot roots.
            var childClip = inheritedClip;
            if (element is IDrawingPresentationClip { PresentationClip: { } presentationClip })
            {
                context.ClipRectangle(presentationClip);
                var bounds = SceneBounds(sceneTransform, presentationClip);
                childClip = childClip is { } activeClip ? DrawingEffectBounds.Intersect(activeClip, bounds) : bounds;
            }
            var opacity = captureRoot ? 1 : OpacityOf(element);
            DrawingPath? roundedContentClip = null;
            if (root || element.ClipToBounds)
            {
                var localClip = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
                var bounds = SceneBounds(sceneTransform, localClip);
                if (element is DrawingElement rounded && !rounded.CornerRadius.IsZero)
                {
                    if (context is not IRoundedRectangleClipDrawingContext && context is not IPathClipDrawingContext)
                        throw new NotSupportedException("Rounded bounds clipping requires IPathClipDrawingContext.");
                    if (effects.Count == 0 && opacity == 1 && rounded.CanDrawRoundedChromeBeforeClip)
                    { roundedContentClip = DrawingRoundedRectangle.GetPath(localClip, rounded.CornerRadius); context.ClipRectangle(localClip); }
                    else DrawingRoundedRectangle.ClipOrPath(context, localClip, rounded.CornerRadius);
                }
                else if (inheritedClip is not { } prior || sceneTransform.M12 != 0 || sceneTransform.M21 != 0 ||
                    bounds.Left > prior.Left || bounds.Top > prior.Top || bounds.Right < prior.Right || bounds.Bottom < prior.Bottom)
                    context.ClipRectangle(localClip);
                childClip = inheritedClip is { } active ? DrawingEffectBounds.Intersect(active, bounds) : bounds;
            }
            if (clipGeometry is not null)
                (context as IPathClipDrawingContext ?? throw new NotSupportedException(
                    "Geometry Clip requires IPathClipDrawingContext; use a path-capable drawing backend (WinUI: Win2D)."))
                    .ClipPath(DrawingGeometry.Freeze(clipGeometry).Path, clipGeometry.FillRule);
            if (geometryBounds is { } geometryClip)
            {
                var bounds = SceneBounds(sceneTransform, geometryClip);
                childClip = childClip is { } active ? DrawingEffectBounds.Intersect(active, bounds) : bounds;
            }
            if (opacity == 0) return;
            if (suppresses) return;
            // OpacityMask / BlendMode: an isolated blend layer (plus the mask layer while it is applied).
            var blending = element is DrawingElement { HasBlendLayer: true } && context is IBlendLayerDrawingContext;
            var layerCount = activeLayers + (opacity < 1 ? 1 : 0) + effectLayers + (blending ? 2 : 0);
            if (layerCount > 0)
            {
                long estimate;
                try { estimate = checked((long)info.PixelWidth * info.PixelHeight * 4 * layerCount); }
                catch (OverflowException) { throw new InvalidOperationException("Drawing layer budget exceeded."); }
                if (estimate > scene.LayerBudgetBytes)
                    throw new InvalidOperationException("Drawing layer budget exceeded.");
            }
            Rect? effectBounds = (hasRaster || opacity < 1 || blending) &&
                DrawingEffectBounds.TryCalculate(element, scene.EffectHandlers, out var calculatedBounds) &&
                !calculatedBounds.IsEmpty ? calculatedBounds : null;
            using var blendLayer = blending ? DrawingBlendLayerScope.Begin(context, (DrawingElement)element, effectBounds, scene.LayerBudgetBytes) : null;
            using var layer = opacity < 1 && context is IBoundedOpacityLayerDrawingContext boundedOpacity && effectBounds is {} opacityBounds
                ? boundedOpacity.PushOpacity(opacity, opacityBounds)
                : opacity < 1
                ? (context as IOpacityLayerDrawingContext ?? throw new NotSupportedException(
                    "This drawing backend does not support composited opacity.")).PushOpacity(opacity)
                : null;
            // 元素纪元键：session 侧键控效果缓存据此在子树像素未变时跳过回读 + 滤波
            //（见 EffectLayerKey / DrawingDamageTracker.Record 的提升注释）。
            var key = snapshotRoot is null && element is IDrawingRenderRevision ownerElement
                ? new EffectLayerKey(element, ownerElement.EffectEpoch)
                : default;
            using var effectScope = BeginEffects(context, effects, scene,
                scene.LayerBudgetBytes, effectBounds, key, element);
            // A native semantic container still paints the actual template. Snapshot
            // output remains inert drawing and must not publish interactive peers.
            using var nativeControl = snapshotRoot is null
                ? (context as IDrawingNativeControlPresentationContext)?.BeginNativeControl(element)
                : null;
            // CacheMode: draw the retained subtree layer while its content epoch is unchanged; otherwise record the subtree
            // into it. Recording paints the whole subtree (no scene culling or clip elision against the outer target).
            IDrawingState? cacheRecord = null;
            if ((snapshotRoot is null && nativeControl is null || RenderPerformanceDiagnostics.IsEnabled) &&
                element is DrawingElement { CacheMode: BitmapCache bitmapCache } cachedElement)
            {
                if (snapshotRoot is not null) ReportCacheDecision(context, element, "Scene.Cache.Bypass.Snapshot");
                else if (nativeControl is not null) ReportCacheDecision(context, element, "Scene.Cache.Bypass.NativePresentation");
                else if (context is not ICachedLayerDrawingContext cachedLayers) ReportCacheDecision(context, element, "Scene.Cache.Bypass.UnsupportedBackend");
                else
                {
                    // The cache records local ink inside the outer projection scope; projected extents crop source pixels.
                    var cacheBounds = DrawingEffectBounds.TryCalculateSource(element, scene.EffectHandlers, out var inkBounds) && !inkBounds.IsEmpty
                        ? inkBounds : new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
                    var cacheKey = new EffectLayerKey(element, cachedElement.EffectEpoch, 1);
                    bool hit;
                    try { hit = cachedLayers.TryDrawCachedLayer(cacheKey, cacheBounds, bitmapCache.RenderAtScale); }
                    catch { ReportCacheDecision(context, element, "Scene.Cache.Error.Replay"); throw; }
                    if (hit)
                    {
                        ReportCacheDecision(context, element, "Scene.Cache.Hit");
                        scene.DrawChildComposition(context, element, info, layerCount);
                        return;
                    }
                    try { cacheRecord = cachedLayers.PushCachedLayer(cacheKey, cacheBounds, bitmapCache.RenderAtScale, scene.LayerBudgetBytes); }
                    catch { ReportCacheDecision(context, element, "Scene.Cache.Error.RecordStart"); throw; }
                    ReportCacheDecision(context, element, "Scene.Cache.RecordStarted");
                    cull = null; sparse = null; childClip = null;
                    skipOwnContent = false; // A reusable layer needs its complete source.
                }
            }
            using var cacheScope = cacheRecord;
            if (element is GlassSurface glass)
                PaintGlass(context, glass, info, sceneTransform, layerCount, snapshotRoot is null);
            if (!skipOwnContent)
            {
                var reused = false;
                using var retained = snapshotRoot is null && context is IDrawingRetainedContentPresentationContext retainedContext
                    ? retainedContext.BeginElementContent(element, roundedContentClip, out reused) : null;
                if (!reused)
                {
                    using (RenderPerformanceDiagnostics.Begin("Scene.Draw.Content", nameof(DrawingScene)))
                    {
                        // Standard RenderOptions.EdgeMode (inherited): aliased shape edges for this element's own content.
                        using var edge = context is IEdgeModeDrawingContext edges && element is DrawingElement edgeOwner &&
                            edgeOwner.GetValue(DrawingRenderOptions.EdgeModeProperty) == MicroSugar.Mxui.Media.EdgeMode.Aliased ? edges.Save() : null;
                        if (edge is not null) ((IEdgeModeDrawingContext)context).SetEdgeMode(MicroSugar.Mxui.Media.EdgeMode.Aliased);
                        // Standard TextOptions (inherited): text rendering for this element's own content.
                        using var text = context is ITextOptionsDrawingContext texts && element is DrawingElement textOwner &&
                            DrawingRenderOptions.TextOptions(textOwner) is { IsDefault: false } textOptions ? texts.Save() : null;
                        if (text is not null) ((ITextOptionsDrawingContext)context).SetTextOptions(DrawingRenderOptions.TextOptions((DrawingElement)element));
                        if (snapshotRoot is null) scene.DrawCompositionContent(context, element, roundedContentClip);
                        else
                        {
                            // Retain shaped runs only for this element's content, not the entire tree.
                            using var textScope = SnapshotTextLayouts.IsActive ? new SnapshotTextLayouts(context) : null;
                            scene.DrawElementContent(context, element, roundedContentClip);
                            if (_regionCull is not null) DrawingOpaqueFill.Painted(element, sceneTransform, childClip, layerCount);
                        }
                    }
                    retained?.Complete();
                }
            }
            // Backend clipping alone does not avoid managed traversal/commands.
            // Propagate each ordinary viewport's scene-space clip to descendants.
            // A raster layer may sample otherwise invisible source pixels (blur,
            // shadow or custom effects), so its source subtree remains conservative.
            var nativePaint = (nativeControl as IDrawingNativeViewportPresentationScope)?.ContentPaintBounds;
            var childCull = hasRaster ? null : nativePaint is { } sourceBounds ? SceneBounds(sceneTransform, sourceBounds) : cull;
            // A native viewport clips the final output after its independent
            // scroll transform. Its source buffer must not be culled or have
            // descendant clips elided against the old visible scene rectangle.
            if (nativePaint is not null) childClip = null;
            // Effect layers can establish their own source target/clip. Do not
            // elide descendant clips based on an outer target's clip state.
            if (effects.Count != 0 || opacity < 1 || !PreservesChildClip(element)) childClip = null;
            if (nativePaint is null && childCull is { } inherited && (root || element.ClipToBounds))
            {
                var clip = SceneBounds(sceneTransform, new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height));
                var left = Math.Max(inherited.Left, clip.Left); var top = Math.Max(inherited.Top, clip.Top);
                var right = Math.Min(inherited.Right, clip.Right); var bottom = Math.Min(inherited.Bottom, clip.Bottom);
                childCull = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
            }
            if (childCull is { } inheritedGeometry && geometryBounds is { } localGeometryBounds)
            {
                var geometryRegion = SceneBounds(sceneTransform, localGeometryBounds);
                childCull = DrawingEffectBounds.Intersect(inheritedGeometry, geometryRegion);
            }
            if (!ownContentOnly && element is IDrawingContainer panel)
            {
                var nativeChildLayout = nativeControl as IDrawingNativeChildLayoutScope;
                IDrawingElement? lastChild = null;
                if (_backdropPath.Count != 0) _backdropPath.TryGetValue(element, out lastChild);
                foreach (var child in PaintOrder(panel))
                {
                    if (!ReferenceEquals(child.VisualParent, panel)) continue;
                    if (ReferenceEquals(child, lastChild) && !_backdropPath.ContainsKey(child)) break;
                    using var childSlot = nativeChildLayout?.BeginChild(child);
                    PaintCore(context, scene, child, info, activeLayers: layerCount, parentTransform: sceneTransform,
                        cull: childCull, snapshotRoot: snapshotRoot, inheritedClip: childClip, nativeChildPosition: childSlot is not null,
                        sparse: childCull is not null && nativePaint is null && effects.Count == 0 && opacity == 1 ? sparse : null);
                    if (ReferenceEquals(child, lastChild)) break;
                }
            }
            if (snapshotRoot is null) scene.DrawChildComposition(context, element, info, layerCount);
        }

        private static void ReportCacheDecision(IDrawingContext context, IDrawingElement element, string stage)
        {
            // No formatting, per-element records, subscriptions or clocks when diagnostics are disabled.
            if (!RenderPerformanceDiagnostics.IsEnabled) return;
            var subject = (context.GetType().FullName ?? context.GetType().Name) + " | " +
                (element.GetType().FullName ?? element.GetType().Name);
            if (element is DrawingControl { StyleId: { } id }) subject += " #" + id;
            RenderPerformanceDiagnostics.Count(stage, subject);
        }

        private static bool PreservesChildClip(IDrawingElement element)
        {
            // Exact-type opt-in prevents an inherited promise from silently
            // authorizing a custom OnDraw that changes native transform/clip.
            return element is IDrawingChildClipState state && state.ChildClipStateOwner == element.GetType();
        }

        internal bool PrepareSnapshot(IDrawingContext context, DrawingElement target)
        {
            var parts = new List<IDrawingElement>(); var reusable = true;
            CollectPreparation(target, parts, ref reusable);
            return PrepareParts(context, parts.ToArray(), target, _attachmentVersion);
        }
        /// <summary>Paints a live subtree directly into the current context (visual brush content): no snapshot capture.</summary>
        internal void PaintInline(IDrawingContext context, DrawingElement target, RenderSurfaceInfo info)
        {
            var attachment = _attachmentVersion;
            if (!IsCurrent(attachment) || !IsLive(target, scene)) return;
            var local = new Rect(0, 0, target.LayoutRect.Width, target.LayoutRect.Height);
            var density = (context as IDrawingRasterScaleContext)?.RasterScale ?? new Point(info.ScaleX, info.ScaleY);
            var inlineInfo = new RenderSurfaceInfo(new Size(local.Width, local.Height),
                Math.Max(1, (int)Math.Ceiling(local.Width * density.X)), Math.Max(1, (int)Math.Ceiling(local.Height * density.Y)), density.X, density.Y, info.Generation);
            PaintSnapshotCore(context, target, local, inlineInfo, excludeRootTransform: true, attachment);
        }
        internal void PaintSnapshot(IDrawingContext context, DrawingElement target, Rect local, RenderSurfaceInfo info, bool excludeRootTransform = false, bool ownContentOnly = false, bool captureRegion = false)
        {
            var attachment = _attachmentVersion;
            if (!IsCurrent(attachment) || !IsLive(target, scene)) return;
            var density = (context as IDrawingRasterScaleContext)?.RasterScale ?? new Point(info.ScaleX, info.ScaleY);
            var snapshotInfo = new RenderSurfaceInfo(new Size(local.Width, local.Height),
                checked((int)Math.Ceiling(local.Width * density.X)), checked((int)Math.Ceiling(local.Height * density.Y)),
                density.X, density.Y, info.Generation);
            if (scene.GetRenderFeature<IDrawingSnapshotFeature>() is { } snapshot)
            {
                var image = snapshot.Capture(snapshotInfo, selected => PaintSnapshotCore(selected, target, local, snapshotInfo, excludeRootTransform, attachment, ownContentOnly, captureRegion));
                if (!IsCurrent(attachment) || !IsLive(target, scene)) return;
                (context as IImageDrawingContext ?? throw new NotSupportedException("Native publication cannot upload snapshot pixels."))
                    .DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight), new Rect(0, 0, local.Width, local.Height));
            }
            else PaintSnapshotCore(context, target, local, snapshotInfo, excludeRootTransform, attachment, ownContentOnly, captureRegion);
        }
        private IReadOnlyCollection<IDrawingElement>? _excluded;
        private Rect? _regionCull;
        internal void PaintRegion(IDrawingContext context, Rect region, RenderSurfaceInfo info, IReadOnlyCollection<IDrawingElement>? without)
        {
            var previous = (_excluded, _regionCull); (_excluded, _regionCull) = (without, region);
            try { PaintSnapshot(context, scene, region, info, excludeRootTransform: true, captureRegion: true); }
            finally { (_excluded, _regionCull) = previous; }
        }
        internal DrawingImage CaptureRegion(IDrawingSnapshotFeature backend, Rect region, RenderSurfaceInfo info) => Capture(backend, scene, region, info, false);
        internal DrawingImage CaptureElement(IDrawingSnapshotFeature backend, DrawingElement element, RenderSurfaceInfo info)
            => Capture(backend, element, new Rect(info.LogicalSize), info, true);
        private DrawingImage Capture(IDrawingSnapshotFeature backend, DrawingElement target, Rect region, RenderSurfaceInfo info, bool excludeRootTransform)
        {
            var attachment = _attachmentVersion;
            Exception? drawingError = null;
            scene.IsRendering = true;
            _paintingSession = true;
            try
            {
                var image = backend.Capture(info, context =>
                {
                    using var clip = context.Save();
                    context.ClipRectangle(new Rect(info.LogicalSize));
                    PaintSnapshotCore(context, target, region, info, excludeRootTransform, attachment, captureRegion: true);
                });
                if (!IsCurrent(attachment)) throw new InvalidOperationException("Scene changed attachment during capture.");
                if (image.PixelWidth != info.PixelWidth || image.PixelHeight != info.PixelHeight)
                    throw new InvalidOperationException("Snapshot backend returned unexpected dimensions.");
                return image;
            }
            catch (Exception error) { drawingError = error; throw; }
            finally
            {
                _paintingSession = false;
                scene.IsRendering = false;
                CompleteDeferredDetach(drawingError);
            }
        }
        private void PaintSnapshotCore(IDrawingContext context, DrawingElement target, Rect local, RenderSurfaceInfo snapshotInfo, bool excludeRootTransform, long attachment, bool ownContentOnly = false, bool captureRegion = false)
        {
            if (!IsCurrent(attachment) || !IsLive(target, scene)) return;
            using var text = scene.EnterTextContext(context);
            using var state = context.Save();
            context.ConcatTransform(DrawingTransform.Translation(-local.X, -local.Y));
            // A live region is already arranged. Only composition publication
            // prepares cold participants and may revoke an observing lease.
            if (!captureRegion && !SnapshotTextLayouts.IsActive)
            {
                var parts = new List<IDrawingElement>(); var reusable = true;
                CollectPreparation(target, parts, ref reusable);
                PrepareParts(context, parts.ToArray(), target, attachment);
                if (!IsCurrent(attachment) || !IsLive(target, scene)) return;
            }
            using var layouts = captureRegion || SnapshotTextLayouts.IsActive ? new SnapshotTextLayouts(context) : null;
            // A snapshot/VisualBrush copies ink, never native editor peers from the live surface.
            _snapshotPaintDepth++;
            try
            {
                if (ownContentOnly) PaintCore(context, scene, target, snapshotInfo, parentTransform: DrawingTransform.Identity, snapshotRoot: target, excludeRootTransform: excludeRootTransform, ownContentOnly: true);
                else Paint(context, scene, target, snapshotInfo, parentTransform: DrawingTransform.Identity, cull: _regionCull, snapshotRoot: target, excludeRootTransform: excludeRootTransform);
            }
            finally { _snapshotPaintDepth--; }
        }

        private static Rect SceneBounds(DrawingTransform transform, Rect bounds)
        {
            if (transform.M12 == 0 && transform.M21 == 0)
            {
                var x1 = transform.M11 * bounds.Left + transform.OffsetX; var x2 = transform.M11 * bounds.Right + transform.OffsetX;
                var y1 = transform.M22 * bounds.Top + transform.OffsetY; var y2 = transform.M22 * bounds.Bottom + transform.OffsetY;
                return new Rect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
            }
            var a = transform.TransformPoint(new Point(bounds.Left, bounds.Top));
            var b = transform.TransformPoint(new Point(bounds.Right, bounds.Top));
            var c = transform.TransformPoint(new Point(bounds.Left, bounds.Bottom));
            var d = transform.TransformPoint(new Point(bounds.Right, bounds.Bottom));
            var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
            var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
            var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
            var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
            return new Rect(left, top, right - left, bottom - top);
        }

        internal void InvalidatePreparationTree(IDrawingElement? changedOwner = null)
        {
            scene._preparationDirty = true;
            _preparationParts = Array.Empty<IDrawingElement>(); _preparationTreeVersion = -1;
            if (changedOwner is null) { _preparationBranches.Clear(); return; }
            if (ReferenceEquals(changedOwner, scene))
            {
                // Root collection changes preserve existing branches but release
                // removed roots immediately, even while the surface is hidden.
                foreach (var root in _preparationBranches.Keys.ToArray())
                    if (!scene.Children.Contains(root) || !ReferenceEquals(root.VisualParent, scene))
                        _preparationBranches.Remove(root);
                return;
            }
            var branch = changedOwner;
            while (branch.VisualParent is { } parent && !ReferenceEquals(parent, scene)) branch = parent;
            if (ReferenceEquals(branch.VisualParent, scene)) _preparationBranches.Remove(branch);
            else _preparationBranches.Clear(); // Unknown ancestry keeps the conservative path.
        }
        private void CollectScenePreparation(List<IDrawingElement> parts, ref bool reusable, long attachment)
        {
            if (scene.Children.Count > MaximumPreparationBranches)
            {
                _preparationBranches.Clear();
                CollectPreparation(scene, parts, ref reusable);
                return;
            }
            foreach (var root in DrawingElementCollection.SnapshotOf(scene.Children))
            {
                if (root.IsDisposed || !ReferenceEquals(root.VisualParent, scene)) continue;
                if (_preparationBranches.TryGetValue(root, out var cached)) { parts.AddRange(cached); continue; }
                using var timing = RenderPerformanceDiagnostics.Begin("Scene.Prepare.Branch", nameof(DrawingScene));
                var version = scene._visualTreeVersion;
                var branchParts = new List<IDrawingElement>();
                var branchReusable = true;
                CollectPreparation(root, branchParts, ref branchReusable);
                reusable &= branchReusable;
                parts.AddRange(branchParts);
                // Custom collections are always rediscovered. Callbacks may also
                // replace the tree/renderer while a branch is being discovered.
                if (branchReusable && version == scene._visualTreeVersion && IsCurrent(attachment))
                    _preparationBranches[root] = branchParts.ToArray();
            }
        }
        private bool PrepareRender(IDrawingContext context, long attachment)
        {
            var treeVersion = scene._visualTreeVersion;
            if (!scene._preparationDirty && _preparationTreeReusable && _preparationTreeVersion == treeVersion)
                return false;
            using var preparation = RenderPerformanceDiagnostics.Begin("Scene.Prepare.Resources", nameof(DrawingScene));
            if (!_preparationTreeReusable || _preparationTreeVersion != scene._visualTreeVersion)
            {
                using var timing = RenderPerformanceDiagnostics.Begin("Scene.Prepare.Tree", nameof(DrawingScene));
                var version = scene._visualTreeVersion;
                var parts = new List<IDrawingElement>();
                var reusable = true;
                CollectScenePreparation(parts, ref reusable, attachment);
                // Collection callbacks may detach the renderer during discovery.
                if (!IsCurrent(attachment)) return false;
                _preparationParts = parts.ToArray();
                _preparationTreeVersion = version;
                _preparationTreeReusable = reusable;
            }
            // Snapshot survives reentrant template/collection replacement. Check
            // current ancestry/visibility, including previously hidden participants.
            // Foreign collections cannot publish the framework revision and are
            // conservatively rediscovered on every preparation pass.
            var changed = PrepareParts(context, _preparationParts, scene, attachment);
            var treeChanged = treeVersion != scene._visualTreeVersion;
            if (!changed && !treeChanged && _preparationTreeReusable && IsCurrent(attachment))
                scene._preparationDirty = false;
            return changed || treeChanged;
        }
        private readonly BindableInheritedReadScope _preparationReads = new();
        private bool PrepareParts(IDrawingContext context, IDrawingElement[] snapshot, IDrawingElement root, long attachment)
        {
            // Resource preparation repeatedly reads inherited typography along the
            // same ancestry. Reuse contributions only within this synchronous pass;
            // writes and reparenting invalidate the shared read scope immediately.
            using var reads = BindableInheritedReadScope.Current is null ? _preparationReads.Enter() : null;
            var changed = false;
            var sceneRoot = ReferenceEquals(root, scene);
            // Preparation is synchronous and cannot present. Capture each changed
            // subtree after callbacks settle, preserving visual-only leaf damage.
            using var damage = scene.BeginDamageUpdate(root);
            foreach (var element in snapshot)
            {
                // Recheck ancestry/visibility after every third-party callback.
                if (!IsCurrent(attachment) || (sceneRoot ? !scene.IsVisible : !IsLive(root, scene))) break;
                if (element is DrawingTextBlock { IsPreparedClean: true }) continue;
                if (IsLive(element, root))
                    changed |= ((IDrawingRenderPreparation)element).PrepareRender(context);
            }
            return changed;
        }
        private static bool IsLive(IDrawingElement element, IDrawingElement root)
        {
            IDrawingElement? current = element;
            while (current is not null && !current.IsDisposed && current.IsVisible)
            {
                if (ReferenceEquals(current, root)) return true;
                current = current.VisualParent;
            }
            return false;
        }
        private static void CollectPreparation(IDrawingElement element, List<IDrawingElement> parts, ref bool reusable)
        {
            if (element.IsDisposed) return;
            if (element is IDrawingRenderPreparation) parts.Add(element);
            if (element is IDrawingContainer container)
            {
                if (container.Children is not DrawingElementCollection) reusable = false;
                foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
                    if (ReferenceEquals(child.VisualParent, element)) CollectPreparation(child, parts, ref reusable);
            }
        }
        private static IDisposable BeginEffects(IDrawingContext context, IDrawingEffectChain effects,
            DrawingScene scene, long budgetBytes, Rect? sourceBounds, EffectLayerKey key, IDrawingElement element)
        {
            // 无效果是绝大多数元素的常态：连 Stack 都不建。
            if (effects.Count == 0) return EmptyScope.Instance;
            var states = new Stack<IDrawingState>();
            try
            {
                var slot = 0;
                foreach (var effect in effects)
                {
                    var layerKey = key.HasElement ? new EffectLayerKey(key.Element!, key.Epoch, slot++) : default;
                    var handler = scene.EffectHandlers.Resolve(effect);
                    var state = handler is BuiltInDrawingEffectHandlers.ShaderHandler
                        ? BuiltInDrawingEffectHandlers.ShaderHandler.Begin((DrawingShaderEffect)effect, context,
                            budgetBytes, sourceBounds, new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height))
                        : handler.Push(effect, context, budgetBytes, sourceBounds, layerKey)
                        ?? throw new InvalidOperationException("Drawing effect handler returned no state.");
                    states.Push(state);
                    if (state is PendingShaderState) scene.RequestShaderFrame(element);
                }
                return new EffectScope(states);
            }
            catch
            {
                try { new EffectScope(states).Dispose(); } catch { /* Preserve the setup failure. */ }
                throw;
            }
        }
        private sealed class EffectScope(Stack<IDrawingState> states) : IDisposable
        {
            public void Dispose()
            {
                List<Exception>? errors = null;
                while (states.Count > 0)
                {
                    try { states.Pop().Dispose(); }
                    catch (Exception error) { (errors ??= new()).Add(error); }
                }
                if (errors is not null) throw new AggregateException("Failed to restore drawing effects.", errors);
            }
        }
        private sealed class EmptyScope : IDisposable
        {
            public static readonly EmptyScope Instance = new();
            public void Dispose() { }
        }
    }
}


public sealed partial class DrawingScene
{
    private bool _projectionFallbackReported;
    /// <summary>Pushes an element's 3D projection layer. A backend without the capability draws the subtree flat
    /// (reported once through the render diagnostics sink).</summary>
    internal IDrawingState? PushProjection(IDrawingContext context, IDrawingElement element, DrawingProjectiveTransform projection, DrawingElement? snapshotRoot)
    {
        if (context is not IProjectiveDrawingContext projective)
        {
            if (!_projectionFallbackReported && RenderPerformanceDiagnostics.Sink is not null)
            {
                _projectionFallbackReported = true;
                using var _ = RenderPerformanceDiagnostics.Begin("Scene.Projection.Unsupported", context.GetType().Name);
            }
            return null;
        }
        Rect? source = DrawingEffectBounds.TryCalculateSource(element, EffectHandlers, out var bounds) && !bounds.IsEmpty ? bounds : null;
        var key = snapshotRoot is null && element is IDrawingRenderRevision revision ? new EffectLayerKey(element, revision.EffectEpoch, -1) : default;
        return projective.PushProjection(projection, source, LayerBudgetBytes, key);
    }
}
