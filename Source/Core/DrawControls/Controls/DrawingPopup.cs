using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed drawing popup content. Scene-local by default; Native requests an independent platform surface.</summary>
public partial class DrawingPopup : DrawingContentControl, IDrawingPopupPresentation, IDrawingPopupPresentationMode, IDrawingPopupInputPolicy, IDrawingPopupCloseTransition, IDrawingPopupPlacementObserver, IDrawingNativePopupPlacementObserver, IDrawingNativePopupPadding, IDrawingNativePopupTransparency
{
    internal virtual bool IsDrawingInputPane => false;

    public static readonly BindableProperty<DrawingPopup, bool> IsEnableTransparentProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(IsEnableTransparent), true,
            propertyChanged: static (popup, _, _) => { if (popup.MountedHost is not null && popup._presentedMode == DrawingPopupPresentationMode.Native) popup.CloseImmediately(); });
    /// <summary>Use native per-pixel transparency; true by default. Background still belongs to the template.
    /// Changing this while a native popup is mounted closes it; reopening uses the new presenter configuration.</summary>
    public bool IsEnableTransparent { get => GetValue(IsEnableTransparentProperty); set => SetValue(IsEnableTransparentProperty,value); }
    public static readonly BindableProperty<DrawingPopup, Thickness> NativeSurfacePaddingProperty =
        BindableProperty<DrawingPopup, Thickness>.Create(nameof(NativeSurfacePadding), default,
            validateValue: static (_, v) => DrawingRangeBase.Finite(v.Left) && DrawingRangeBase.Finite(v.Top) && DrawingRangeBase.Finite(v.Right) && DrawingRangeBase.Finite(v.Bottom) && v.Left >= 0 && v.Top >= 0 && v.Right >= 0 && v.Bottom >= 0,
            options: BindablePropertyOptions.AffectsArrange);
    public Thickness NativeSurfacePadding { get => GetValue(NativeSurfacePaddingProperty); set => SetValue(NativeSurfacePaddingProperty,value); }
    private static readonly BindablePropertyKey<DrawingPopup, PopupPlacementResult?> NativePlacementResultKey =
        BindableProperty<DrawingPopup, PopupPlacementResult?>.CreateReadOnly(nameof(NativePlacementResult), null);
    public static readonly BindableProperty<DrawingPopup, PopupPlacementResult?> NativePlacementResultProperty = NativePlacementResultKey.BindableProperty;
    public PopupPlacementResult? NativePlacementResult => GetValue(NativePlacementResultProperty);
    void IDrawingNativePopupPlacementObserver.OnNativePopupPlaced(PopupPlacementResult result)
    {
        if (MountedHost is null || _presentedMode != DrawingPopupPresentationMode.Native || NativePlacementResult == result ||
            !(result.ContentBounds.Width>0 && result.ContentBounds.Height>0)) return;
        using var timing = RenderPerformanceDiagnostics.Sink is not null ? RenderPerformanceDiagnostics.Begin("Popup.PlacementFeedback",$"{result.Placement}; anchor={result.AnchorBounds}; content={result.ContentBounds}") : default;
        var previous = NativePlacementResult?.ContentBounds ?? default;
        SetValue(NativePlacementResultKey,result);
        if (MountedHost is null) return;
        OnNativePlacementResolved(result);
        ((IDrawingPopupPlacementObserver)this).OnPopupPlaced(previous,result.ContentBounds);
    }
    protected virtual void OnNativePlacementResolved(PopupPlacementResult result) { }
    public static readonly BindableProperty<DrawingElement, DrawingPopupPresentationMode> PresentationModeProperty = PopupPresentationModeProperty;
    /// <summary>Choose before opening. Changing presentation closes the current session without silently changing backends.</summary>
    public virtual DrawingPopupPresentationMode PresentationMode
    { get => PopupPresentationMode; set => PopupPresentationMode = value; }
    private DrawingPopupPresentationMode _presentedMode;
    protected override void OnPopupPresentationModeChanged()
    { base.OnPopupPresentationModeChanged(); if (MountedHost is not null && PresentationMode != _presentedMode) CloseImmediately(); }
    public virtual bool TakesFocusOnOpen => TakesFocusFromNativeControl;
    public virtual bool DismissOnTab => true;
    public static readonly BindableProperty<DrawingPopup, bool> IsOpenProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(IsOpen), false,
            coerceValue: static (p, open) => open && !p.IsOpen && p.Opening is { } opening && p.CancelOpening(opening) ? false : open,
            propertyChanged: static (p, _, _) => p.Synchronize(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingPopup, IDrawingElement?> PlacementTargetProperty =
        BindableProperty<DrawingPopup, IDrawingElement?>.Create(nameof(PlacementTarget), null,
            propertyChanged: static (p, old, target) => p.ChangeTarget(old, target), options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingPopup, double> MaxPopupHeightProperty =
        BindableProperty<DrawingPopup, double>.Create(nameof(MaxPopupHeight), 240d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsMeasure);
    private IDisposable? _pendingReopen;
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set
        {
            if (!value) { Close(); return; }
            // Closing runs inside the false assignment. A recursive write to the same
            // property is ignored, so keep the popup mounted until that setter returns.
            if (_closing is { IsAccepting: true } closing && IsPropertySetting(IsOpenProperty))
            {
                _pendingReopen ??= closing.GetDeferral();
                return;
            }
            SetValue(IsOpenProperty, true);
            if (MountedHost is null) Synchronize();
        }
    }
    public IDrawingElement? PlacementTarget { get => GetValue(PlacementTargetProperty); set => SetValue(PlacementTargetProperty, value); }
    public double MaxPopupHeight { get => GetValue(MaxPopupHeightProperty); set => SetValue(MaxPopupHeightProperty, value); }
    public static readonly BindableProperty<DrawingPopup, bool> IsLightDismissEnabledProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(IsLightDismissEnabled), true);
    public bool IsLightDismissEnabled { get => GetValue(IsLightDismissEnabledProperty); set => SetValue(IsLightDismissEnabledProperty, value); }
    public static readonly BindableProperty<DrawingPopup, PopupPlacement> PlacementProperty =
        BindableProperty<DrawingPopup, PopupPlacement>.Create(nameof(Placement), PopupPlacement.Bottom,
            validateValue: static (_, value) => value >= PopupPlacement.Bottom && value <= PopupPlacement.Pointer,
            options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingPopup, double> HorizontalOffsetProperty =
        BindableProperty<DrawingPopup, double>.Create(nameof(HorizontalOffset), 0d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value), options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingPopup, double> VerticalOffsetProperty =
        BindableProperty<DrawingPopup, double>.Create(nameof(VerticalOffset), 0d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value), options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingPopup, bool> MatchTargetWidthProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(MatchTargetWidth), true, options: BindablePropertyOptions.AffectsMeasure);
    public PopupPlacement Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }
    public double HorizontalOffset { get => GetValue(HorizontalOffsetProperty); set => SetValue(HorizontalOffsetProperty, value); }
    public double VerticalOffset { get => GetValue(VerticalOffsetProperty); set => SetValue(VerticalOffsetProperty, value); }
    public bool MatchTargetWidth { get => GetValue(MatchTargetWidthProperty); set => SetValue(MatchTargetWidthProperty, value); }
    /// <summary>Anchor rectangle in the placement target's coordinates; null uses the whole target.</summary>
    public static readonly BindableProperty<DrawingPopup, Rect?> PlacementRectProperty =
        BindableProperty<DrawingPopup, Rect?>.Create(nameof(PlacementRect), null, options: BindablePropertyOptions.AffectsArrange);
    /// <summary>Direction the popup extends from the anchor edge chosen by Placement (None keeps the Placement default).</summary>
    /// <summary>Standard Popup.PlacementAnchor: the target edge or corner the popup attaches to; null derives it from Placement.
    /// (Mxui's <see cref="PlacementAnchor"/> is the separate target-local point.)</summary>
    public static readonly BindableProperty<DrawingPopup, PopupAnchor?> PlacementAnchorEdgeProperty =
        BindableProperty<DrawingPopup, PopupAnchor?>.Create(nameof(PlacementAnchorEdge), null, options: BindablePropertyOptions.AffectsArrange);
    public PopupAnchor? PlacementAnchorEdge { get => GetValue(PlacementAnchorEdgeProperty); set => SetValue(PlacementAnchorEdgeProperty, value); }
    public static readonly BindableProperty<DrawingPopup, PopupGravity> PlacementGravityProperty =
        BindableProperty<DrawingPopup, PopupGravity>.Create(nameof(PlacementGravity), PopupGravity.None,
            validateValue: static (_, value) => value is >= PopupGravity.None and <= PopupGravity.BottomRight, options: BindablePropertyOptions.AffectsArrange);
    /// <summary>Flip, slide and resize rules when the popup would leave the viewport (default All).</summary>
    public static readonly BindableProperty<DrawingPopup, PopupPositionerConstraintAdjustment> PlacementConstraintAdjustmentProperty =
        BindableProperty<DrawingPopup, PopupPositionerConstraintAdjustment>.Create(nameof(PlacementConstraintAdjustment), PopupPositionerConstraintAdjustment.All,
            validateValue: static (_, value) => (value & ~PopupPositionerConstraintAdjustment.All) == 0, options: BindablePropertyOptions.AffectsArrange);
    /// <summary>Adjusts anchor, gravity, constraints and offset just before positioning.</summary>
    public static readonly BindableProperty<DrawingPopup, CustomPopupPlacementCallback?> CustomPopupPlacementCallbackProperty =
        BindableProperty<DrawingPopup, CustomPopupPlacementCallback?>.Create(nameof(CustomPopupPlacementCallback), null, options: BindablePropertyOptions.AffectsArrange);
    public Rect? PlacementRect { get => GetValue(PlacementRectProperty); set => SetValue(PlacementRectProperty, value); }
    public PopupGravity PlacementGravity { get => GetValue(PlacementGravityProperty); set => SetValue(PlacementGravityProperty, value); }
    public PopupPositionerConstraintAdjustment PlacementConstraintAdjustment { get => GetValue(PlacementConstraintAdjustmentProperty); set => SetValue(PlacementConstraintAdjustmentProperty, value); }
    public CustomPopupPlacementCallback? CustomPopupPlacementCallback { get => GetValue(CustomPopupPlacementCallbackProperty); set => SetValue(CustomPopupPlacementCallbackProperty, value); }
    /// <summary>True when gravity, constraint or callback settings need the anchor/gravity positioner.</summary>
    internal bool UsesPositioner => PlacementGravity != PopupGravity.None || PlacementAnchorEdge is not null || PlacementConstraintAdjustment != PopupPositionerConstraintAdjustment.All || CustomPopupPlacementCallback is not null;
    public event EventHandler? Opened;
    public event EventHandler? Closed;
    public event EventHandler<DrawingPopupPlacementEventArgs>? PlacementChanged;
    void IDrawingPopupPlacementObserver.OnPopupPlaced(Rect previousBounds, Rect bounds)
    { if (!previousBounds.Equals(bounds)) PlacementChanged?.Invoke(this, new(previousBounds, bounds)); }
    public event EventHandler<DrawingPopupClosingEventArgs>? Closing;
    internal bool IsDismissingFromEscape { get; private set; }
    private DrawingPopupClosingEventArgs? _closing;
    private bool _forceClose;
    internal bool ExitCompleted { get; private set; }
    public bool IsClosing => _closing is not null;
    public override bool IsInputEnabled => !IsClosing && base.IsInputEnabled;
    internal IDrawingPopupHost? MountedHost
    {
        get => _mountedHost;
        private set => _mountedHost = value;
    }
    private IDrawingPopupHost? _mountedHost;
    /// <summary>Present inside the scene's popup layer even where native popup windows are the policy.</summary>
    public static readonly BindableProperty<DrawingPopup, bool> ShouldUseOverlayLayerProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(ShouldUseOverlayLayer), false);
    private static readonly BindablePropertyKey<DrawingPopup, bool> IsUsingOverlayLayerKey =
        BindableProperty<DrawingPopup, bool>.CreateReadOnly(nameof(IsUsingOverlayLayer), false);
    /// <summary>True while the popup is open in the scene's popup layer (false when closed or in a native window).</summary>
    public static readonly BindableProperty<DrawingPopup, bool> IsUsingOverlayLayerProperty = IsUsingOverlayLayerKey.BindableProperty;
    /// <summary>A pointer press that light-dismisses the popup also reaches the element under it.</summary>
    public static readonly BindableProperty<DrawingPopup, bool> OverlayDismissEventPassThroughProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(OverlayDismissEventPassThrough), false);
    /// <summary>Input inside this element neither dismisses the popup nor is blocked by it.</summary>
    public static readonly BindableProperty<DrawingPopup, IDrawingElement?> OverlayInputPassThroughElementProperty =
        BindableProperty<DrawingPopup, IDrawingElement?>.Create(nameof(OverlayInputPassThroughElement), null);
    /// <summary>Keeps the popup above other popups in the scene's popup layer.</summary>
    public static readonly BindableProperty<DrawingPopup, bool> TopmostProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(Topmost), false);
    /// <summary>Opening moves keyboard focus into the popup (default true); controls that keep focus in their editor override this.</summary>
    public static readonly BindableProperty<DrawingPopup, bool> TakesFocusFromNativeControlProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(TakesFocusFromNativeControl), true);
    /// <summary>Place an open scene popup at the bottom of the visible viewport. Set on its trigger or on the popup itself.</summary>
    public static readonly BindableProperty<DrawingElement, bool> DockToViewportBottomProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("DockToViewportBottom", false,
            options: BindablePropertyOptions.AffectsArrange);
    public static bool GetDockToViewportBottom(DrawingElement element) => element.GetValue(DockToViewportBottomProperty);
    public static void SetDockToViewportBottom(DrawingElement element, bool value) => element.SetValue(DockToViewportBottomProperty, value);

    /// <summary>The popup takes its placement target's scale (standard InheritsTransform): it is measured in the target's
    /// unscaled units, placed at its scaled visual size and drawn with that scale. Rotation and skew are not inherited.
    /// Implies the scene's popup layer, since a native popup window cannot be scaled.</summary>
    public static readonly BindableProperty<DrawingPopup, bool> InheritsTransformProperty =
        BindableProperty<DrawingPopup, bool>.Create(nameof(InheritsTransform), false,
            propertyChanged: static (popup, _, value) => { if (!value) popup.SetHostTransform(DrawingTransform.Identity); },
            options: BindablePropertyOptions.AffectsArrange);
    public bool InheritsTransform { get => GetValue(InheritsTransformProperty); set => SetValue(InheritsTransformProperty, value); }
    public bool ShouldUseOverlayLayer { get => GetValue(ShouldUseOverlayLayerProperty); set => SetValue(ShouldUseOverlayLayerProperty, value); }
    public bool IsUsingOverlayLayer => GetValue(IsUsingOverlayLayerProperty);
    public bool OverlayDismissEventPassThrough { get => GetValue(OverlayDismissEventPassThroughProperty); set => SetValue(OverlayDismissEventPassThroughProperty, value); }
    public IDrawingElement? OverlayInputPassThroughElement { get => GetValue(OverlayInputPassThroughElementProperty); set => SetValue(OverlayInputPassThroughElementProperty, value); }
    public bool Topmost { get => GetValue(TopmostProperty); set => SetValue(TopmostProperty, value); }
    public bool TakesFocusFromNativeControl { get => GetValue(TakesFocusFromNativeControlProperty); set => SetValue(TakesFocusFromNativeControlProperty, value); }
    internal IDrawingElement? PreviousFocus { get; private set; }
    private WeakReference<ITextInputTarget>? _previousNativeFocus;
    private WeakReference<IWindow>? _previousNativeWindow;
    private Func<bool>? _previousFactoryFocus;
    private bool _synchronizing;
    private bool _pendingClose;
    private bool _hasPlacementMeasure;
    protected virtual bool CanPresent => true;
    protected void RefreshPopupPresentation() => Synchronize();
    private Size _placementConstraint, _placementDesiredSize;
    private uint _placementMeasureRevision;
    /// <summary>Optional target-local placement anchor. Derived popups own their placement policy.</summary>
    /// <summary>Target-local point the popup is placed at: the pointer position captured at opening for the standard Pointer placement.</summary>
    public virtual Point? PlacementAnchor => Placement == PopupPlacement.Pointer ? _pointerAnchor : null;
    private Point? _pointerAnchor;
    /// <summary>Whether a hit is inside this popup's interaction domain. Override for multi-popup sessions.</summary>
    public virtual bool ContainsInputTarget(IDrawingElement? hit)
    {
        for (var node = hit; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, this)) return true;
        return false;
    }
    /// <summary>Called on an outside light-dismiss press, which the scene consumes.</summary>
    public virtual void DismissFromPointer() => Close();
    public static readonly RoutedCommand DismissPopupCommand = new("DismissPopup", typeof(DrawingPopup));

    static DrawingPopup()
    {
        InputDefaults.Register(typeof(DrawingPopup), static () => new[]
        {
            new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = DismissPopupCommand, AllowRepeat = true }
        });
        CommandManager.RegisterClassCommandBinding(typeof(DrawingPopup), new CommandBinding(DismissPopupCommand,
            static (_, e) =>
            {
                var popup = (DrawingPopup)e.Source;
                // The host decides which popup gets a dismissal request. A bubbling
                // key from a child must not independently dismiss its ancestors.
                if (e.Key is not null && !ReferenceEquals(popup._dismissalInput, e.Key))
                { e.Handled = false; return; }
                if (e.Key?.IsRepeat != true)
                {
                    var previous = popup.IsDismissingFromEscape;
                    popup.IsDismissingFromEscape = true;
                    try { popup.Close(); }
                    finally { popup.IsDismissingFromEscape = previous; }
                }
                e.Handled = true;
            }));
    }

    private KeyEventArgs? _dismissalInput;
    internal bool TryDismissBinding(KeyEventArgs args)
    {
        var previous = _dismissalInput;
        _dismissalInput = args;
        try { return TryInvokeInputBinding(args, true, this); }
        finally { _dismissalInput = previous; }
    }

    /// <summary>Handle dismissal keys. Tab closes but remains unhandled for normal focus navigation.</summary>
    public virtual bool DismissFromKey(KeyEventArgs args)
    {
        if (args.Handled || args.IsComposing) return false;
        if (TryDismissBinding(args)) { args.Handled = true; return true; }
        if (args.Key == Key.Tab) Close();
        return false;
    }
    private bool _placementFitsOverlayContent;
    public Size MeasureForPlacement(double width, double height) => MeasureForPlacement(width, height, fitOverlayContent: false);

    private protected Size MeasureForPlacement(double width, double height, bool fitOverlayContent)
    {
        var constraint = new Size(width, height);
        // Placement first measures against the scene budget, then against the
        // clamped viewport. Keep the first result: alternating these constraints
        // on every hit test defeats the normal single-constraint measure cache.
        // Revision also detects content changes already measured by UpdateLayout.
        if (!_hasPlacementMeasure || !IsMeasureValid ||
            _placementMeasureRevision != MeasureRevision || !_placementConstraint.Equals(constraint) ||
            _placementFitsOverlayContent != fitOverlayContent)
        {
            if (fitOverlayContent) MeasureOverlayContent(width, height);
            else Measure(width, height);
            _placementFitsOverlayContent = fitOverlayContent;
            _placementConstraint = constraint;
            _placementDesiredSize = DesiredSize;
            _placementMeasureRevision = MeasureRevision;
            _hasPlacementMeasure = true;
        }
        return _placementDesiredSize;
    }
    private void ChangeTarget(IDrawingElement? old, IDrawingElement? target)
    {
        if (old is not null) { old.AncestryChanged -= TargetChanged; old.Disposed -= TargetDisposed; }
        if (target is not null) { target.AncestryChanged += TargetChanged; target.Disposed += TargetDisposed; }
        if (old is IDrawingRootAware oldRoot) oldRoot.VisualRootChanged -= TargetRootChanged;
        if (target is IDrawingRootAware newRoot) newRoot.VisualRootChanged += TargetRootChanged;
        Synchronize();
    }
    private Action? _synchronizeAfterStyles;
    private void TargetChanged(object? sender, EventArgs e) => SynchronizeTarget();
    private void TargetRootChanged(object? sender, DrawingRootChangedEventArgs e) => SynchronizeTarget();
    private void SynchronizeTarget()
    {
        if (DrawingStyleUpdateBatch.IsActive && MountedHost is null && IsOpen &&
            PlacementTarget is { } target && DrawingTree.GetVisualRoot(target) is IDrawingPopupHost &&
            DrawingStyleUpdateBatch.DeferUntilSettled(this, _synchronizeAfterStyles ??= Synchronize)) return;

        Synchronize();
    }
    private void TargetDisposed(object? sender, EventArgs e) => CloseImmediately();
    private IDrawingElement? _ownerTarget;
    // Like WPF's Popup, a flyout opened through IsOpen appears at the element that owns it. ShowAt supplies its own target.
    private bool TargetOwner()
    {
        if (!IsOpen || PlacementTarget is not null || this is not IDrawingFlyout || LogicalParent is not { } owner ||
            GetBindingInfo(PlacementTargetProperty) is not null) return false;
        PlacementTarget = _ownerTarget = owner;
        return true;
    }
    public override void OnLogicalParentChanged(DrawingParentChangedEventArgs e)
    {
        base.OnLogicalParentChanged(e);
        if (IsDisposed) return;
        if (_ownerTarget is { } previous && !ReferenceEquals(LogicalParent, previous))
        {
            _ownerTarget = null;
            if (ReferenceEquals(PlacementTarget, previous)) ClearValue(PlacementTargetProperty);
        }
        if (IsOpen && MountedHost is null) Synchronize();
    }
    private void Synchronize()
    {
        if (_synchronizing || IsDisposed) return;
        if (TargetOwner()) return;
        _synchronizing = true;
        try
        {
            var scene = PlacementTarget is { } placement ? DrawingTree.GetVisualRoot(placement) as IDrawingPopupHost : null;
            if (MountedHost is not null && !ReferenceEquals(scene, MountedHost))
            {
                // Losing the target's live root closes the request as well as
                // the visual. Reattaching a retained page must not reopen it.
                if (scene is null) { SetValue(IsOpenProperty, false); _pendingClose = IsOpen; }
                Unmount(false);
                scene = PlacementTarget is { } current ? DrawingTree.GetVisualRoot(current) as IDrawingPopupHost : null;
            }
            if (!CanPresent) { if (MountedHost is not null) Unmount(false); return; }
            if (MountedHost is not null && !IsOpen) BeginClose();
            if (IsOpen && IsClosing)
            {
                CancelClose();
                Opened?.Invoke(this, EventArgs.Empty);
            }
            if (!IsOpen || MountedHost is not null) return;
            if (scene is null || scene.IsDisposed || PlacementTarget is not { IsInputEnabled: true, IsVisible: true }) return;
            using var opening = RenderPerformanceDiagnostics.Begin("Popup.Open", GetType().Name);
            PreviousFocus = (scene as IDrawingScene)?.FocusedElement;
            _pointerAnchor = Placement == PopupPlacement.Pointer && scene is DrawingScene { LastPointerPosition: { } pointer } pointerScene
                ? DrawingVisualGeometry.ToLocal(pointerScene, PlacementTarget, pointer) : null;
            _previousFactoryFocus = scene is DrawingScene factoryScene && factoryScene.TryGetNativeFocus(out var factoryHost, out _)
                ? factoryHost.CaptureNativeFocusRestore() : null;
            _previousNativeFocus = null; _previousNativeWindow = null;
            if (this is IDrawingViewportPopupPresentation { IsModal: true } && scene is DrawingScene { Window: { } window } &&
                WindowTextInputFocus.For(window).Target is { } nativeFocus)
            { _previousNativeFocus = new(nativeFocus); _previousNativeWindow = new(window); }
            _presentedMode = scene is DrawingScene drawingScene ? drawingScene.ResolvePopupPresentationMode(this) : PresentationMode;
            MountedHost = scene;
            try { scene.MountPopup(this); }
            catch (Exception error)
            {
                MountedHost = null; PreviousFocus = null; _previousNativeFocus = null; _previousNativeWindow = null; _previousFactoryFocus = null; SetValue(IsOpenProperty, false); _pendingClose = IsOpen;
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(() => scene.UnmountPopup(this)); cleanup.ThrowIfAny(); throw;
            }
            // Published after the mount settles, never for a partly attached popup.
            SetValue(IsUsingOverlayLayerKey, _presentedMode == DrawingPopupPresentationMode.Scene);
            RegisterOpened();
            // Specialized pickers, menus and overlays already choose their initial focus.
            if ((GetType() == typeof(DrawingPopup) || GetType() == typeof(DrawingFlyout)) &&
                _presentedMode == DrawingPopupPresentationMode.Scene && TakesFocusOnOpen &&
                scene is DrawingScene owner) owner.FocusPopupContent(this);
            if (IsOpen && !IsDisposed) Opened?.Invoke(this, EventArgs.Empty);
        }
        finally { _synchronizing = false; }
        if (!IsOpen && MountedHost is not null) BeginClose();
    }
    public void ValidatePlacement()
    {
        if (MountedHost is not null && (PlacementTarget is not { IsDisposed: false, IsInputEnabled: true, IsVisible: true } ||
            !ReferenceEquals(DrawingTree.GetVisualRoot(PlacementTarget), MountedHost))) CloseImmediately();
        if (MountedHost is not null)
            for (var element = PlacementTarget?.VisualParent; element is not null && !ReferenceEquals(element, MountedHost); element = element.VisualParent)
                if (!element.IsVisible || element.IsDisposed ||
                    !(element is DrawingElement drawing ? drawing.IsInputEnabledForChildren : element.IsInputEnabled))
                { CloseImmediately(); break; }
    }
    public void Close(bool restoreFocus = true)
    {
        if (IsDisposed) { Unmount(false); return; }
        var previous = _suppressFocusRestore;
        _suppressFocusRestore |= !restoreFocus;
        try { SetValue(IsOpenProperty, false); _pendingClose = IsOpen && IsPropertySetting(IsOpenProperty); if (_pendingClose) _pendingSuppressFocusRestore |= _suppressFocusRestore; BeginClose(); }
        finally { _suppressFocusRestore = previous; }
    }
    private void Unmount(bool restoreFocus)
    {
        CancelClose();
        if (MountedHost is not { } scene) return;
        MountedHost = null;
        UnregisterOpened();
        var focus = PreviousFocus; PreviousFocus = null;
        _previousNativeFocus = null; _previousNativeWindow = null;
        _previousFactoryFocus = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => scene.UnmountPopup(this));
        cleanup.Run(() => SetValue(NativePlacementResultKey,null));
        cleanup.Run(() => SetValue(IsUsingOverlayLayerKey, false));
        if (restoreFocus && focus is { IsDisposed: false } && ReferenceEquals(DrawingTree.GetVisualRoot(focus), scene)) focus.Focus();
        cleanup.Run(() => Closed?.Invoke(this, EventArgs.Empty)); cleanup.ThrowIfAny();
    }
    public void CloseImmediately(bool restoreFocus = false)
    {
        var previous = _forceClose; _forceClose = true;
        try { Close(restoreFocus); }
        finally { _forceClose = previous; }
    }
    private void CancelClose()
    {
        ExitCompleted = false;
        var closing = _closing; _closing = null; closing?.Cancel();
        if (closing is not null) { InvalidateVisual(); NotifyDescendantInputStateChanged(); }
    }
    private bool _suppressFocusRestore;
    private bool _pendingSuppressFocusRestore;
    internal virtual bool OwnsFocus(IDrawingElement? focus) => DrawingInputOwnership.IsWithinPopup(focus, this);
    private void BeginClose()
    {
        var scene = MountedHost as IDrawingScene;
        var focus = PreviousFocus;
        var savedNativeFocus = _previousNativeFocus;
        var nativeWindow = _previousNativeWindow;
        var factoryFocus = _previousFactoryFocus;
        var nativeFocusBeforeClose = View.CurrentlyFocusedView;
        var focusIntentBeforeClose = View.FocusRequestVersion;
        var popupScene = DrawingTree.GetVisualRoot(this) as IDrawingScene;
        var restore = !_suppressFocusRestore &&
            ((scene?.FocusedElement is { } current && OwnsFocus(current)) ||
             (scene is DrawingScene nativeOwner && nativeOwner.HasFactoryFocusWithin(this)) ||
             (popupScene is not null && !ReferenceEquals(popupScene, scene) && popupScene.IsFocused &&
              popupScene.FocusedElement is { } nativeFocus && OwnsFocus(nativeFocus)));
        try { BeginCloseCore(); }
        finally
        {
            if (!IsOpen)
            {
                _previousFactoryFocus = null;
                if (scene is DrawingScene closingScene) closingScene.SyncNativeHosts();
            }
            // Restore at logical close, not after the exit animation. A Closed handler
            // may already have opened/focused another overlay; do not steal that focus.
            if (restore && !IsOpen && scene is { IsDisposed: false } &&
                (View.CurrentlyFocusedView is null || ReferenceEquals(View.CurrentlyFocusedView, nativeFocusBeforeClose) ||
                 factoryFocus is not null && View.FocusRequestVersion == focusIntentBeforeClose) &&
                (scene.FocusedElement is null || ReferenceEquals(scene.FocusedElement, focus) || OwnsFocus(scene.FocusedElement) ||
                 !ReferenceEquals(DrawingTree.GetVisualRoot(scene.FocusedElement), scene)) &&
                (factoryFocus is not null || savedNativeFocus is not null || focus is { IsDisposed: false } && ReferenceEquals(DrawingTree.GetVisualRoot(focus), scene)))
            {
                if (factoryFocus is not null)
                {
                    if (scene is DrawingScene factoryScene && !factoryScene.TryGetNativeFocus(out _, out _))
                        factoryFocus();
                }
                else if (savedNativeFocus is not null)
                {
                    if (savedNativeFocus.TryGetTarget(out var target) && nativeWindow?.TryGetTarget(out var window) == true &&
                        scene is DrawingScene drawingScene && ReferenceEquals(drawingScene.Window, window))
                        WindowTextInputFocus.For(window).TryRestore(target);
                }
                else focus!.Focus();
            }
        }
    }
    private void BeginCloseCore()
    {
        if (MountedHost is null) return;
        if (_forceClose || IsDisposed || MountedHost.IsDisposed || !IsVisible)
        { Unmount(false); return; }
        // Closing from Opened can occur while IsOpen's initial setter is still
        // active. OnBindablePropertySetCompleted applies the queued false value.
        if (IsOpen) return;
        if (IsClosing) return;
        if (Closing is null) { Unmount(false); return; }
        DrawingPopupClosingEventArgs? args = null;
        void Complete()
        {
            if (ReferenceEquals(_closing, args) && !IsOpen) Unmount(false);
        }
        args = new(() =>
        {
            if (RenderSurfaceController.IsDrawingOnCurrentThread && DispatcherProcessing.TryDeferClose(Complete))
            {
                // Theme timelines release their values at completion. Keep the
                // popup and mask transparent until unmount or a new opening.
                ExitCompleted = true;
                InvalidateVisual();
            }
            else Complete();
        });
        _closing = args;
        try { Closing.Invoke(this, args); args.Seal(); }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(() => Unmount(false)); cleanup.ThrowIfAny(); throw;
        }
        InvalidateVisual();
        // IsInputEnabled is now false for the whole popup subtree (it has no IsEnabled change of its own):
        // controls inside publish :disabled and their template parts re-match, as for a disabled ancestor.
        if (ReferenceEquals(_closing, args)) NotifyDescendantInputStateChanged();
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property == IsOpenProperty && _pendingReopen is { } lease)
        {
            _pendingReopen = null;
            try
            {
                if (IsClosing && !_pendingClose && !IsDisposed) SetValue(IsOpenProperty, true);
            }
            finally { lease.Dispose(); }
        }
        if (property == IsOpenProperty && _pendingClose)
        {
            _pendingClose = false;
            var previous = _suppressFocusRestore; _suppressFocusRestore |= _pendingSuppressFocusRestore; _pendingSuppressFocusRestore = false;
            try { SetValue(IsOpenProperty, false); }
            finally { _suppressFocusRestore = previous; }
        }
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => Unmount(false));
        if (PlacementTarget is { } target)
        {
            cleanup.Run(() => target.AncestryChanged -= TargetChanged);
            cleanup.Run(() => target.Disposed -= TargetDisposed);
        }
        if (PlacementTarget is IDrawingRootAware root) cleanup.Run(() => root.VisualRootChanged -= TargetRootChanged);
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
