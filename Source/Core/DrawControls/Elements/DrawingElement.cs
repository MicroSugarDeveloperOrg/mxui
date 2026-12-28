using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free base for logical drawing controls. Construction needs no application/provider.</summary>
public abstract partial class DrawingElement : BindableObject, IDrawingElement, IDrawingVisualState, IDrawingOpacityState, IDrawingEffectState, IDrawingGeometryClip, IDrawingLogicalContainer, IDrawingRootAware, IDrawingChildClipState, IDrawingRenderRevision, IDrawingInkBounds, IDrawingTabStop
{
    internal DrawingTree.Links? TreeLinks;
    /// <summary>Unknown/custom painters conservatively retain native child clips.</summary>
    public virtual Type? ChildClipStateOwner => null;

    internal event Action<BindableProperty>? BindablePropertySetCompleted;
    internal event Action<BindableProperty>? BindableContributorsChanged;

    protected override void OnBindablePropertyContributorsChanged(BindableProperty property)
    {
        base.OnBindablePropertyContributorsChanged(property);
        if (_hasConstraintLengths && (ConstraintProperty(property) is not null || property.PropertyType == typeof(DrawingLength?))) InvalidateMeasure();
        _transitions?.ContributorsChanged(property);
        BindableContributorsChanged?.Invoke(property);
        if (!IsPropertySetting(property)) BackgroundPresentationSetCompleted(property);
    }

    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        BindablePropertySetCompleted?.Invoke(property);
        BackgroundPresentationSetCompleted(property);
        _transitions?.SetCompleted(property);
    }
    public static readonly BindableProperty<DrawingElement, bool> FocusableProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(Focusable), defaultValue: false,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, bool> IsTabStopProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(IsTabStop), true);
    /// <summary>Sequential Tab navigation only; does not suppress other focus requests.</summary>
    public bool IsTabStop { get => GetValue(IsTabStopProperty); set => SetValue(IsTabStopProperty, value); }
    public static readonly BindableProperty<DrawingElement, int> TabIndexProperty =
        BindableProperty<DrawingElement, int>.Create(nameof(TabIndex), int.MaxValue);
    /// <summary>Sequential Tab order among siblings (standard XAML InputElement.TabIndex): lower values come first;
    /// equal values keep visual-tree order. The default (int.MaxValue) leaves tree order unchanged.</summary>
    public int TabIndex { get => GetValue(TabIndexProperty); set => SetValue(TabIndexProperty, value); }
    public static readonly BindableProperty<DrawingElement, bool> IsVisibleProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(IsVisible), defaultValue: true,
            propertyChanged: static (element, _, value) => element._isVisibleState = value ? (byte)2 : (byte)1,
            options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender | BindablePropertyOptions.AffectsInputPolicy);
    public static readonly BindableProperty<DrawingElement, bool> IsHitTestVisibleProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(IsHitTestVisible), defaultValue: true,
            propertyChanged: static (element, _, value) => element._isHitTestVisibleState = value ? (byte)2 : (byte)1,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, DrawingTransform> RenderTransformProperty =
        BindableProperty<DrawingElement, DrawingTransform>.Create(nameof(RenderTransform), DrawingTransform.Identity,
            validateValue: static (_, value) => HasRepresentableInverse(value),
            propertyChanged: static (element, _, value) => element._hasRenderTransform = !value.IsIdentity,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, int> ZIndexProperty =
        BindableProperty<DrawingElement, int>.Create(nameof(ZIndex), defaultValue: 0,
            propertyChanged: static (element, _, value) => element._zIndex = value,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, double> OpacityProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(Opacity), defaultValue: 1d,
            validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value) && value is >= 0 and <= 1,
            propertyChanged: static (element, _, value) => element._opacity = value,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, IDrawingEffectChain> EffectsProperty =
        BindableProperty<DrawingElement, IDrawingEffectChain>.Create(nameof(Effects), DrawingEffectChain.Empty,
            coerceValue: static (_, value) => DrawingEffectChain.Freeze(value),
            validateValue: static (_, value) => value is not null,
            propertyChanged: static (element, _, value) => element._hasEffects = value.Count > 0,
            options: BindablePropertyOptions.AffectsRender);
    private static bool HasRepresentableInverse(DrawingTransform value)
    {
        try { value.Inverse(); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }
    private byte _isVisibleState, _isHitTestVisibleState;
    private bool _hasRenderTransform, _hasEffects;
    private int _zIndex;
    private double _opacity = 1d;
    public bool IsVisible
    {
        get
        {
            // A metadata registration can change the effective default without a value write.
            if (IsVisibleProperty.HasMetadataOverrides) return GetValue(IsVisibleProperty);
            if (_isVisibleState != 0) return _isVisibleState == 2;
            var value = GetValue(IsVisibleProperty);
            _isVisibleState = value ? (byte)2 : (byte)1;
            return value;
        }
        set => SetValue(IsVisibleProperty, value);
    }
    public bool IsHitTestVisible
    {
        get
        {
            if (_isHitTestVisibleState != 0) return _isHitTestVisibleState == 2;
            var value = GetValue(IsHitTestVisibleProperty);
            _isHitTestVisibleState = value ? (byte)2 : (byte)1;
            return value;
        }
        set => SetValue(IsHitTestVisibleProperty, value);
    }
    public DrawingTransform RenderTransform
    {
        get => _hasRenderTransform ? GetValue(RenderTransformProperty) : DrawingTransform.Identity;
        set { value.Inverse(); SetValue(RenderTransformProperty, value); }
    }
    public int ZIndex { get => _zIndex; set => SetValue(ZIndexProperty, value); }
    public double Opacity
    {
        get => _opacity;
        set
        {
            DrawingOpacity.Validate(value);
            SetValue(OpacityProperty, value);
        }
    }
    public IDrawingEffectChain Effects
    {
        get
        {
            if (!_hasEffects) return DrawingEffectChain.Empty;
            var effects = GetValue(EffectsProperty);
            // Empty chains are the common case during style/layout invalidation.
            // Their result cannot depend on the inherited effects policy.
            return effects.Count == 0 || AreEffectsEnabled ? effects : DrawingEffectChain.Empty;
        }
        set => SetValue(EffectsProperty, value ?? throw new ArgumentNullException(nameof(value)));
    }
    public virtual bool IsInputEnabled => !IsDisposed;
    internal virtual bool IsInputEnabledForChildren => IsInputEnabled;
    public IDrawingElement? VisualParent => TreeLinks?.VisualParent;
    public IDrawingElement? LogicalParent => DrawingTree.GetLogicalParent(this);
    public IDrawingElement? TemplatedParent => DrawingTree.GetTemplatedParent(this);
    public IDrawingRoot? VisualRoot => DrawingTree.GetVisualRoot(this);
    public IDrawingRoot? LogicalRoot => DrawingTree.GetLogicalRoot(this);
    public event EventHandler<DrawingRootChangedEventArgs>? VisualRootChanged;
    public event EventHandler<DrawingRootChangedEventArgs>? LogicalRootChanged;
    public virtual void OnVisualRootChanged(DrawingRootChangedEventArgs e)
        { RefreshControlLocalization(); RaiseRootChanged(VisualRootChanged, e, () => VisualRoot); RaiseTreeAttachment(e, visual: true); }
    public virtual void OnLogicalRootChanged(DrawingRootChangedEventArgs e)
        { RefreshControlLocalization(); RaiseRootChanged(LogicalRootChanged, e, () => LogicalRoot); RaiseTreeAttachment(e, visual: false); }
    private void RaiseRootChanged(EventHandler<DrawingRootChangedEventArgs>? handlers,
        DrawingRootChangedEventArgs e, Func<IDrawingRoot?> currentRoot)
    {
        if (handlers is null) return;
        var batch = new DrawingNotificationBatch();
        foreach (EventHandler<DrawingRootChangedEventArgs> handler in handlers.GetInvocationList())
        {
            if (!ReferenceEquals(currentRoot(), e.NewRoot)) break;
            batch.Run(() => handler(this, e));
        }
        batch.ThrowIfAny();
    }
    private DrawingLogicalElementCollection? _logicalOnlyChildren;
    public DrawingLogicalElementCollection LogicalOnlyChildren => _logicalOnlyChildren ??= new(this);
    IDrawingElementCollection IDrawingLogicalContainer.LogicalOnlyChildren => LogicalOnlyChildren;
    public virtual IReadOnlyList<IDrawingElement> LogicalChildren
    {
        get
        {
            List<IDrawingElement>? children = null;
            if (this is IDrawingContainer visual)
            {
                var snapshot = DrawingElementCollection.SnapshotOf(visual.Children);
                // Ordinary panels own the same stable membership in both trees.
                // Return the existing immutable array instead of copying it on
                // every inherited-property, template and retirement traversal.
                var allLogical = _logicalOnlyChildren is not { Count: > 0 };
                // A decorator's one logical child is also its visual child after
                // presentation. Reuse the immutable snapshot, without duplicating
                // that identity or rebuilding a list/set for every ancestry walk.
                if (!allLogical && snapshot.Length == 1 && _logicalOnlyChildren!.Count == 1 &&
                    ReferenceEquals(snapshot[0], _logicalOnlyChildren[0])) allLogical = true;
                if (allLogical)
                    foreach (var child in snapshot)
                        if (!ReferenceEquals(child.LogicalParent, this)) { allLogical = false; break; }
                if (allLogical) return visual.Children is DrawingElementCollection builtIn
                    ? builtIn.GetSnapshotView() : Array.AsReadOnly(snapshot);
                foreach (var child in snapshot)
                    if (ReferenceEquals(child.LogicalParent, this)) (children ??= new()).Add(child);
            }
            if (_logicalOnlyChildren is { Count: > 0 })
            {
                if (children is null) (children = new(_logicalOnlyChildren.Count)).AddRange(_logicalOnlyChildren);
                else
                    foreach (var child in _logicalOnlyChildren)
                        if (!children.Any(existing => ReferenceEquals(existing, child))) children.Add(child);
            }
            // Generated visual-only parts and text leaves usually own no logical
            // children. Returning an immutable empty snapshot avoids list/wrapper/
            // LINQ allocations on every ancestry, style and semantic walk.
            return children is null ? Array.Empty<IDrawingElement>() : children.AsReadOnly();
        }
    }
    public event EventHandler<DrawingParentChangedEventArgs>? VisualParentChanged;
    public event EventHandler<DrawingParentChangedEventArgs>? LogicalParentChanged;
    public event EventHandler<DrawingParentChangedEventArgs>? TemplatedParentChanged;
    public event EventHandler? AncestryChanged;
    public virtual void OnVisualParentChanged(DrawingParentChangedEventArgs e)
    { if (VisualParentChanged is { } handlers) RaiseParentChanged(handlers, e, () => VisualParent); }
    public virtual void OnLogicalParentChanged(DrawingParentChangedEventArgs e)
    { if (LogicalParentChanged is { } handlers) RaiseParentChanged(handlers, e, () => LogicalParent); }
    public virtual void OnTemplatedParentChanged(DrawingParentChangedEventArgs e)
    { if (TemplatedParentChanged is { } handlers) RaiseParentChanged(handlers, e, () => TemplatedParent); }
    private void RaiseParentChanged(EventHandler<DrawingParentChangedEventArgs>? handlers,
        DrawingParentChangedEventArgs e, Func<IDrawingElement?> currentParent)
    {
        if (handlers is null) return;
        var batch = new DrawingNotificationBatch();
        foreach (EventHandler<DrawingParentChangedEventArgs> handler in handlers.GetInvocationList())
        {
            if (!ReferenceEquals(currentParent(), e.NewParent)) break;
            batch.Run((Element: this, Handler: handler, Args: e), static call => call.Handler(call.Element, call.Args));
        }
        batch.ThrowIfAny();
    }

    [ThreadStatic] private static HashSet<IDrawingElement>? _ancestryNotifications;
    [ThreadStatic] private static HashSet<IDrawingElement>? _ancestryScratch;
    public virtual void OnAncestryChanged()
    {
        var outermost = _ancestryNotifications is null;
        // An ancestry walk publishes one coherent style tree, rather than rebuilding
        // scope membership for each newly themed descendant/template part.
        using var styles = outermost && !DrawingStyleUpdateBatch.IsActive ? DrawingStyles.BeginUpdate() : null;
        var visited = _ancestryNotifications;
        if (visited is null)
        {
            visited = _ancestryScratch ?? new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
            _ancestryScratch = null;
            _ancestryNotifications = visited;
        }
        if (!visited.Add(this)) return;
        var batch = new DrawingNotificationBatch();
        try
        {
            if (AncestryChanged is not null)
                foreach (EventHandler handler in AncestryChanged.GetInvocationList())
                    batch.Run((Element: this, Handler: handler), static call => call.Handler(call.Element, EventArgs.Empty));
            var logical = LogicalChildren;
            var visual = this is IDrawingContainer container
                ? DrawingElementCollection.SnapshotOf(container.Children) : Array.Empty<IDrawingElement>();
            if (logical.Count == 0 || this is IDrawingContainer { Children: DrawingElementCollection collection } &&
                ReferenceEquals(logical, collection.GetSnapshotView()))
            {
                foreach (var child in visual)
                    if (!child.IsDisposed && !visited.Contains(child)) batch.Run(child, static element => element.OnAncestryChanged());
            }
            else if (visual.Length == 0)
            {
                foreach (var child in logical.ToArray())
                    if (!child.IsDisposed && !visited.Contains(child)) batch.Run(child, static element => element.OnAncestryChanged());
            }
            else
            {
                var children = logical.ToList();
                // Both snapshots precede descendant callbacks. A foreign override
                // may expose duplicate/crossed edges, so retain identity de-duplication.
                var membership = new HashSet<IDrawingElement>(children, DrawingElementIdentityComparer.Instance);
                foreach (var child in visual) if (membership.Add(child)) children.Add(child);
                foreach (var child in children)
                    if (!child.IsDisposed && !visited.Contains(child)) batch.Run(child, static element => element.OnAncestryChanged());
            }
        }
        finally
        {
            if (outermost)
            {
                _ancestryNotifications = null;
                // Keep small scratch capacity only, never element references or
                // a large page-sized table to clear for every later leaf event.
                var reusable = visited.Count <= 64;
                visited.Clear();
                if (reusable) _ancestryScratch = visited;
            }
        }
        batch.ThrowIfAny();
    }

    protected override BindableObject? GetInheritedParent()
        => (LogicalParent ?? TemplatedParent) as BindableObject;
    internal DrawingElement? InheritedParentElement => GetInheritedParent() as DrawingElement;
    internal override bool SupportsScopedInheritanceReads => true;
    internal void PrepareDrawingInheritanceChange() => PrepareInheritanceChange();
    internal void RefreshDrawingInheritanceParent() => RefreshInheritanceParent();
    public void Draw(IDrawingContext context) { if (!IsDisposed && IsVisible) { if (DrawOwnBackground) DrawBackground(context); OnDraw(context); } }
    // The chrome already describes this contour. Clipping its AA coverage by the same
    // contour again hardens GDI region edges (and squares coverage on mask backends).
    internal bool CanDrawRoundedChromeBeforeClip => DrawOwnBackground && EffectiveChromeCornerRadius.Equals(CornerRadius);
    internal void DrawWithRoundedContentClip(IDrawingContext context, DrawingPath clip)
    {
        if (IsDisposed || !IsVisible) return;
        DrawBackground(context);
        DrawingRoundedRectangle.ClipOrPath(context, new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), CornerRadius, clip);
        OnDraw(context);
    }
    /// <summary>Templated controls delegate their chrome to the applied visual tree.</summary>
    protected virtual bool DrawOwnBackground => true;
    /// <summary>Paint-time corner geometry for the background and border; preserves the styled property value.</summary>
    protected virtual CornerRadius ChromeCornerRadius => CornerRadius;
    protected virtual void OnDraw(IDrawingContext context) { }
    /// <summary>Release generation-scoped drawing resources. May be called more than once.</summary>
    protected virtual void OnReleaseDrawingResources() { }
    public virtual void ReleaseDrawingResources()
    {
        ReleaseClipSnapshot();
        InvalidateCompositionContent();
        Exception? error = null;
        if (_hasBitmapCache)
            try { ReleaseCachedLayers(); } catch (Exception e) { error ??= e; }
        if (this is IDrawingContainer container)
            foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
            { try { child.ReleaseDrawingResources(); } catch (Exception e) { error ??= e; } }
        try { OnReleaseDrawingResources(); } catch (Exception e) { error ??= e; }
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
    public virtual bool Focusable { get => GetValue(FocusableProperty); set => SetValue(FocusableProperty, value); }
    public Rect LayoutRect { get; private set; }
    public bool IsFocused { get; private set; }
    public bool IsDisposed { get; private set; }
    public event EventHandler? Invalidated;
    public event EventHandler? FocusRequested;
    public event EventHandler? Disposed;
    public event EventHandler? GotFocus;
    public event EventHandler? LostFocus;
    public event EventHandler<KeyEventArgs>? KeyDown;
    public event EventHandler<KeyEventArgs>? KeyUp;
    public event EventHandler<PointerEventArgs>? PointerPressed;
    public event EventHandler<PointerEventArgs>? PointerMoved;
    public event EventHandler<PointerEventArgs>? PointerReleased;
    public event EventHandler<PointerEventArgs>? PointerEntered;
    public event EventHandler<PointerEventArgs>? PointerExited;
    public event EventHandler<PointerEventArgs>? PointerWheelChanged;
    public event EventHandler<PointerEventArgs>? PointerCancelled;

    public void Arrange(Rect rect)
    {
        if (double.IsNaN(rect.X) || double.IsNaN(rect.Y) || double.IsNaN(rect.Width) || double.IsNaN(rect.Height) ||
            double.IsInfinity(rect.X) || double.IsInfinity(rect.Y) || double.IsInfinity(rect.Width) || double.IsInfinity(rect.Height) ||
            double.IsInfinity(rect.X + rect.Width) || double.IsInfinity(rect.Y + rect.Height) || rect.Width < 0 || rect.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(rect));
        if (IsDisposed) return;
        if (_arranging) return;
        ResolveDeferredMeasure();
        if (_measureValid && _arrangeValid && _hasArrangeSlot && _arrangeSlot.Equals(rect) && IsArrangeFlowCurrent) return;
        // ArrangeOverride receives a size, not a parent-space position. Moving a
        // valid slot (ordinary scrolling) does not change any child-local layout.
        // Publish the new geometry/damage immediately; real invalidations still
        // take the full arrange path, including invalidations raised by callbacks.
        if (_measureValid && _arrangeValid && _hasArrangeSlot &&
            _arrangeSlot.Width == rect.Width && _arrangeSlot.Height == rect.Height)
        {
            _arrangeSlot = rect;
            LayoutRect = ResolveArrangeLayout(rect);
            InvalidateVisual();
            return;
        }
        MarkLayoutSubtreeDirty();
        _arrangeValid = false;
        _arranging = true;
        try
        {
            _arrangeSlot = rect; _hasArrangeSlot = true;
            // StackPanel/scroll content is measured unbounded on its main axis and
            // arranged at its finite desired extent. Replacing that valid measure
            // with the finite slot makes every parent reflow alternate between
            // infinity and a finite height, invalidating all retained descendants.
            // Reuse only an unbounded axis that fits; contractions/wrapping and
            // changed finite constraints still remeasure as before.
            if (!_measureValid || !FitsMeasuredAxis(_measureConstraint.Width, rect.Width, DesiredSize.Width) ||
                !FitsMeasuredAxis(_measureConstraint.Height, rect.Height, DesiredSize.Height)) Measure(rect.Width, rect.Height);
            var aligned = ResolveArrangeLayout(rect);
            var revision = _arrangeRevision;
            if (!LayoutRect.Equals(aligned))
            {
                var old = LayoutRect; LayoutRect = aligned;
                ArrangeOverride(new Size(aligned.Width, aligned.Height));
                if (old.Width != aligned.Width || old.Height != aligned.Height) OnSizeChanged();
                InvalidateVisual();
            }
            else ArrangeOverride(new Size(aligned.Width, aligned.Height));
            _arrangeValid = _measureValid && revision == _arrangeRevision;
        }
        finally { _arranging = false; }
    }
    private static bool FitsMeasuredAxis(double constraint, double slot, double desired)
        => constraint == slot || double.IsPositiveInfinity(constraint) && desired <= slot;
    protected virtual void ArrangeOverride(Size size) { }
    public bool Focus()
    {
        if (IsDisposed || !Focusable || !IsInputEnabled || !IsVisible || FocusRequested == null) return false;
        unchecked { View.FocusRequestVersion++; }
        FocusRequested.Invoke(this, EventArgs.Empty); return true;
    }
    public virtual void OnGotFocus(EventArgs e)
    { if (!IsDisposed && Focusable && !IsFocused) { IsFocused = true; GotFocus?.Invoke(this, e); InvalidateVisual(); } }
    public virtual void OnLostFocus(EventArgs e)
    { if (IsFocused) { IsFocused = false; LostFocus?.Invoke(this, e); InvalidateVisual(); } }
    // the element's bindings and interactions see its input before its own handling. Scene routing does this in a
    // leading class handler; a direct call (an element used without a scene) does it here, once per input.
    public virtual void OnKeyDown(KeyEventArgs e) { if (IsDisposed) return; PreprocessKey(e, true); KeyDown?.Invoke(this, e); }
    public virtual void OnKeyUp(KeyEventArgs e) { if (IsDisposed) return; PreprocessKey(e, false); KeyUp?.Invoke(this, e); }
    public virtual void OnPointerPressed(PointerEventArgs? e = null) { if (e is not null) PreprocessPointer(e, PointerPhase.Pressed); Raise(PointerPressed, e, PointerPhase.Pressed); }
    public virtual void OnPointerMoved(PointerEventArgs? e = null) { if (e is not null) PreprocessPointer(e, PointerPhase.Moved); Raise(PointerMoved, e, PointerPhase.Moved); }
    public virtual void OnPointerReleased(PointerEventArgs? e = null) { if (e is not null) PreprocessPointer(e, PointerPhase.Released); Raise(PointerReleased, e, PointerPhase.Released); }
    /// <summary>Offers a key to this element's own bindings (down only) and interactions, once; true when one handled it.</summary>
    internal bool PreprocessKey(KeyEventArgs e, bool down)
    {
        if (ReferenceEquals(e.InputPreprocessedBy, this) || IsDisposed) return false;
        e.InputPreprocessedBy = this;
        if (e.Handled) return false;
        if (down && TryInvokeInputBinding(e, true, this)) return true;
        if (InteractionDispatcher is { } dispatcher && (down ? dispatcher.Key(e) : dispatcher.KeyUp(e))) { e.Handled = true; return true; }
        return false;
    }
    /// <summary>Offers pointer input to this element's interactions, once; true when one handled it.</summary>
    internal bool PreprocessPointer(PointerEventArgs e, PointerPhase phase)
    {
        if (ReferenceEquals(e.InputPreprocessedBy, this) || IsDisposed) return false;
        e.InputPreprocessedBy = this;
        if (InteractionDispatcher is not { } dispatcher) return false;
        var input = new InteractionPointerInput(e, new Point(e.X ?? 0, e.Y ?? 0));
        var handled = phase switch
        {
            PointerPhase.Pressed => !e.Handled && dispatcher.Press(input) is not null,
            PointerPhase.Moved => dispatcher.Move(input),
            PointerPhase.Released => dispatcher.Release(input),
            _ => false
        };
        if (handled) e.Handled = true;
        return handled;
    }
    public virtual void OnPointerEntered(PointerEventArgs? e = null) => Raise(PointerEntered, e, PointerPhase.Entered);
    public virtual void OnPointerExited(PointerEventArgs? e = null) => Raise(PointerExited, e, PointerPhase.Exited);
    public virtual void OnPointerWheelChanged(PointerEventArgs? e = null) => Raise(PointerWheelChanged, e, PointerPhase.WheelChanged);
    public virtual void OnPointerCancelled(PointerEventArgs? e = null) => Raise(PointerCancelled, e, PointerPhase.Cancelled);
    private void Raise(EventHandler<PointerEventArgs>? handler, PointerEventArgs? e, PointerPhase phase)
    { if (!IsDisposed) handler?.Invoke(this, e ?? new PointerEventArgs(phase, PointerDeviceType.Unknown)); }
    [ThreadStatic] private static int _appearanceOnlyDepth;
    [ThreadStatic] private static int _boundsInvariantDepth;
    [ThreadStatic] private static DrawingElement? _layoutOnlyInvalidationTarget;
    internal static bool IsAppearanceOnlyInvalidation => _appearanceOnlyDepth > 0;
    internal static bool IsBoundsInvariantInvalidation => _boundsInvariantDepth > 0;
    public virtual void InvalidateVisual()
    {
        if (IsDisposed) return;
        var layoutOnly = ReferenceEquals(_layoutOnlyInvalidationTarget, this);
        if (layoutOnly) _layoutOnlyInvalidationTarget = null;
        InvalidateCompositionContent();
        if (!layoutOnly) DrawingUpdates.Record(this);
        OnInvalidated();
    }
    protected void InvalidateAppearanceVisual(bool boundsInvariant = false)
    {
        if (IsDisposed) return;
        _appearanceOnlyDepth++;
        if (boundsInvariant) _boundsInvariantDepth++;
        try { InvalidateVisual(); }
        finally
        {
            if (boundsInvariant) _boundsInvariantDepth--;
            _appearanceOnlyDepth--;
        }
    }
    protected virtual bool IsAppearanceProperty(BindableProperty property)
        => property == BackgroundProperty || property == BorderBrushProperty ||
           property == CornerRadiusProperty || property == CursorProperty ||
           property == CacheModeProperty || property == EffectsProperty ||
           property == BorderThicknessProperty;
    protected virtual bool IsBoundsInvariantAppearanceProperty(BindableProperty property)
        => property == BackgroundProperty || property == BorderBrushProperty ||
           property == CornerRadiusProperty || property == CursorProperty;
    internal void InvalidateVisualFromDescendant()
    { if (!IsDisposed) OnInvalidated(); }
    protected virtual void OnInvalidated() => Invalidated?.Invoke(this, EventArgs.Empty);

    // —— 效果纪元（键控栅格效果缓存的复用凭据，见 EffectLayerKey）——
    // 语义：本元素（或它的效果链所覆盖的子树）的渲染像素自上次纪元以来可能变了。
    // 提升路径唯一：DrawingDamageTracker.Record —— 无论失效来自本元素自身还是任何
    // 后代（damage 沿祖先提升给效果承载者时顺带推进），所有内容变化都会经过那里。
    // 键控缓存在纪元未变时跳过回读 + 哈希 + CPU 滤波，这是它在状态驱动的重绘里
    // 第一次真正省到事的前提。
    internal uint EffectEpoch { get; private set; }
    internal void BumpEffectEpoch() => EffectEpoch++;
    uint IDrawingRenderRevision.EffectEpoch => EffectEpoch;
    void IDrawingRenderRevision.AdvanceEffectEpoch() => BumpEffectEpoch();

    public void OnFocusRequested(IDrawingElement source) => FocusRequested?.Invoke(source, EventArgs.Empty);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if (property == IsVisibleProperty) { _isVisibleState = newValue is true ? (byte)2 : (byte)1; if (newValue is false) { DesiredSize = Size.Zero; _measureValid = false; } }
        else if (property == IsHitTestVisibleProperty) _isHitTestVisibleState = newValue is true ? (byte)2 : (byte)1;
        else if (property == ClipToBoundsProperty) _clipToBoundsState = newValue is true ? (byte)2 : (byte)1;
        else if (property == UseLayoutRoundingProperty) _roundsLayout = newValue is true; // read on every measure and arrange
        // A hidden element takes no space: panels skip it, so its desired size must not keep the last visible measure.
        if (property == DataContextProperty) DataContextChanged?.Invoke(this, EventArgs.Empty);
        if ((property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) &&
            (DrawingTree.GetVisualRoot(this) ?? DrawingTree.GetVisualTreeRoot(this)) is DrawingScene scene) scene.MotionPolicyChanged(this);
        if (property == ClipProperty || property == AreRoundedCornersEnabledProperty) ReleaseClipSnapshot();
        _transitions?.EffectiveChanged(property, oldValue);
        if (property == RenderTransformProperty || property == RenderTransformOriginProperty || property == RenderTransformSourceProperty)
            _resolvedTransformValid = false;
        if (property == RenderTransformSourceProperty)
        {
            if (oldValue is Transform oldTransform) oldTransform.Changed -= TransformSourceChanged;
            if (newValue is Transform newTransform) newTransform.Changed += TransformSourceChanged;
            UpdateProjection();
        }
        if (property == FocusableProperty && !Focusable) OnLostFocus(EventArgs.Empty);
        // 父集合的绘制顺序缓存随 ZIndex 变更失效（结构变更在集合内部自行失效）。
        if (property == ZIndexProperty && VisualParent is IDrawingContainer parent &&
            parent.Children is DrawingElementCollection siblings)
        {
            siblings.InvalidateChildOrder();
            if (VisualRoot is DrawingScene glassScene) glassScene.InvalidateGlassPaintOrder();
        }
        if ((property.Options & BindablePropertyOptions.AffectsMeasure) != 0)
        {
            InvalidateMeasureForProperty(property, oldValue, newValue);
            return;
        }
        if ((property.Options & BindablePropertyOptions.AffectsArrange) != 0) { InvalidateArrange(); return; }
        if ((property.Options & BindablePropertyOptions.AffectsParentMeasure) != 0)
        { VisualParent?.InvalidateMeasure(); InvalidateVisual(); return; }
        if ((property.Options & BindablePropertyOptions.AffectsParentArrange) != 0)
        { VisualParent?.InvalidateArrange(); InvalidateVisual(); return; }
        // How the element is presented (not what it draws): a retained CacheMode layer stays valid.
        if (property == RenderTransformProperty || property == RenderTransformOriginProperty || property == RenderTransformSourceProperty || property == OpacityProperty)
        { InvalidatePresentation(); return; }
        if (IsAppearanceProperty(property)) { InvalidateAppearanceVisual(IsBoundsInvariantAppearanceProperty(property)); return; }
        if (ShouldInvalidateOnPropertyChanged(property)) InvalidateVisual();
    }
    internal virtual void InvalidateMeasureForProperty(BindableProperty property, object? oldValue, object? newValue)
        => InvalidateMeasure();
    internal virtual bool ShouldInvalidateOnPropertyChanged(BindableProperty property) => true;
    /// <summary>Invalidates for a presentation-only change (transform, opacity, projection): the damage tracker keeps a
    /// cached layer's epoch for the element itself.</summary>
    internal void InvalidatePresentation()
    {
        IsPresentationInvalidation = true;
        try { InvalidateVisual(); }
        finally { IsPresentationInvalidation = false; }
    }
    internal bool IsPresentationInvalidation { get; private set; }
    protected virtual void OnDispose()
    {
        try { OnUnloaded(); }
        finally { if (this is IDrawingContainer container) container.Children.Clear(); }
    }
    internal event EventHandler? GeneratedElementsDisposing;
    private void DisposeGeneratedElements()
    {
        var handlers = GeneratedElementsDisposing; GeneratedElementsDisposing = null;
        if (handlers is null) return;
        var cleanup = new DrawingNotificationBatch();
        foreach (EventHandler handler in handlers.GetInvocationList()) cleanup.Run(() => handler(this, EventArgs.Empty));
        cleanup.ThrowIfAny();
    }
    private bool _disposing;
    internal bool IsPointerInputSuspended => _disposing || IsPresentationSuspended;

    public void Dispose()
    {
        if (IsDisposed || _disposing) return;
        using var update = DrawingUpdates.Begin(this);
        using var styles = !DrawingStyleUpdateBatch.IsActive ? DrawingStyles.BeginUpdate() : null;
        _disposing = true;
        if (this is not DrawingScene && VisualRoot is DrawingScene { HasPointerInput: true } scene)
        {
            // Deliver the terminal pointer events while the routed origin is alive.
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run((Scene: scene, Element: this), static state => state.Scene.RetirePointerSubtree(state.Element));
            cleanup.Run(DisposeElement);
            cleanup.ThrowIfAny();
        }
        else DisposeElement();
    }

    private void DisposeElement()
    {
        IsDisposed = true;
        DrawingInputPolicyRevision.Invalidate();
        _controlLocalization?.Dispose();
        _constraintFonts?.Dispose(); _constraintFonts = null;
        _boxFonts?.Dispose(); _boxFonts = null;
        ReleaseBackgroundPresentation();
        if (RenderTransformSource is { } transform) transform.Changed -= TransformSourceChanged;
        DisconnectInheritance();
        try
        {
            try
            {
                try { try { ReleaseRemovedInputBindings(); } finally { _transitions?.Dispose(); } }
                finally
                {
                    // Retire this root once before generated descendants start their
                    // own cleanup. Their already-unrooted snapshots need no repeated
                    // whole-subtree root transition during factory teardown.
                    try { try { DrawingTree.RefreshDisposedRoots(this); } finally { DisposeGeneratedElements(); } }
                    finally { OnDispose(); }
                }
            }
            finally
            {
                try { _logicalOnlyChildren?.Clear(); }
                finally
                {
                    try { _elementStyleLease?.Dispose(); }
                    finally { ReleaseDrawingResources(); }
                }
            }
        }
        finally
        {
            try { OnLostFocus(EventArgs.Empty); }
            finally
            {
                try { ClearAllBindings(); }
                finally
                {
                    try { DrawingTree.SetTemplatedParent(this, null); }
                    finally { Disposed?.Invoke(this, EventArgs.Empty); }
                }
            }
        }
    }
}
