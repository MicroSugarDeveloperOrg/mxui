using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingElement, double> WidthProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(Width), defaultValue: double.NaN,
            options: BindablePropertyOptions.AffectsMeasure);
    public double Width { get => LayoutRequest(WidthProperty, WidthLengthProperty, true); set => SetValue(WidthProperty, value); }
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingElement, double> HeightProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(Height), defaultValue: double.NaN,
            options: BindablePropertyOptions.AffectsMeasure);
    public double Height { get => LayoutRequest(HeightProperty, HeightLengthProperty, false); set => SetValue(HeightProperty, value); }
    public static readonly BindableProperty<DrawingElement, double> MinWidthProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(MinWidth), defaultValue: 0d,
            options: BindablePropertyOptions.AffectsMeasure);
    public double MinWidth { get => LayoutRequest(MinWidthProperty, MinWidthLengthProperty, true); set => SetValue(MinWidthProperty, value); }
    public static readonly BindableProperty<DrawingElement, double> MinHeightProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(MinHeight), defaultValue: 0d,
            options: BindablePropertyOptions.AffectsMeasure);
    public double MinHeight { get => LayoutRequest(MinHeightProperty, MinHeightLengthProperty, false); set => SetValue(MinHeightProperty, value); }
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.PositiveInfinity, Unlimited = Data.XamlKeywordValue.PositiveInfinity)]
    public static readonly BindableProperty<DrawingElement, double> MaxWidthProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(MaxWidth), defaultValue: double.PositiveInfinity,
            options: BindablePropertyOptions.AffectsMeasure);
    public double MaxWidth { get => LayoutRequest(MaxWidthProperty, MaxWidthLengthProperty, true); set => SetValue(MaxWidthProperty, value); }
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.PositiveInfinity, Unlimited = Data.XamlKeywordValue.PositiveInfinity)]
    public static readonly BindableProperty<DrawingElement, double> MaxHeightProperty =
        BindableProperty<DrawingElement, double>.Create(nameof(MaxHeight), defaultValue: double.PositiveInfinity,
            options: BindablePropertyOptions.AffectsMeasure);
    public double MaxHeight { get => LayoutRequest(MaxHeightProperty, MaxHeightLengthProperty, false); set => SetValue(MaxHeightProperty, value); }
    public static readonly BindableProperty<DrawingElement, HorizontalAlignment> HorizontalAlignmentProperty =
        BindableProperty<DrawingElement, HorizontalAlignment>.Create(nameof(HorizontalAlignment), defaultValue: HorizontalAlignment.Stretch,
            validateValue: static (_, value) => value is HorizontalAlignment.Left or HorizontalAlignment.Center or HorizontalAlignment.Right or HorizontalAlignment.Stretch,
            options: BindablePropertyOptions.AffectsArrange);
    public HorizontalAlignment HorizontalAlignment { get => GetValue(HorizontalAlignmentProperty); set => SetValue(HorizontalAlignmentProperty, value); }
    public static readonly BindableProperty<DrawingElement, VerticalAlignment> VerticalAlignmentProperty =
        BindableProperty<DrawingElement, VerticalAlignment>.Create(nameof(VerticalAlignment), defaultValue: VerticalAlignment.Stretch,
            validateValue: static (_, value) => value is VerticalAlignment.Top or VerticalAlignment.Center or VerticalAlignment.Bottom or VerticalAlignment.Stretch,
            options: BindablePropertyOptions.AffectsArrange);
    public VerticalAlignment VerticalAlignment { get => GetValue(VerticalAlignmentProperty); set => SetValue(VerticalAlignmentProperty, value); }
    public static readonly BindableProperty<DrawingElement, Thickness> MarginProperty =
        BindableProperty<DrawingElement, Thickness>.Create(nameof(Margin), defaultValue: Thickness.Zero,
            propertyChanged: static (element, _, value) => element._margin = value,
            options: BindablePropertyOptions.AffectsMeasure);
    private Thickness _margin, _borderThickness;
    public Thickness Margin { get => _hasMarginLength ? UsedBox(MarginProperty) : _margin; set => SetValue(MarginProperty, value); }
    private bool _hasBackground, _hasBorderBrush, _hasCornerRadius;
    private byte _clipToBoundsState;
    public static readonly BindableProperty<DrawingElement, Brush?> BackgroundProperty =
        BindableProperty<DrawingElement, Brush?>.Create(nameof(Background), defaultValue: null,
            propertyChanged: static (element, _, value) => element._hasBackground = value is not null,
            options: BindablePropertyOptions.AffectsRender);
    public Brush? Background { get => _hasBackground ? GetValue(BackgroundProperty) : null; set => SetValue(BackgroundProperty, value); }
    public static readonly BindableProperty<DrawingElement, CornerRadius> CornerRadiusProperty =
        BindableProperty<DrawingElement, CornerRadius>.Create(nameof(CornerRadius), CornerRadius.Zero,
            propertyChanged: static (element, _, value) => element._hasCornerRadius = !value.IsZero,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Used corners; the configured value remains in CornerRadiusProperty while the visual gate is disabled.</summary>
    public CornerRadius CornerRadius { get => _hasCornerRadius && AreRoundedCornersEnabled ? GetValue(CornerRadiusProperty) : CornerRadius.Zero; set => SetValue(CornerRadiusProperty, value); }
    public static readonly BindableProperty<DrawingElement, Brush?> BorderBrushProperty =
        BindableProperty<DrawingElement, Brush?>.Create(nameof(BorderBrush), null,
            propertyChanged: static (element, _, value) => element._hasBorderBrush = value is not null,
            options: BindablePropertyOptions.AffectsRender);
    public Brush? BorderBrush { get => _hasBorderBrush ? GetValue(BorderBrushProperty) : null; set => SetValue(BorderBrushProperty, value); }
    public static readonly BindableProperty<DrawingElement, Thickness> BorderThicknessProperty =
        BindableProperty<DrawingElement, Thickness>.Create(nameof(BorderThickness), Thickness.Zero,
            validateValue: static (_, value) => ValidBorderThickness(value),
            propertyChanged: static (element, _, value) => element._borderThickness = value,
            options: BindablePropertyOptions.AffectsRender);
    public Thickness BorderThickness { get => _hasBorderThicknessLength ? UsedBox(BorderThicknessProperty) : _borderThickness; set => SetValue(BorderThicknessProperty, value); }
    private static bool ValidBorderThickness(Thickness value) =>
        ValidBorderSide(value.Left) && ValidBorderSide(value.Top) && ValidBorderSide(value.Right) && ValidBorderSide(value.Bottom);
    private static bool ValidBorderSide(double value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value);
    public static readonly BindableProperty<DrawingElement, bool> ClipToBoundsProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(ClipToBounds), defaultValue: true,
            propertyChanged: static (element, _, value) => element._clipToBoundsState = value ? (byte)2 : (byte)1,
            options: BindablePropertyOptions.AffectsRender);
    public bool ClipToBounds
    {
        get
        {
            if (_clipToBoundsState != 0) return _clipToBoundsState == 2;
            var value = GetValue(ClipToBoundsProperty);
            _clipToBoundsState = value ? (byte)2 : (byte)1;
            return value;
        }
        set => SetValue(ClipToBoundsProperty, value);
    }
    private Rect? _localInkBounds;
    /// <summary>Opt in only for the exact declaring painter type whose own ink stays in LayoutRect.
    /// Derived/custom painters remain unknown unless they declare bounds themselves; template
    /// children and effects are still accounted separately and are never clipped by this hint.</summary>
    protected virtual Type? LayoutInkBoundsOwner => null;
    protected virtual Rect? DefaultLocalInkBounds => LayoutInkBoundsOwner == GetType()
        ? new Rect(0, 0, LayoutRect.Width, LayoutRect.Height) : null;
    /// <summary>Conservative local bounds of this element's own drawing, excluding children and effects.
    /// Required for bounded effects when drawing outside LayoutRect. Null restores the default
    /// declaration, or means unknown for undeclared/custom painters.</summary>
    public Rect? LocalInkBounds
    {
        get => _localInkBounds ?? DefaultLocalInkBounds;
        set
        {
            if (value is Rect bounds && (double.IsNaN(bounds.X) || double.IsInfinity(bounds.X) ||
                double.IsNaN(bounds.Y) || double.IsInfinity(bounds.Y) ||
                double.IsNaN(bounds.Width) || double.IsInfinity(bounds.Width) ||
                double.IsNaN(bounds.Height) || double.IsInfinity(bounds.Height) ||
                double.IsNaN(bounds.Right) || double.IsInfinity(bounds.Right) ||
                double.IsNaN(bounds.Bottom) || double.IsInfinity(bounds.Bottom) ||
                bounds.Width < 0 || bounds.Height < 0)) throw new ArgumentOutOfRangeException(nameof(value));
            if (Nullable.Equals(_localInkBounds, value)) return;
            _localInkBounds = value;
            InvalidateVisual();
        }
    }
    public static readonly BindableProperty<DrawingElement, CursorShape?> CursorProperty =
        BindableProperty<DrawingElement, CursorShape?>.Create(nameof(Cursor), defaultValue: null,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Pointer appearance, including when this element is disabled. Null searches
    /// visual ancestors; Default explicitly requests the platform default. Themes and
    /// state styles may set this property; a local assignment takes precedence.</summary>
    public CursorShape? Cursor { get => GetValue(CursorProperty); set => SetValue(CursorProperty, value); }
    private bool _measureValid, _arrangeValid, _hasArrangeSlot, _loaded, _updatingLayout;
    internal bool IsMeasureValid => _measureValid;
    /// <summary>A viewport may contain descendant measurement when its own desired size is
    /// independent of that content. Direct property invalidations always propagate normally.</summary>
    protected virtual bool ContainsChildMeasureInvalidation => false;
    protected virtual bool ContainsChildArrangeInvalidation => false;
    protected bool HasBoundedMeasureViewport => _hasArrangeSlot &&
        (!double.IsInfinity(_measureConstraint.Width) || IsExplicitLayoutLength(Width)) &&
        (!double.IsInfinity(_measureConstraint.Height) || IsExplicitLayoutLength(Height));
    private bool _layoutSubtreeDirty = true;
    internal bool HasPendingLayout => _layoutSubtreeDirty;
    private bool _deferredMeasureInSubtree;
    internal bool HasDeferredMeasure => _deferredMeasureInSubtree;
    internal void MarkDeferredMeasure()
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node is DrawingElement element) element._deferredMeasureInSubtree = true;
    }
    private void ResolveDeferredMeasure()
    {
        if (!_deferredMeasureInSubtree || (this as DrawingScene ?? VisualRoot as DrawingScene)?.TextLayoutOutsideFrame is not { } text)
            return;
        ResolveDeferredMeasure(text);
    }
    private void ResolveDeferredMeasure(IRenderSurfaceTextLayoutFeature text)
    {
        if (!_deferredMeasureInSubtree || IsDisposed || !IsVisible) return;
        _deferredMeasureInSubtree = false;
        try
        {
            MeasureDeferredContent(text);
            if (this is IDrawingContainer container)
                foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
                    if (child is DrawingElement { _deferredMeasureInSubtree: true } element && ReferenceEquals(element.VisualParent, this))
                        element.ResolveDeferredMeasure(text);
        }
        catch { MarkDeferredMeasure(); throw; }
    }
    internal virtual void MeasureDeferredContent(IRenderSurfaceTextLayoutFeature text) { }
    private void MarkLayoutSubtreeDirty()
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node is DrawingElement element) element._layoutSubtreeDirty = true;
    }
    private bool _measuring, _arranging;
    internal bool IsMeasuringUnboundedHeight { get; private set; }
    private bool _descendantMeasureInvalidated;
    private uint _measureRevision, _arrangeRevision;
    protected uint MeasureRevision => _measureRevision;
    internal bool HasCurrentArrangement => _measureValid && _arrangeValid && _hasArrangeSlot && IsArrangeFlowCurrent;
    internal bool IsLayoutValidFor(Rect slot) => _measureValid && _arrangeValid && _hasArrangeSlot && _arrangeSlot.Equals(slot) && IsArrangeFlowCurrent;
    internal bool TryGetArrangedSlot(out Rect slot)
    {
        slot = _arrangeSlot;
        return IsLayoutValidFor(slot);
    }
    private Rect _arrangeSlot;
    private Size _measureConstraint;
    private bool _measuredOverlayContent;
    public Size DesiredSize { get; private set; }
    private protected bool IsRemeasuringAtDesiredWidth =>
        _arranging && _arrangeSlot.Width > 0 && _arrangeSlot.Width == DesiredSize.Width &&
        _measureConstraint.Width > _arrangeSlot.Width;
    public event EventHandler? SizeChanged;
    public event EventHandler? Loaded;
    public event EventHandler? Unloaded;
    public void Measure(double widthConstraint, double heightConstraint) =>
        Measure(widthConstraint, heightConstraint, fitOverlayContent: false);

    // The overlay's containing block is still the viewport for relative lengths.
    // Only its auto axes use intrinsic content and the message box's viewport inset.
    private protected void MeasureOverlayContent(double width, double height) =>
        Measure(width, height, fitOverlayContent: true);

    private void Measure(double widthConstraint, double heightConstraint, bool fitOverlayContent)
    {
        if (IsDisposed) return;
        if (double.IsNaN(widthConstraint) || double.IsNaN(heightConstraint) || widthConstraint < 0 || heightConstraint < 0)
            throw new ArgumentOutOfRangeException(nameof(widthConstraint));
        var constraint = new Size(widthConstraint, heightConstraint);
        if (_measuring) return;
        ResolveDeferredMeasure();
        AcceptCssBoxBasis(constraint);
        var cssConstraintChanged = AcceptCssConstraint(constraint);
        if (!cssConstraintChanged && _measureValid && _measureConstraint.Equals(constraint) &&
            _measuredOverlayContent == fitOverlayContent && IsMeasureScaleCurrent) return;
        MarkLayoutSubtreeDirty();
        var revision = _measureRevision;
        // A changed constraint may change a control's internal layout even at the same DesiredSize.
        // A throwing override must not leave the previous valid state attached to a new pass.
        _measureValid = _arrangeValid = false;
        _measuring = true;
        IsMeasuringUnboundedHeight = double.IsPositiveInfinity(heightConstraint);
        try
        {
            var inner = constraint.Deflate(Margin);
            // A fixed parent size is the available content constraint, even when
            // its own parent is a Stack/ScrollViewer measuring an unbounded axis.
            var measureBudget = _hasConstraintLengths ? MeasureConstraintLengths(constraint, inner) : new Size(
                Math.Min(inner.Width, Clamp(IsExplicitLayoutLength(Width) ? Width : inner.Width, MinWidth, MaxWidth)),
                Math.Min(inner.Height, Clamp(IsExplicitLayoutLength(Height) ? Height : inner.Height, MinHeight, MaxHeight)));
            var overlayLimit = constraint;
            Size size;
            if (fitOverlayContent)
            {
                var autoWidth = !IsExplicitLayoutLength(Width);
                var autoHeight = !IsExplicitLayoutLength(Height);
                const double viewportInset = 16;
                overlayLimit = new Size(
                    autoWidth ? Math.Max(0, constraint.Width - 2 * viewportInset) : constraint.Width,
                    autoHeight ? Math.Max(0, constraint.Height - 2 * viewportInset) : constraint.Height);
                size = MeasureIntrinsicOverlayContent(measureBudget, overlayLimit.Deflate(Margin), autoWidth, autoHeight);
            }
            else size = MeasureOverride(measureBudget);
            ValidateMeasuredSize(size);
            // Limits apply to content; Margin is outer spacing, not part of Min/Max.
            var desired = _hasConstraintLengths ? DesiredConstraintLengths(constraint, inner, size) : new Size(
                Math.Max(0, Clamp(Math.Min(inner.Width, IsExplicitLayoutLength(Width) ? Width : size.Width), MinWidth, MaxWidth) + Margin.Left + Margin.Right),
                Math.Max(0, Clamp(Math.Min(inner.Height, IsExplicitLayoutLength(Height) ? Height : size.Height), MinHeight, MaxHeight) + Margin.Top + Margin.Bottom));
            if (_roundsLayout) desired = RoundDesiredSize(desired, constraint);
            if (fitOverlayContent)
                desired = new Size(Math.Min(desired.Width, overlayLimit.Width), Math.Min(desired.Height, overlayLimit.Height));
            var desiredChanged = DesiredSize != desired;
            if (desiredChanged) _arrangeValid = false;
            var repaintParentInk = _descendantMeasureInvalidated && desiredChanged;
            DesiredSize = desired;
            _measureConstraint = constraint; _measuredScaleEpoch = s_layoutScaleEpoch;
            _measuredOverlayContent = fitOverlayContent;
            // A callback can invalidate this subtree during MeasureOverride. Do not erase it.
            _measureValid = revision == _measureRevision;
            if (_measureValid) _descendantMeasureInvalidated = false;
            // Arrange already records old/new rectangles for geometry changes.
            // A changed intrinsic size can also affect this element's own ink.
            if (repaintParentInk) InvalidateVisual();
        }
        finally { _measuring = IsMeasuringUnboundedHeight = false; }
    }
    private Size MeasureIntrinsicOverlayContent(Size budget, Size viewport, bool autoWidth, bool autoHeight)
    {
        if (!autoWidth && !autoHeight) return MeasureOverride(budget);

        var height = autoHeight ? double.PositiveInfinity : budget.Height;
        var natural = MeasureOverride(new Size(autoWidth ? double.PositiveInfinity : budget.Width, height));
        ValidateMeasuredSize(natural);
        var width = Math.Min(budget.Width, viewport.Width);
        if (!autoWidth || natural.Width <= width) return natural;

        // Wrap at the fitted width before limiting height. The bounded arrange
        // subsequently gives the template's scroll viewer its visible extent.
        var wrapped = MeasureOverride(new Size(width, height));
        ValidateMeasuredSize(wrapped);
        return new Size(width, wrapped.Height);
    }

    private static void ValidateMeasuredSize(Size size)
    {
        if (double.IsNaN(size.Width) || double.IsNaN(size.Height) || double.IsInfinity(size.Width) ||
            double.IsInfinity(size.Height) || size.Width < 0 || size.Height < 0)
            throw new InvalidOperationException("MeasureOverride must return finite non-negative content sizes.");
    }

    protected virtual Size MeasureOverride(Size constraint) =>
        new(Math.Min(IsExplicitLayoutLength(Width) ? Width : 0, constraint.Width), Math.Min(IsExplicitLayoutLength(Height) ? Height : 0, constraint.Height));
    internal static bool IsExplicitLayoutLength(double length) => length >= 0 && !double.IsPositiveInfinity(length);
    private static double Clamp(double value, double min, double max) =>
        Math.Max(Math.Max(0, min), IsExplicitLayoutLength(max) ? Math.Min(value, max) : value);
    private static double Axis(double slot, double desired, double specified, bool stretch, double min, double max) =>
        Clamp(IsExplicitLayoutLength(specified) ? Math.Min(slot, specified) : stretch ? slot : Math.Min(slot, desired), min, max);
    private Rect ResolveLayout(Rect slot)
    {
        var w = Axis(slot.Width, Math.Max(0, DesiredSize.Width - Margin.Left - Margin.Right), Width, HorizontalAlignment == HorizontalAlignment.Stretch, MinWidth, MaxWidth);
        var h = Axis(slot.Height, Math.Max(0, DesiredSize.Height - Margin.Top - Margin.Bottom), Height, VerticalAlignment == VerticalAlignment.Stretch, MinHeight, MaxHeight);
        if (_hasConstraintLengths) (w, h) = ArrangeConstraintLengths(slot);
        var alignment = FlowDirection == DrawingFlowDirection.RightToLeft ? HorizontalAlignment switch {
            HorizontalAlignment.Left => HorizontalAlignment.Right, HorizontalAlignment.Right => HorizontalAlignment.Left, _ => HorizontalAlignment } : HorizontalAlignment;
        // WPF/Avalonia ArrangeCore: Stretch centres an element its size limits keep smaller than the slot,
        // and starts an oversized one at the leading edge (the right edge right to left).
        var x = slot.X + alignment switch
        {
            HorizontalAlignment.Center => (slot.Width - w) / 2,
            HorizontalAlignment.Right => slot.Width - w,
            HorizontalAlignment.Stretch => w < slot.Width ? (slot.Width - w) / 2 :
                FlowDirection == DrawingFlowDirection.RightToLeft ? slot.Width - w : 0,
            _ => 0,
        };
        var y = slot.Y + VerticalAlignment switch
        {
            VerticalAlignment.Center => (slot.Height - h) / 2,
            VerticalAlignment.Bottom => slot.Height - h,
            VerticalAlignment.Stretch when h < slot.Height => (slot.Height - h) / 2,
            _ => 0,
        };
        return new Rect(x, y, w, h);
    }
    [ThreadStatic] private static (IView? Target, bool LimitDamage) _measurePropagation;
    [ThreadStatic] private static IView? _arrangePropagationTarget;
    public void InvalidateMeasure()
    {
        var (target, limitDamage) = _measurePropagation;
        var pathMarked = ReferenceEquals(target, this);
        if (pathMarked) _measurePropagation = default;
        InvalidateMeasureCore(pathMarked, pathMarked && limitDamage);
    }
    // Before the first native frame, cached estimates may predate backend text shaping.
    internal void InvalidateSubtreeMeasure()
    {
        _measureRevision++; _arrangeRevision++;
        _measureValid = _arrangeValid = false;
        _layoutSubtreeDirty = true;
        if (this is not IDrawingContainer container) return;
        foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
        {
            if (child is DrawingElement element) element.InvalidateSubtreeMeasure();
            else child.InvalidateMeasure();
        }
    }
    internal void InvalidateMeasureWithLocalDamage() => InvalidateMeasureCore(false, true);
    private void InvalidateMeasureCore(bool pathMarked, bool limitDamage)
    {
        if (IsDisposed) return;
        _measureRevision++; _arrangeRevision++;
        // Mark the complete path before callbacks, once for this propagation.
        // Public/reentrant invalidations still start their own live path walk.
        if (!pathMarked) MarkLayoutSubtreeDirty();
        else _layoutSubtreeDirty = true;
        _measureValid = _arrangeValid = false;
        // A local text remeasure cannot change the desired size or
        // ink of a hidden subtree. Keep it dirty for when visibility changes.
        if (limitDamage && !IsVisible) return;
        var parent = VisualParent;
        var previous = _measurePropagation;
        try
        {
            // Keep interface dispatch for custom controls. Consume this marker on
            // entry so a callback's public/reentrant invalidation starts a new path.
            if (!pathMarked || !ContainsChildMeasureInvalidation)
            {
                _measurePropagation = (parent, limitDamage);
                parent?.InvalidateMeasure();
            }
        }
        finally { _measurePropagation = previous; }
        // Known layout containers and the stock scroll template derive their own
        // paint changes from layout. Custom containers can draw from child content.
        if (pathMarked && limitDamage && LimitsDescendantMeasureDamage(GetType()))
        {
            _descendantMeasureInvalidated = true;
            var previousTarget = _layoutOnlyInvalidationTarget;
            _layoutOnlyInvalidationTarget = this;
            try { InvalidateVisual(); }
            finally { _layoutOnlyInvalidationTarget = previousTarget; }
        }
        else InvalidateVisual();
    }
    private static bool LimitsDescendantMeasureDamage(Type type) =>
        type == typeof(DrawingScene) || type == typeof(DrawingStack) || type == typeof(DrawingGrid) ||
        type == typeof(DrawingScrollContentPresenter) || type == typeof(DrawingScrollViewer);
    public void InvalidateArrange()
    {
        var pathMarked = ReferenceEquals(_arrangePropagationTarget, this);
        if (pathMarked) _arrangePropagationTarget = null;
        InvalidateArrangeCore(pathMarked);
    }
    private void InvalidateArrangeCore(bool pathMarked)
    {
        if (IsDisposed) return;
        _arrangeRevision++;
        if (!pathMarked) MarkLayoutSubtreeDirty();
        else _layoutSubtreeDirty = true;
        _arrangeValid = false;
        var parent = VisualParent;
        var previous = _arrangePropagationTarget;
        try
        {
            if (!pathMarked || !ContainsChildArrangeInvalidation)
            { _arrangePropagationTarget = parent; parent?.InvalidateArrange(); }
        }
        finally { _arrangePropagationTarget = previous; }
        InvalidateVisual();
    }
    public void UpdateLayout()
    {
        if (_updatingLayout || IsDisposed || !IsVisible) return;
        // Layout can run before painting, including from hit tests and frame callbacks.
        // Only mark failures that actually escape layout, not the entire caller.
        try { UpdateLayoutCore(); }
        catch (Exception error)
        {
            RenderSurfaceController.MarkContentError(error);
            throw;
        }
    }

    private void UpdateLayoutCore()
    {
        ResolveDeferredMeasure();
        if (!_layoutSubtreeDirty) return;
        using var layoutBatch = this is DrawingScene scene ? scene.EnterLayoutBatch() : null;
        _updatingLayout = true;
        var completed = false;
        try
        {
            if (!_arrangeValid && _hasArrangeSlot) Arrange(_arrangeSlot);
            if (this is IDrawingContainer container)
                foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
                    if (!child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, this)) child.UpdateLayout();
            _layoutSubtreeDirty = !_measureValid || !_arrangeValid;
            if (this is IDrawingContainer currentContainer)
                foreach (var child in DrawingElementCollection.SnapshotOf(currentContainer.Children))
                    // Layout containers omit hidden children from measurement and
                    // arrangement. Keep their own pending work, but don't let an
                    // unarranged hidden template part keep every ancestor dirty.
                    // Becoming visible invalidates measure and reopens this path.
                    if (!child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, this) &&
                        (child is not DrawingElement known || known._layoutSubtreeDirty))
                    { _layoutSubtreeDirty = true; break; }
            completed = true;
        }
        finally { if (!completed) MarkLayoutSubtreeDirty(); _updatingLayout = false; }
        if (completed && this is IDrawingScene) RaiseLayoutUpdated(this);
    }
    public void InvalidateLayoutForDensityChange()
    {
        if (IsDisposed) return;
        ReleaseDrawingResources();
        InvalidateMeasure();
        if (this is IDrawingContainer container)
            foreach (var child in DrawingElementCollection.SnapshotOf(container.Children)) child.InvalidateMeasure();
    }
    public void OnSizeChanged() { if (!IsDisposed) SizeChanged?.Invoke(this, EventArgs.Empty); }
    internal bool IsPresentationSuspended { get; private set; }
    internal bool IsPresentationLoaded => _loaded;
    public void OnLoaded()
    {
        if (IsDisposed || _loaded) return;
        using var update = DrawingUpdates.Begin(this);
        using var styles = !DrawingStyleUpdateBatch.IsActive ? DrawingStyles.BeginUpdate() : null;
        _loaded = true;
        IsPresentationSuspended = false;
        if (this is DrawingControl control) control.RefreshControlTheme(resourceAncestryChanged: true);
        NotifyLifecycle(true);
    }
    public void OnUnloaded()
    {
        if (!_loaded) return;
        using var update = DrawingUpdates.Begin(this);
        using var styles = !DrawingStyleUpdateBatch.IsActive ? DrawingStyles.BeginUpdate() : null;
        _loaded = false;
        IsPresentationSuspended = true;
        var scene = this is not DrawingScene ? VisualRoot as DrawingScene : null;
        if (!_hasBitmapCache && scene is not { HasPointerInput: true }) { NotifyLifecycle(false); return; }
        var cleanup = new DrawingNotificationBatch();
        if (scene is { HasPointerInput: true })
            cleanup.Run((Scene: scene, Element: this), static state => state.Scene.RetirePointerSubtree(state.Element));
        if (_hasBitmapCache) cleanup.Run(ReleaseCachedLayers);
        if (!_loaded) cleanup.Run(this, static element => element.NotifyLifecycle(false));
        cleanup.ThrowIfAny();
    }
    private void NotifyLifecycle(bool loaded)
    {
        var batch = new DrawingNotificationBatch();
        if (this is IDrawingRoot root)
            batch.Run((Root: root, Loaded: loaded), static state => DrawingTree.SetRootMounted(state.Root, state.Loaded));
        if (!loaded) batch.Run(this, static element => element.OnLostFocus(EventArgs.Empty));
        var handlers = loaded ? Loaded : Unloaded;
        if (handlers != null)
            foreach (EventHandler handler in handlers.GetInvocationList())
            {
                if (_loaded != loaded) break; // A callback may unload/dispose/reload this element.
                batch.Run((Element: this, Handler: handler), static state => state.Handler(state.Element, EventArgs.Empty));
            }
        if (_loaded == loaded && this is IDrawingContainer container)
            foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
            {
                if (_loaded != loaded) break;
                if (!ReferenceEquals(child.VisualParent, this)) continue;
                batch.Run((Child: child, Loaded: loaded), static state =>
                { if (state.Loaded) state.Child.OnLoaded(); else state.Child.OnUnloaded(); });
            }
        batch.ThrowIfAny();
    }
    /// <summary>Paint the standard brush and border chrome when a custom visual needs to control its draw order.</summary>
    protected virtual void DrawBackground(IDrawingContext context)
    {
        DrawBackgroundFill(context);
        DrawBorder(context);
    }
    /// <summary>Inset of the background fill from the outer edge (DrawingBorder.BackgroundSizing); Zero fills under the border.</summary>
    private protected virtual Thickness BackgroundInset => Thickness.Zero;
    protected void DrawBackgroundFill(IDrawingContext context)
    {
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var corners = EffectiveChromeCornerRadius;
        var inset = BackgroundInset;
        if (!inset.IsZero)
        {
            bounds = new Rect(inset.Left, inset.Top,
                Math.Max(0, bounds.Width - inset.Horizontal), Math.Max(0, bounds.Height - inset.Vertical));
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            if (!corners.IsZero) corners = corners.Deflate(inset);
        }
        if (GetBackgroundPresentation() is { } background)
        {
            if (corners.IsZero)
                { DrawingBrushPainter.FillRectangle(context, bounds, background); DrawingOpaqueFill.Report(this, bounds, background); }
            else
            {
                DrawingBrushPainter.FillRoundedRectangle(context, bounds, corners, background);
            }
        }
    }
    protected void DrawBorder(IDrawingContext context)
    {
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        var thickness = BorderThickness;
        if (bounds.Width <= 0 || bounds.Height <= 0 || BorderBrush is not { } border || thickness.IsZero) return;
        border = DrawingBrushPainter.FlattenSolid(ResolveBrushPresentation(border)!);
        if (border is SolidColorBrush { Color.A: 0 }) return;
        var corners = EffectiveChromeCornerRadius;
        if (thickness.IsUniform)
        {
            var width = thickness.Left;
            var inset = width / 2;
            var strokeBounds = new Rect(inset, inset, bounds.Width - width, bounds.Height - width);
            if (strokeBounds.Width <= 0 || strokeBounds.Height <= 0) return;
            if (corners.IsElliptical) corners = corners.Deflate(inset);
            if (border is SolidColorBrush solid && context is IRoundedRectangleDrawingContext native &&
                native.TryStrokeRoundedRectangle(strokeBounds, corners, solid.Color, width)) return;
            var strokePath = DrawingRoundedRectangle.GetPath(strokeBounds, corners);
            DrawingBrushPainter.StrokePath(context, strokePath, bounds, border, new DrawingStrokeStyle(width));
            return;
        }
        var innerBounds = new Rect(
            thickness.Left, thickness.Top,
            bounds.Width - thickness.Horizontal, bounds.Height - thickness.Vertical);
        if (corners.IsZero && border is SolidColorBrush solidNonUniform)
        {
            if (innerBounds.Width <= 0 || innerBounds.Height <= 0)
            {
                context.FillRectangle(bounds, solidNonUniform.Color);
                return;
            }
            var c = solidNonUniform.Color;
            if (thickness.Top > 0) context.FillRectangle(new Rect(0, 0, bounds.Width, thickness.Top), c);
            if (thickness.Bottom > 0) context.FillRectangle(new Rect(0, bounds.Height - thickness.Bottom, bounds.Width, thickness.Bottom), c);
            if (thickness.Left > 0) context.FillRectangle(new Rect(0, thickness.Top, thickness.Left, innerBounds.Height), c);
            if (thickness.Right > 0) context.FillRectangle(new Rect(bounds.Width - thickness.Right, thickness.Top, thickness.Right, innerBounds.Height), c);
            return;
        }
        DrawingPath ringPath;
        if (innerBounds.Width <= 0 || innerBounds.Height <= 0)
        {
            ringPath = DrawingRoundedRectangle.GetPath(bounds, corners);
        }
        else
        {
            var innerCorners = corners.IsZero ? CornerRadius.Zero : corners.Deflate(thickness);
            ringPath = new DrawingPathBuilder()
                .AddRoundedRectangle(bounds, corners)
                .AddRoundedRectangle(innerBounds, innerCorners)
                .Build();
        }
        DrawingBrushPainter.FillPath(context, ringPath, bounds, border, DrawingFillRule.EvenOdd);
    }
}
