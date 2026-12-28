using System.Collections;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Owns item realization/recycling. A virtual panel supplies vertical geometry;
/// ordinary panels realize all items and use their measured layout instead of indexed estimates.</summary>
public partial class DrawingVirtualizingItemsControl : DrawingItemsControl, IDrawingVirtualizingItemsControl
{
    // Like its DrawingItemsControl base, it paints no ink of its own outside LayoutRect. Without
    // this exact-type declaration a non-clipping list (DrawingStack default since 0e837b36) is
    // unbounded and every update repaints the whole viewport.
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingVirtualizingItemsControl);
    public override Type? ChildClipStateOwner => typeof(DrawingVirtualizingItemsControl);
    private long _itemsRevision;
    private double _requestedOffset;
    private double _verticalOffset;
    private double _viewportHeight;
    private double _itemExtent;
    private Func<int, double>? _extentProvider;
    private double[]? _offsets;
    private IReadOnlyDictionary<int, double>? _sparseOverrides;
    private DrawingSparseItemExtentIndex? _sparseIndex;
    private int _overscan = 1;
    private double _viewportWidth, _layoutExtent;
    private DrawingItemsLayoutContext? _layout;
    private IDrawingContainer? _layoutPanel;
    private IDrawingVirtualizingPanel? _observedPanel;
    private bool _updatingViewport;
    private bool _layingOut;
    private bool _measuringViewport;
    private bool _viewportRefreshPending;
    private readonly Dictionary<int, double> _measuredExtents = new();
    private readonly Dictionary<int, double> _pendingMeasurements = new();
    private int _measurementGeneration, _indexedMeasurementGeneration = -1;
    private NotifyCollectionChangedEventArgs? _preparedSourceChange;
    private bool _preparedBySelector;
    private DrawingItemContainer[]? _layoutContainers;
    /// <summary>Opt-in measure-based sparse estimates. Unseen rows retain the caller's estimated ItemExtent.</summary>
    public static readonly BindableProperty<DrawingVirtualizingItemsControl, bool> AutoEstimateItemExtentProperty =
        BindableProperty<DrawingVirtualizingItemsControl, bool>.Create(nameof(AutoEstimateItemExtent), false,
            propertyChanged: static (control, _, value) =>
            {
                if (!value) control.ClearAutomaticMeasurements();
                if (control._itemExtent > 0 && control._extentProvider is null &&
                    (control._sparseOverrides is null || ReferenceEquals(control._sparseOverrides, control._measuredExtents)))
                    control.SetViewport(control._requestedOffset, control._viewportHeight, control._itemExtent, control._overscan);
            }, options: BindablePropertyOptions.AffectsMeasure);
    public bool AutoEstimateItemExtent { get => GetValue(AutoEstimateItemExtentProperty); set => SetValue(AutoEstimateItemExtentProperty, value); }
    private bool _listBoxExtentEstimation;
    internal bool UsesListBoxExtentEstimation => _listBoxExtentEstimation && !IsHorizontal &&
        ItemsPanelRoot is (null or DrawingVirtualizingStackPanel) and not DrawingVirtualizingWrapPanel;
    internal double ListBoxRequestedOffset => _requestedOffset;

    internal void UpdateListBoxExtentEstimation(bool enabled)
    {
        if (_listBoxExtentEstimation == enabled) return;
        _listBoxExtentEstimation = enabled;
        AutoEstimateItemExtent = enabled;
    }

    internal void InvalidateListBoxExtentMeasurements()
    {
        if (!UsesListBoxExtentEstimation) return;
        ClearAutomaticMeasurements();
        RecalculateLayout();
    }

    private bool UsesAutomaticEstimation => (AutoEstimateItemExtent || IsHorizontal) && _extentProvider is null && ReferenceEquals(_sparseOverrides, _measuredExtents) && ItemsPanelRoot is not DrawingVirtualizingWrapPanel;
    private int _viewportPublicationDepth;
    private int _layoutVersion, _appliedLayoutVersion;
    private (int Start, int Count, int Items, int Version, double Width, double Height, double Extent, double ItemExtent, object? Index)? _publishedMeasure;
    private bool UsesOrdinaryPanel => ItemsPanelRoot is not null and not IDrawingVirtualizingPanel;
    private bool LayoutIsCurrent => _layout is not null && _layout.ItemCount == GetItemCount() &&
        _appliedLayoutVersion == _layoutVersion && ReferenceEquals(_layoutPanel, ItemsPanelRoot);
    public bool IsVirtualizing => !UsesOrdinaryPanel;

    internal bool TryGetUnboundedVerticalStackExtent(double estimate, out double extent)
    {
        if (ItemsPanelRoot is not (null or DrawingVirtualizingStackPanel) || IsHorizontal ||
            ItemsPanelRoot is DrawingVirtualizingWrapPanel)
        {
            extent = 0;
            return false;
        }

        var count = GetItemCount();
        var spacing = ItemsPanelRoot is DrawingVirtualizingStackPanel stack ? stack.Spacing : 0;
        extent = LayoutIsCurrent && _itemExtent == estimate
            ? TotalExtent
            : count * estimate + Math.Max(0, count - 1) * spacing;
        return true;
    }

    public DrawingVirtualizingItemsControl() => SetRealizationWindow(0, 0);

    public double VerticalOffset => _verticalOffset;
    public double ViewportHeight => _viewportHeight;
    public double ItemExtent => _itemExtent;
    public double TotalExtent => _layout is not null ? _layoutExtent : _sparseIndex is not null ? _sparseIndex.TotalExtent :
        _offsets is not null ? _offsets[_offsets.Length - 1] :
        _itemExtent == 0 ? 0 : GetItemCount() * _itemExtent;
    public event EventHandler? ViewportChanged;

    internal bool TryGetStackScrollState(bool horizontal, out (long ItemsRevision, int LayoutVersion, double Offset) state)
    {
        state = default;
        if (IsDisposed || ItemsPanelRoot is not (null or DrawingVirtualizingStackPanel) || IsHorizontal != horizontal ||
            !LayoutIsCurrent || _updatingViewport || IsUpdatingItems || _appliedLayoutVersion != _layoutVersion) return false;
        state = (_itemsRevision, _layoutVersion, _verticalOffset);
        return true;
    }

    /// <summary>Use a finite, countable source. The offset is clamped to its scrollable range.</summary>
    public void SetViewport(double verticalOffset, double viewportHeight, double itemExtent, int overscan = 1)
    {
        if (AutoEstimateItemExtent && (!_listBoxExtentEstimation || UsesListBoxExtentEstimation))
        { SetSparseViewport(verticalOffset, viewportHeight, itemExtent, _measuredExtents, overscan); return; }
        if (double.IsNaN(verticalOffset) || double.IsInfinity(verticalOffset) || verticalOffset < 0)
            throw new ArgumentOutOfRangeException(nameof(verticalOffset));
        if (double.IsNaN(viewportHeight) || double.IsInfinity(viewportHeight) || viewportHeight < 0)
            throw new ArgumentOutOfRangeException(nameof(viewportHeight));
        if (double.IsNaN(itemExtent) || double.IsInfinity(itemExtent) || itemExtent <= 0)
            throw new ArgumentOutOfRangeException(nameof(itemExtent));
        if (overscan < 0) throw new ArgumentOutOfRangeException(nameof(overscan));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingVirtualizingItemsControl));
        if (_updatingViewport) return;
        if (IsUpdatingItems) { _viewportRefreshPending = true; return; }
        if (LayoutIsCurrent && _appliedLayoutVersion == _layoutVersion && _extentProvider is null && _sparseIndex is null && _itemExtent == itemExtent && _requestedOffset == verticalOffset &&
            _viewportHeight == viewportHeight && _overscan == overscan)
        { if (UsesOrdinaryPanel) UpdateOrdinaryLayout(); return; }
        ApplyViewport(verticalOffset, viewportHeight, itemExtent, null, overscan);
    }

    /// <summary>Use an index-based extent callback; it must remain valid until the next viewport refresh.</summary>
    public void SetVariableViewport(double verticalOffset, double viewportHeight, Func<int, double> itemExtent, int overscan = 1)
    {
        if (itemExtent is null) throw new ArgumentNullException(nameof(itemExtent));
        if (double.IsNaN(verticalOffset) || double.IsInfinity(verticalOffset) || verticalOffset < 0)
            throw new ArgumentOutOfRangeException(nameof(verticalOffset));
        if (double.IsNaN(viewportHeight) || double.IsInfinity(viewportHeight) || viewportHeight < 0)
            throw new ArgumentOutOfRangeException(nameof(viewportHeight));
        if (overscan < 0) throw new ArgumentOutOfRangeException(nameof(overscan));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingVirtualizingItemsControl));
        if (_updatingViewport) return;
        if (IsUpdatingItems) { _viewportRefreshPending = true; return; }
        if (LayoutIsCurrent && _appliedLayoutVersion == _layoutVersion && _sparseIndex is null && ReferenceEquals(_extentProvider, itemExtent) && _requestedOffset == verticalOffset &&
            _viewportHeight == viewportHeight && _overscan == overscan)
        { if (UsesOrdinaryPanel) UpdateOrdinaryLayout(); return; }
        ApplyViewport(verticalOffset, viewportHeight, 0, itemExtent, overscan);
    }

    /// <summary>Use a default extent and only store measured exceptions; refresh after modifying the dictionary.</summary>
    public void SetSparseViewport(double verticalOffset, double viewportHeight, double estimatedItemExtent,
        IReadOnlyDictionary<int, double> itemExtentOverrides, int overscan = 1)
    {
        if (itemExtentOverrides is null) throw new ArgumentNullException(nameof(itemExtentOverrides));
        if (double.IsNaN(verticalOffset) || double.IsInfinity(verticalOffset) || verticalOffset < 0)
            throw new ArgumentOutOfRangeException(nameof(verticalOffset));
        if (double.IsNaN(viewportHeight) || double.IsInfinity(viewportHeight) || viewportHeight < 0)
            throw new ArgumentOutOfRangeException(nameof(viewportHeight));
        if (double.IsNaN(estimatedItemExtent) || double.IsInfinity(estimatedItemExtent) || estimatedItemExtent <= 0)
            throw new ArgumentOutOfRangeException(nameof(estimatedItemExtent));
        if (overscan < 0) throw new ArgumentOutOfRangeException(nameof(overscan));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingVirtualizingItemsControl));
        if (_updatingViewport) return;
        if (IsUpdatingItems) { _viewportRefreshPending = true; return; }
        if (LayoutIsCurrent && _appliedLayoutVersion == _layoutVersion && _sparseIndex is not null && ReferenceEquals(_sparseOverrides, itemExtentOverrides) &&
            _itemExtent == estimatedItemExtent && _requestedOffset == verticalOffset &&
            _viewportHeight == viewportHeight && _overscan == overscan)
        { if (UsesOrdinaryPanel) UpdateOrdinaryLayout(); return; }
        ApplySparseViewport(verticalOffset, viewportHeight, estimatedItemExtent, itemExtentOverrides, overscan);
    }

    /// <summary>Recalculate after a source change, including changes without collection notifications.</summary>
    public void RefreshViewport()
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingVirtualizingItemsControl));
        if (_updatingViewport || IsUpdatingItems) { _viewportRefreshPending = true; return; }
        if (_sparseOverrides is not null)
        {
            ApplySparseViewport(_requestedOffset, _viewportHeight, _itemExtent, _sparseOverrides, _overscan,
                rebuildIndex: true);
            return;
        }
        if (_itemExtent == 0 && _extentProvider is null) return;
        ApplyViewport(_requestedOffset, _viewportHeight, _itemExtent, _extentProvider, _overscan,
            rebuildIndex: true);
    }

    protected override void OnItemsChanged()
    {
        _itemsRevision++;
        if (_updatingViewport) { _viewportRefreshPending = true; return; }
        if (_itemExtent != 0 || _extentProvider is not null || _sparseOverrides is not null) RefreshViewport();
    }

    internal override void BeforeItemsSourceReplacement()
    {
        _preparedSourceChange = null;
        _layoutVersion++;
        ClearAutomaticMeasurements();
    }

    internal override void BeforeItemsSourceChange(NotifyCollectionChangedEventArgs change)
        => PrepareCollectionChange(change, fromSelector: false);

    internal void PrepareSelectorCollectionChange(object? sender, NotifyCollectionChangedEventArgs change)
    {
        if (sender is IEnumerable source && SourceItems is DrawingReadOnlyPresentationItems facade && facade.Wraps(source))
            PrepareCollectionChange(change, fromSelector: true);
    }

    private void PrepareCollectionChange(NotifyCollectionChangedEventArgs change, bool fromSelector)
    {
        // A selector can synchronize its viewport before the same event reaches the
        // row generator through the presentation facade. Rebase only once per event.
        if (ReferenceEquals(_preparedSourceChange, change) && _preparedBySelector != fromSelector)
        {
            _preparedSourceChange = null;
            return;
        }
        _preparedSourceChange = SourceItems is DrawingReadOnlyPresentationItems ? change : null;
        _preparedBySelector = fromSelector;
        _layoutVersion++;
        _measurementGeneration++;
        _pendingMeasurements.Clear();
        if (_measuredExtents.Count == 0) return;
        if (change.Action == NotifyCollectionChangedAction.Reset)
        {
            _measuredExtents.Clear();
            return;
        }

        var measured = _measuredExtents.ToArray();
        _measuredExtents.Clear();
        var count = GetItemCount();
        foreach (var entry in measured)
        {
            var index = DrawingCollectionChangedIndex.Map(change, entry.Key);
            if (index >= 0 && index < count)
                _measuredExtents.Add(index, entry.Value);
        }
    }

    private void ClearAutomaticMeasurements()
    {
        _measuredExtents.Clear();
        _pendingMeasurements.Clear();
        _measurementGeneration++;
    }

    protected override void OnContainersChanged()
    {
        _layoutContainers = null;
        base.OnContainersChanged();
        if (_viewportRefreshPending && !_updatingViewport && !IsUpdatingItems && !IsDisposed)
        { _viewportRefreshPending = false; RefreshViewport(); }
    }

    private void EnsureLayoutCurrent()
    {
        if (!LayoutIsCurrent && !_updatingViewport && !IsUpdatingItems) RefreshViewport();
    }

    public double GetItemOffset(int index)
    {
        var count = GetItemCount();
        if (index < 0 || index > count) throw new ArgumentOutOfRangeException(nameof(index));
        EnsureLayoutCurrent();
        if (index == count) return TotalExtent;
        if (ItemsPanelRoot is not null && _layout is not null) return LogicalItemBounds(index).Top;
        if (_layout is not null) return _layout.GetItemOffset(index);
        return _sparseIndex is not null ? _sparseIndex.GetOffset(index) :
            _offsets is not null ? _offsets[index] : index * _itemExtent;
    }

    /// <summary>Item bounds in content coordinates (physical: x is along the scroll direction of a horizontal panel).</summary>
    public Rect GetItemBounds(int index) => ToPhysical(LogicalItemBounds(index));
    // Main-axis geometry: y runs along the scroll direction, x across it, whatever the panel orientation.
    private Rect LogicalItemBounds(int index)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingVirtualizingItemsControl));
        if (index < 0 || index >= GetItemCount()) throw new ArgumentOutOfRangeException(nameof(index));
        EnsureLayoutCurrent();
        if (UsesOrdinaryPanel)
        {
            UpdateOrdinaryLayout();
            var panelBounds = ItemsPanelRoot!.LayoutRect;
            return ItemContainers[index].LayoutRect.Offset(panelBounds.X, panelBounds.Y + _verticalOffset);
        }
        if (ItemsPanelRoot is IDrawingVirtualizingPanel panel && _layout is not null)
            return ValidateBounds(panel.GetItemBounds(_layout, index));
        if (_layout is not null)
            return new Rect(0, _layout.GetItemOffset(index), _layout.Viewport.Width, _layout.GetItemExtent(index));
        var top = _sparseIndex is not null ? _sparseIndex.GetOffset(index) :
            _offsets is not null ? _offsets[index] : index * _itemExtent;
        var bottom = _sparseIndex is not null ? _sparseIndex.GetOffset(index + 1) :
            _offsets is not null ? _offsets[index + 1] : (index + 1d) * _itemExtent;
        return new Rect(0, top, _viewportWidth, bottom - top);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static Rect ValidateBounds(Rect bounds)
    {
        if (!Finite(bounds.X) || !Finite(bounds.Y) || !Finite(bounds.Width) || !Finite(bounds.Height) ||
            !Finite(bounds.Right) || !Finite(bounds.Bottom) || bounds.X < 0 || bounds.Y < 0 || bounds.Width < 0 || bounds.Height < 0)
            throw new InvalidOperationException("A virtualizing panel must return finite, non-negative content bounds.");
        return bounds;
    }

    protected override void OnItemsPanelChanged()
    {
        if (_observedPanel is not null) _observedPanel.LayoutChanged -= PanelLayoutChanged;
        _observedPanel = ItemsPanelRoot as IDrawingVirtualizingPanel;
        if (_observedPanel is not null) _observedPanel.LayoutChanged += PanelLayoutChanged;
        SyncOrientation();
        _layoutVersion++;
        if (UsesOrdinaryPanel && _itemExtent == 0 && _extentProvider is null && _sparseOverrides is null)
            SetViewport(_requestedOffset, _viewportHeight, 20, _overscan);
        else RecalculateLayout();
        base.OnItemsPanelChanged();
    }
    private void PanelLayoutChanged(object? sender, EventArgs e)
    { if (IsDisposed || !ReferenceEquals(sender, ItemsPanelRoot)) return; SyncOrientation(); _layoutVersion++; RecalculateLayout(); }
    private void RecalculateLayout()
    {
        if (IsDisposed) return;
        if (_updatingViewport || IsUpdatingItems) { _viewportRefreshPending = true; return; }
        // Width/spacing changes do not invalidate an otherwise unchanged height index.
        if (_sparseOverrides is not null)
            ApplySparseViewport(_requestedOffset, _viewportHeight, _itemExtent, _sparseOverrides, _overscan);
        else if (_itemExtent != 0 || _extentProvider is not null)
            ApplyViewport(_requestedOffset, _viewportHeight, _itemExtent, _extentProvider, _overscan);
    }

    private double ApplyLayout(double requestedOffset, double viewportHeight, int count, Func<int, double> itemOffset,
        int overscan, Func<double, DrawingItemRange> defaultRange)
    {
        var previousLayout = _layout;
        var previousPanel = _layoutPanel;
        var previousExtent = _layoutExtent;
        _updatingViewport = true;
        try
        {
            var viewport = new Size(_viewportWidth, viewportHeight);
            var initial = new DrawingItemsLayoutContext(count, viewport, requestedOffset, overscan, itemOffset,
                hasStableOffsets: !UsesOrdinaryPanel);
            var panel = ItemsPanelRoot as IDrawingVirtualizingPanel;
            var total = UsesOrdinaryPanel ? 0 : panel?.GetTotalExtent(initial) ?? itemOffset(count);
            if (!Finite(total) || total < 0) throw new InvalidOperationException("The panel scroll extent must be finite and non-negative.");
            var offset = Math.Min(requestedOffset, Math.Max(0, total - viewportHeight));
            var context = new DrawingItemsLayoutContext(count, viewport, offset, overscan, itemOffset,
                hasStableOffsets: !UsesOrdinaryPanel);
            var range = UsesOrdinaryPanel ? new DrawingItemRange(0, count) : panel?.GetRealizationRange(context) ?? defaultRange(offset);
            if ((long)range.Start + range.Count > count)
                throw new InvalidOperationException("The panel realization range exceeds the item source.");
            if (panel is not null)
                for (var index = range.Start; index < range.Start + range.Count; index++) ValidateBounds(panel.GetItemBounds(context, index));
            _layout = context; _layoutPanel = ItemsPanelRoot; _layoutExtent = total;
            SetRealizationWindow(range.Start, UsesOrdinaryPanel ? int.MaxValue : range.Count);
            if (UsesOrdinaryPanel)
            {
                total = LayoutOrdinaryPanel(viewport, requestedOffset);
                offset = Math.Min(requestedOffset, Math.Max(0, total - viewportHeight));
                _layout = new DrawingItemsLayoutContext(count, viewport, offset, overscan, itemOffset);
                _layoutExtent = total;
            }
            return offset;
        }
        catch { _layout = previousLayout; _layoutPanel = previousPanel; _layoutExtent = previousExtent; throw; }
        finally { _updatingViewport = false; }
    }

    private double LayoutOrdinaryPanel(Size viewport, double requestedOffset)
    {
        var panel = ItemsPanelRoot!;
        panel.Measure(viewport.Width, double.PositiveInfinity);
        var total = panel.DesiredSize.Height;
        if (!Finite(total) || total < 0) throw new InvalidOperationException("An ordinary panel must measure a finite scroll extent.");
        var offset = Math.Min(requestedOffset, Math.Max(0, total - viewport.Height));
        panel.Arrange(new Rect(0, -offset, viewport.Width, Math.Max(total, viewport.Height)));
        return total;
    }
    private void UpdateOrdinaryLayout()
    {
        if (_updatingViewport || IsUpdatingItems || !UsesOrdinaryPanel || _layout is null) return;
        // Color/selection repaint and bounds queries do not invalidate panel geometry.
        // Reuse measured rows until a child/panel invalidates layout or its frame changes.
        if (ItemsPanelRoot is DrawingElement cached &&
            cached.IsLayoutValidFor(new Rect(0, -_verticalOffset, _viewportWidth, Math.Max(_layoutExtent, _viewportHeight)))) return;
        using var update = BeginSceneUpdate();
        _updatingViewport = true;
        try
        {
            var previous = _layoutExtent;
            var previousOffset = _verticalOffset;
            _layoutExtent = LayoutOrdinaryPanel(new Size(_viewportWidth, _viewportHeight), _requestedOffset);
            _verticalOffset = Math.Min(_requestedOffset, Math.Max(0, _layoutExtent - _viewportHeight));
            if (previous != _layoutExtent || previousOffset != _verticalOffset) ViewportChanged?.Invoke(this, EventArgs.Empty);
        }
        finally { _updatingViewport = false; }
        if (_viewportRefreshPending && !IsDisposed)
        { _viewportRefreshPending = false; RefreshViewport(); }
    }

    private void ApplySparseViewport(double requestedOffset, double viewportHeight, double estimatedItemExtent,
        IReadOnlyDictionary<int, double> overrides, int overscan, bool rebuildIndex = false)
    {
        using var update = BeginSceneUpdate();
        var count = GetItemCount();
        var automatic = ReferenceEquals(overrides, _measuredExtents);
        var generation = _measurementGeneration;
        DrawingSparseItemExtentIndex index;
        if (automatic)
        {
            var previous = ReferenceEquals(_sparseOverrides, overrides) && _itemExtent == estimatedItemExtent &&
                _sparseIndex?.Count == count && _indexedMeasurementGeneration == generation
                ? _sparseIndex as DrawingMeasuredItemExtentIndex : null;
            if (previous is not null) index = previous.WithMeasurements(_pendingMeasurements, ignoreStaleIndexes: true);
            else
            {
                using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Virtual.Estimate.Rebase", nameof(DrawingVirtualizingItemsControl));
                index = new DrawingMeasuredItemExtentIndex(count, estimatedItemExtent)
                    .WithMeasurements(_measuredExtents, ignoreStaleIndexes: true);
            }
        }
        else index = !rebuildIndex && ReferenceEquals(_sparseOverrides, overrides) &&
            _sparseIndex?.Count == count && _itemExtent == estimatedItemExtent
            ? _sparseIndex : new DrawingSparseItemExtentIndex(count, estimatedItemExtent, overrides);
        if (UsesListBoxExtentEstimation && requestedOffset > 0 && requestedOffset == _requestedOffset &&
            _sparseIndex is { } oldIndex && oldIndex.Count == count && count > 0 && !ReferenceEquals(index, oldIndex))
        {
            var spacing = ItemsPanelRoot is DrawingVirtualizingStackPanel stack ? stack.Spacing : 0;
            var low = 0;
            var high = count - 1;
            while (low < high)
            {
                var middle = low + (high - low + 1) / 2;
                if (oldIndex.GetOffset(middle) + middle * spacing <= _verticalOffset) low = middle;
                else high = middle - 1;
            }
            var start = index.GetOffset(low);
            var innerOffset = _verticalOffset - (oldIndex.GetOffset(low) + low * spacing);
            requestedOffset = start + low * spacing + Math.Min(innerOffset, index.GetOffset(low + 1) - start + spacing);
        }
        var offset = ApplyLayout(requestedOffset, viewportHeight, count, index.GetOffset, overscan, value =>
        {
            index.FindViewportBounds(value, value + viewportHeight, out var first, out var last);
            var start = Math.Max(0, first - overscan);
            var end = (int)Math.Min(count, (long)last + overscan);
            return new DrawingItemRange(start, end - start);
        });
        _requestedOffset = requestedOffset;
        _viewportHeight = viewportHeight;
        _itemExtent = estimatedItemExtent;
        _extentProvider = null;
        _offsets = null;
        _sparseOverrides = overrides;
        _sparseIndex = index;
        _overscan = overscan;
        _verticalOffset = offset;
        // Only commit pending measurements after realization succeeds. Old layout
        // contexts keep their immutable index if a factory/bounds callback fails.
        if (automatic)
        { _indexedMeasurementGeneration = generation; _pendingMeasurements.Clear(); }
        // An explicit refresh used to rebuild the sparse snapshot and thereby
        // invalidate measurement. Preserve that contract without sorting it again.
        if (automatic && rebuildIndex) _publishedMeasure = null;
        PublishViewport();
    }

    private void ApplyViewport(double requestedOffset, double viewportHeight, double itemExtent,
        Func<int, double>? extentProvider, int overscan, bool rebuildIndex = false)
    {
        using var update = BeginSceneUpdate();
        var count = GetItemCount();
        var ordinaryPanel = UsesOrdinaryPanel;
        double[]? offsets = null;
        if (extentProvider is not null && !ordinaryPanel)
        {
            if (count == int.MaxValue)
                throw new InvalidOperationException("A variable-extent source has too many items to index.");
            offsets = !rebuildIndex && ReferenceEquals(extentProvider, _extentProvider) &&
                _offsets?.Length == count + 1 ? _offsets : null;
            if (offsets is null)
            {
                offsets = new double[count + 1];
                for (var index = 0; index < count; index++)
                {
                    var extent = extentProvider(index);
                    if (double.IsNaN(extent) || double.IsInfinity(extent) || extent <= 0)
                        throw new InvalidOperationException("Each item extent must be finite and positive.");
                    offsets[index + 1] = offsets[index] + extent;
                    if (double.IsInfinity(offsets[index + 1]))
                        throw new InvalidOperationException("The total item extent must be finite.");
                }
            }
        }
        var total = offsets is null ? count * itemExtent : offsets[count];
        if (!ordinaryPanel && double.IsInfinity(total)) throw new InvalidOperationException("The total item extent must be finite.");
        var offset = ApplyLayout(requestedOffset, viewportHeight, count,
            value => ordinaryPanel ? 0 : offsets is null ? value * itemExtent : offsets[value], overscan, value =>
        {
            var first = offsets is null ? (int)Math.Min(count, Math.Floor(value / itemExtent)) :
                Math.Min(count, UpperBound(offsets, value) - 1);
            var last = offsets is null ? (int)Math.Min(count, Math.Ceiling((value + viewportHeight) / itemExtent)) :
                Math.Min(count, LowerBound(offsets, value + viewportHeight));
            var start = Math.Max(0, first - overscan);
            var end = (int)Math.Min(count, (long)last + overscan);
            return new DrawingItemRange(start, end - start);
        });
        _requestedOffset = requestedOffset;
        _viewportHeight = viewportHeight;
        _itemExtent = itemExtent;
        _extentProvider = extentProvider;
        _offsets = offsets;
        _sparseOverrides = null;
        _sparseIndex = null;
        _overscan = overscan;
        _verticalOffset = offset;
        PublishViewport();
    }

    private void PublishViewport()
    {
        if (IsDisposed) return;
        if (++_viewportPublicationDepth > 16)
        {
            _viewportPublicationDepth--;
            throw new InvalidOperationException("The item viewport did not settle after 16 updates.");
        }
        try
        {
            _appliedLayoutVersion = _layoutVersion;
            if (_viewportRefreshPending)
            { _viewportRefreshPending = false; RefreshViewport(); return; }
            var measure = (RealizationStart, ItemContainers.Count, GetItemCount(), _layoutVersion,
                _viewportWidth, _viewportHeight, TotalExtent, _itemExtent, (object?)_sparseIndex ?? _offsets);
            if (UsesOrdinaryPanel || _publishedMeasure != measure)
            {
                _publishedMeasure = measure;
                // A grid can probe several finite widths within one measure.
                // This pass already consumes the new viewport and its children;
                // invalidating that same pass prevents its ancestors ever caching
                // a valid measurement. External/source invalidations still apply.
                if (!_measuringViewport) InvalidateMeasure();
            }
            else if (!_measuringViewport) InvalidateArrange();
            ViewportChanged?.Invoke(this, EventArgs.Empty);
        }
        finally { _viewportPublicationDepth--; }
    }

    private static int LowerBound(double[] values, double target)
    {
        var low = 0; var high = values.Length;
        while (low < high) { var middle = low + (high - low) / 2;
            if (values[middle] < target) low = middle + 1; else high = middle; }
        return low;
    }

    private static int UpperBound(double[] values, double target)
    {
        var low = 0; var high = values.Length;
        while (low < high) { var middle = low + (high - low) / 2;
            if (values[middle] <= target) low = middle + 1; else high = middle; }
        return low;
    }

    private int GetItemCount() => SourceItems switch
    {
        null => 0,
        ICollection collection => collection.Count,
        _ => throw new InvalidOperationException("Viewport realization requires an ICollection item source with a stable Count.")
    };

    protected override Size MeasureOverride(Size constraint)
    {
        // Tree notifications can synchronously measure while panels/containers are being moved.
        // Never combine those transient children with a previous panel's height index.
        if (_updatingViewport || IsUpdatingItems || _layingOut) return DesiredSize;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Virtual.Measure", nameof(DrawingVirtualizingItemsControl));
        _layingOut = true; _measuringViewport = true;
        try
        {
            var horizontal = IsHorizontal;
            // Logical constraints: "width" is across the scroll direction, "height" along it.
            var crossConstraint = horizontal ? constraint.Height : constraint.Width;
            UpdateViewportWidth(crossConstraint);
            EnsureLayoutCurrent();
            if (UsesOrdinaryPanel)
            {
                UpdateOrdinaryLayout();
                var panelSize = ItemsPanelRoot!.DesiredSize;
                return new Size(Math.Min(constraint.Width, panelSize.Width),
                    double.IsPositiveInfinity(constraint.Height) ? panelSize.Height : Math.Min(constraint.Height, _viewportHeight));
            }
            double width = 0;
            var layout = _layout;
            var start = RealizationStart;
            var measurementGeneration = _measurementGeneration;
            var children = _layoutContainers ??= ItemContainers.ToArray();
            for (var index = 0; index < children.Length; index++)
            {
                if (!ReferenceEquals(layout, _layout) || start != RealizationStart || IsUpdatingItems) break;
                var child = children[index];
                var bounds = LogicalItemBounds(start + index);
                var widthConstraint = ItemsPanelRoot is IDrawingVirtualizingPanel && !double.IsInfinity(crossConstraint)
                    ? bounds.Width : crossConstraint;
                var heightConstraint = UsesAutomaticEstimation ? double.PositiveInfinity : bounds.Height;
                if (horizontal) child.Measure(heightConstraint, widthConstraint); else child.Measure(widthConstraint, heightConstraint);
                // User measurement code can replace the source and retire this
                // child synchronously. Do not publish its height into the new source.
                if (!ReferenceEquals(layout, _layout) || start != RealizationStart || IsUpdatingItems ||
                    measurementGeneration != _measurementGeneration || child.IsDisposed) break;
                var along = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
                if (UsesAutomaticEstimation && Finite(along) && along > 0 && Math.Abs(along - bounds.Height) > .1)
                {
                    _measuredExtents[start + index] = along;
                    _pendingMeasurements[start + index] = along;
                    _viewportRefreshPending = true;
                }
                width = Math.Max(width, horizontal ? child.DesiredSize.Height : child.DesiredSize.Width);
            }
            return horizontal
                ? new Size(Math.Min(constraint.Width, _viewportHeight), Math.Min(constraint.Height, width))
                : new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, _viewportHeight));
        }
        finally
        {
            _layingOut = false; _measuringViewport = false;
            if (_viewportRefreshPending && (AutoEstimateItemExtent || IsHorizontal) && !_updatingViewport && !IsUpdatingItems)
            { _viewportRefreshPending = false; RefreshViewport(); }
        }
    }

    protected override void ArrangeOverride(Size size)
    {
        if (_updatingViewport || IsUpdatingItems || _layingOut) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Virtual.Arrange", nameof(DrawingVirtualizingItemsControl));
        _layingOut = true;
        try
        {
            UpdateViewportWidth(IsHorizontal ? size.Height : size.Width);
            EnsureLayoutCurrent();
            if (UsesOrdinaryPanel) { UpdateOrdinaryLayout(); return; }
            ItemsPanelRoot?.Arrange(new Rect(size));
            var layout = _layout;
            var start = RealizationStart;
            var children = _layoutContainers ??= ItemContainers.ToArray();
            for (var i = 0; i < children.Length; i++)
            {
                if (!ReferenceEquals(layout, _layout) || start != RealizationStart || IsUpdatingItems) break;
                var child = children[i];
                var bounds = LogicalItemBounds(start + i);
                // Arrange already checks whether a valid unbounded measure fits
                // this finite slot. Forcing Measure here makes automatic estimates
                // alternate infinity/finite constraints on every window crossing.
                if (!ReferenceEquals(layout, _layout) || start != RealizationStart || child.IsDisposed) break;
                child.Arrange(ToPhysical(bounds.Offset(0, -_verticalOffset)));
            }
        }
        finally { _layingOut = false; }
    }
    private void UpdateViewportWidth(double width)
    {
        if (!Finite(width) || width == _viewportWidth || _updatingViewport) return;
        _viewportWidth = width; _layoutVersion++;
        if (UsesListBoxExtentEstimation) ClearAutomaticMeasurements();
        RecalculateLayout();
    }
    protected override void OnDispose()
    {
        if (_observedPanel is not null) _observedPanel.LayoutChanged -= PanelLayoutChanged;
        _observedPanel = null; _layout = null; _layoutPanel = null;
        _extentProvider = null; _sparseOverrides = null; _sparseIndex = null; _offsets = null;
        ClearAutomaticMeasurements();
        _layoutContainers = null;
        base.OnDispose();
    }
}
