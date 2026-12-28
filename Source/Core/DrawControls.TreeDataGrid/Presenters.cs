using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Virtualized layout only. Every realized child is a themed, templated control.</summary>
public abstract class DrawingTreeDataGridPresenterBase<TItem> : DrawingPanel, IDrawingChildIndexProvider
{
    public static readonly BindableProperty<DrawingTreeDataGridPresenterBase<TItem>, IReadOnlyList<TItem>?> ItemsProperty = BindableProperty<DrawingTreeDataGridPresenterBase<TItem>, IReadOnlyList<TItem>?>.Create(nameof(Items), null, options: BindablePropertyOptions.AffectsMeasure);
    public IReadOnlyList<TItem>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridPresenterBase<TItem>, DrawingControlTheme?> ItemContainerThemeProperty = BindableProperty<DrawingTreeDataGridPresenterBase<TItem>, DrawingControlTheme?>.Create(nameof(ItemContainerTheme), null, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingControlTheme? ItemContainerTheme { get => GetValue(ItemContainerThemeProperty); set => SetValue(ItemContainerThemeProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridPresenterBase<TItem>, DrawingTreeDataGridElementFactory> ElementFactoryProperty = BindableProperty<DrawingTreeDataGridPresenterBase<TItem>, DrawingTreeDataGridElementFactory>.Create(nameof(ElementFactory), new DrawingTreeDataGridElementFactory(), validateValue: static (_, value) => value is not null);
    public DrawingTreeDataGridElementFactory ElementFactory { get => GetValue(ElementFactoryProperty); set => SetValue(ElementFactoryProperty, value); }

    protected readonly object OwnerDefaults = new();
    protected void Default(BindableProperty property, object? value) => SetValueFromProvider(property, value, BindableValuePriority.Localization, OwnerDefaults);
    protected readonly SortedDictionary<int, DrawingControl> Realized = new();
    protected bool Updating;
    private bool _pendingSynchronization;
    private bool _pendingDataChanged;
    private bool _containersChanged;
    private readonly object _containerThemeDefaults = new();
    protected abstract void SynchronizeItems();
    protected void ApplyContainerTheme(DrawingControl control)
    {
        if (ItemContainerTheme is { } theme)
            control.SetValueFromProvider(ThemeProperty, theme, BindableValuePriority.Localization, _containerThemeDefaults);
        else
            control.ClearValueFromProvider(ThemeProperty, _containerThemeDefaults);
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ItemContainerThemeProperty || property == ElementFactoryProperty)
        {
            _containersChanged = true;
            if (Updating)
                RequestSynchronize();
            else
                SynchronizeItems();
        }
    }

    private int _synchronizationDepth;
    protected bool BeginSynchronize(bool dataChanged)
    {
        if (Updating)
        {
            _pendingSynchronization = true;
            _pendingDataChanged |= dataChanged;
            return false;
        }

        if (_synchronizationDepth >= 8)
            throw new InvalidOperationException("The presenter source keeps changing during realization.");
        _synchronizationDepth++;
        _pendingSynchronization = false;
        _pendingDataChanged = false;
        Updating = true;
        if (_containersChanged)
        {
            _containersChanged = false;
            try
            {
                ClearRealization();
            }
            catch
            {
                Updating = false;
                _synchronizationDepth--;
                throw;
            }
        }

        return true;
    }

    protected void RequestSynchronize()
    {
        _pendingSynchronization = true;
        _pendingDataChanged = true;
    }

    protected void EndSynchronize(Action<bool> retry)
    {
        Updating = false;
        try
        {
            if (_pendingSynchronization && !IsDisposed)
                retry(_pendingDataChanged);
        }
        finally
        {
            _synchronizationDepth--;
        }
    }

    public IEnumerable<DrawingControl> GetRealizedElements() => Realized.Values.ToArray();
    public DrawingControl? TryGetElement(int index) => Realized.TryGetValue(index, out var control) ? control : null;
    public virtual DrawingControl? BringIntoView(int index, Rect? rect = null) => TryGetElement(index);
    public event EventHandler<DrawingTreeDataGridChildIndexChangedEventArgs>? ChildIndexChanged;
    public int GetChildIndex(IDrawingElement child)
    {
        foreach (var pair in Realized)
            if (ReferenceEquals(pair.Value, child))
                return pair.Key;
        return -1;
    }

    public bool TryGetTotalCount(out int count)
    {
        count = Items?.Count ?? 0;
        return Items is not null;
    }

    public event EventHandler? ContentsChanged;
    protected void NotifyChildIndexes()
    {
        ChildIndexChanged?.Invoke(this, new(null, -1));
        ContentsChanged?.Invoke(this, EventArgs.Empty);
    }

    public virtual void ClearRealization() => ClearRealization(recycle: false);

    protected void ClearRealization(bool recycle)
    {
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        var controls = Realized.Values.ToArray();
        Realized.Clear();
        if (controls.Length > 0)
            NotifyChildIndexes();
        var cleanup = new TreeGridCleanup();
        foreach (var control in controls)
        {
            cleanup.Run(() => ClearControl(control));
            cleanup.Run(() => Children.Remove(control));
            if (recycle) cleanup.Run(() => Recycle(control));
            else cleanup.Dispose(control);
        }

        cleanup.ThrowIfAny();
    }

    protected virtual void ClearControl(DrawingControl control)
    {
    }

    protected void RemoveExcept(HashSet<int> desired)
    {
        foreach (var index in Realized.Keys.Where(index => !desired.Contains(index)).ToArray())
        {
            if (!Realized.TryGetValue(index, out var control))
                continue;
            Realized.Remove(index);
            ClearControl(control);
            Children.Remove(control);
            Recycle(control);
        }
    }

    protected virtual void Recycle(DrawingControl control) => control.Dispose();
    protected override void OnDispose()
    {
        var cleanup = new TreeGridCleanup();
        cleanup.Run(ClearRealization);
        cleanup.Run(base.OnDispose);
        cleanup.ThrowIfAny();
    }
}

public abstract class DrawingTreeDataGridColumnarPresenterBase<TItem> : DrawingTreeDataGridPresenterBase<TItem>
{
    public static readonly BindableProperty<DrawingTreeDataGridColumnarPresenterBase<TItem>, int> FrozenColumnCountProperty = BindableProperty<DrawingTreeDataGridColumnarPresenterBase<TItem>, int>.Create(nameof(FrozenColumnCount), 0, validateValue: static (_, value) => value >= 0, options: BindablePropertyOptions.AffectsArrange);
    public int FrozenColumnCount { get => GetValue(FrozenColumnCountProperty); set => SetValue(FrozenColumnCountProperty, value); }
}

public class DrawingTreeDataGridRowsPresenter : DrawingTreeDataGridPresenterBase<IDrawingTreeDataGridRowModel>, IDrawingSpatialViewport, IDrawingTableScrollViewport
{
    protected override void SynchronizeItems() => Synchronize();
    public static readonly BindableProperty<DrawingTreeDataGridRowsPresenter, double> EstimatedRowHeightProperty = BindableProperty<DrawingTreeDataGridRowsPresenter, double>.Create(nameof(EstimatedRowHeight), 32d, validateValue: static (_, value) => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Virtualization estimate for rows without a fixed height whose templates have not been measured.</summary>
    public double EstimatedRowHeight { get => GetValue(EstimatedRowHeightProperty); set => SetValue(EstimatedRowHeightProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridRowsPresenter, int> OverscanProperty = BindableProperty<DrawingTreeDataGridRowsPresenter, int>.Create(nameof(Overscan), 2, validateValue: static (_, value) => value >= 0 && value <= 100, options: BindablePropertyOptions.AffectsMeasure);
    public int Overscan { get => GetValue(OverscanProperty); set => SetValue(OverscanProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridRowsPresenter, DrawingTreeDataGridColumns?> ColumnsProperty = BindableProperty<DrawingTreeDataGridRowsPresenter, DrawingTreeDataGridColumns?>.Create(nameof(Columns), null);
    public DrawingTreeDataGridColumns? Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public Size Extent { get; private set; }
    public Rect Viewport { get; private set; }
    internal DrawingTreeDataGrid? Owner { get; private set; }

    bool IDrawingTableScrollViewport.TryGetTableScrollState(DrawingScrollViewer viewer, out DrawingTableScrollState state)
    {
        state = default;
        return GetType() == typeof(DrawingTreeDataGridRowsPresenter) && !IsDisposed &&
            Owner is { } owner && owner.TryGetTableScrollState(this, viewer, out state);
    }

    double IDrawingTableScrollViewport.GetEditingColumnOffset(double offset, double viewportWidth) =>
        Owner is { EditingCell: { } editing } owner ? owner.ColumnOffsetIntoView(editing.ColumnIndex, offset, viewportWidth) : offset;

    private readonly TreeGridHeights _heights = new();
    private readonly Stack<DrawingTreeDataGridRow> _pool = new();
    private DrawingTreeDataGridSource? _source;
    private long _version = -1;
    private double _estimate;
    private bool _externalViewport;
    internal void Attach(DrawingTreeDataGrid owner)
    {
        if (Owner is not null && !ReferenceEquals(Owner, owner))
            throw new InvalidOperationException("Presenter already has an owner.");
        Owner = owner;
        Default(ElementFactoryProperty, owner.ElementFactory);
        Synchronize();
    }

    internal void Detach()
    {
        Owner = null;
        _source = null;
        _version = -1;
        _externalViewport = false;
        Viewport = default;
        ClearRealization();
    }

    public void SetViewport(Rect viewport)
    {
        _externalViewport = true;
        SetViewportCore(viewport);
    }

    private void SetViewportCore(Rect viewport)
    {
        if (viewport.X < 0 || viewport.Y < 0 || viewport.Width < 0 || viewport.Height < 0 || double.IsNaN(viewport.X + viewport.Y + viewport.Width + viewport.Height) || double.IsInfinity(viewport.X + viewport.Y + viewport.Width + viewport.Height))
            throw new ArgumentOutOfRangeException(nameof(viewport));
        if (Viewport == viewport)
            return;
        using var timing = RenderPerformanceDiagnostics.Begin("TreeDataGrid.Viewport", nameof(DrawingTreeDataGridRowsPresenter));
        using var damage = VisualRoot is DrawingScene scene ? scene.BeginDamageUpdate(this) : null;
        var columnsMoved = Viewport.X != viewport.X || Viewport.Width != viewport.Width;
        Viewport = viewport;
        Synchronize(dataChanged: false, verticalOnly: !columnsMoved);
        if (columnsMoved)
            Owner?.ColumnHeadersPresenter?.Synchronize(false);
        if (columnsMoved)
        {
            // The realized column set can stay identical during horizontal scrolling.
            // Its cells and headers still need new positions inside unchanged row slots.
            foreach (var row in Realized.Values.OfType<DrawingTreeDataGridRow>())
                row.CellsPresenter?.InvalidateArrange();
            Owner?.ColumnHeadersPresenter?.InvalidateArrange();
        }
        InvalidateArrange();
    }

    public void Synchronize(bool dataChanged = true) => Synchronize(dataChanged, verticalOnly: false);

    private void Synchronize(bool dataChanged, bool verticalOnly)
    {
        if (IsDisposed || Owner is not { } owner || !BeginSynchronize(dataChanged))
            return;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = DrawingStyles.BeginUpdate();
            var source = owner.ActiveSource;
            if (source is null)
                return;
            var revision = source.Version;
            bool Current() => !IsDisposed && ReferenceEquals(Owner, owner) && ReferenceEquals(owner.ActiveSource, source) && source.Version == revision;
            Default(ColumnsProperty, source.Columns);
            Default(ItemsProperty, source.Rows);
            var reset = !ReferenceEquals(_source, source) || _version != source.Version || _estimate != EstimatedRowHeight;
            if (reset)
            {
                _source = source;
                _version = source.Version;
                _estimate = EstimatedRowHeight;
                _heights.Reset(source.Rows.Count, _estimate);
                foreach (var pair in source.HeightOverrides)
                    if (pair.Value.IsAbsolute && source.ModelIndexToRowIndex(pair.Key)is var index && index >= 0)
                        _heights.Set(index, Math.Max(1, pair.Value.Value));
            }

            owner.ColumnLayout.Update(source.Columns, Viewport.Width, owner.ConfiguredFrozenColumnCount);
            if (!Current())
            {
                RequestSynchronize();
                return;
            }

            var desired = new HashSet<int>();
            var count = source.Rows.Count;
            if (count > 0 && Viewport.Height > 0 && Viewport.Width > 0)
            {
                var first = Math.Max(0, _heights.Find(Viewport.Y) - Overscan);
                var last = Math.Min(count, _heights.Find(Viewport.Bottom) + 1 + Overscan);
                for (var i = first; i < last; i++)
                    desired.Add(i);
                // Grid probes star tracks at the full budget before resolving the header.
                // Retain a small window across those probes so a row is not mounted and
                // immediately removed during every measurement of the same viewport.
                foreach (var index in Realized.Keys)
                    if (index >= Math.Max(0, first - Overscan) && index < Math.Min(count, last + Overscan))
                        desired.Add(index);
            }

            if (owner.DraggedRowIndex is var dragged && dragged >= 0 && dragged < count)
                desired.Add(dragged);
            if (owner.EditingRowIndex is var editing && editing >= 0 && editing < count)
                desired.Add(editing);
            if (reset)
            {
                var previous = Realized.Values.OfType<DrawingTreeDataGridRow>().ToArray();
                Realized.Clear();
                foreach (var row in previous)
                {
                    if (!Current())
                    {
                        RequestSynchronize();
                        row.Clear();
                        Children.Remove(row);
                        Recycle(row);
                        continue;
                    }

                    var target = row.RowModel is { } old ? source.ModelIndexToRowIndex(old.ModelIndexPath) : -1;
                    if (target >= 0 && DrawingTreeDataGridSelectionModel.SameModel(source.Rows[target].Model, row.Model) && !Realized.ContainsKey(target))
                        Realized.Add(target, row);
                    else
                    {
                        row.Clear();
                        Children.Remove(row);
                        Recycle(row);
                    }
                }
            }

            // A viewport-only change can reuse a leaving row at its existing visual
            // position in the tree. Rows with live input or a custom container
            // take the usual detach-and-recycle path.
            var recyclable = verticalOnly && !reset && !dataChanged && owner.RowTheme is null &&
                owner.CellTheme is null && !owner.PreferCellTemplates && ItemContainerTheme is null &&
                ElementFactory.GetType() == typeof(DrawingTreeDataGridElementFactory) &&
                DrawingTree.GetVisualTreeRoot(owner) is DrawingScene scene && scene.AllowsNativeViewportScroll() &&
                !scene.HasMountedNativeHosts && scene.GetRenderFeature<IDrawingNativeTablePresentationFeature>()?.RequiresRealizedCellElements != true
                ? new Queue<int>(Realized.Keys.Where(index => !desired.Contains(index)
                    && !scene.IsMouseOver(Realized[index]) && !DrawingFocus.IsFocusWithin(Realized[index])))
                : null;
            if (recyclable is null)
                RemoveExcept(desired);
            var reusedSlot = false;
            foreach (var index in desired.OrderBy(index => index))
            {
                if (!Current())
                {
                    RequestSynchronize();
                    break;
                }

                var model = source.Rows[index];
                if (Realized.TryGetValue(index, out var existing))
                {
                    var row = (DrawingTreeDataGridRow)existing;
                    if (row.RowModel?.ModelIndexPath != model.ModelIndexPath || !ReferenceEquals(row.Model, model.Model))
                    {
                        row.Clear();
                        row.Prepare(owner, model, index);
                    }
                    else if (reset || dataChanged)
                        row.RefreshRow(model, index);
                    else if (!verticalOnly)
                        row.CellsPresenter?.Synchronize(false);
                }
                else
                {
                    DrawingTreeDataGridRow? slot = null;
                    while (recyclable is { Count: > 0 } && slot is null)
                    {
                        var previousIndex = recyclable.Dequeue();
                        if (!Realized.TryGetValue(previousIndex, out var previous) || previous.IsDisposed)
                            continue;
                        Realized.Remove(previousIndex);
                        slot = (DrawingTreeDataGridRow)previous;
                    }

                    var row = slot ?? (_pool.Count > 0 ? _pool.Pop() : ElementFactory.CreateRow());
                    try
                    {
                        if (slot is not null)
                            row.Clear(recycleViewportCells: true);
                        if (!Current() || row.IsDisposed)
                        {
                            Children.Remove(row);
                            row.Dispose();
                            RequestSynchronize();
                            break;
                        }
                        ApplyContainerTheme(row);
                        row.Prepare(owner, model, index);
                        if (!Current())
                        {
                            Children.Remove(row);
                            row.Dispose();
                            RequestSynchronize();
                            break;
                        }

                        Realized.Add(index, row);
                        if (slot is null)
                            Children.Add(row);
                        else
                        {
                            reusedSlot = true;
                            row.InvalidateVisual();
                        }
                    }
                    catch
                    {
                        Realized.Remove(index);
                        Children.Remove(row);
                        row.Dispose();
                        throw;
                    }
                }
            }

            if (recyclable is not null && Current())
                RemoveExcept(desired);

            Extent = new(owner.ColumnLayout.Extent, _heights.Top(count));
            if (reset || dataChanged || reusedSlot)
                NotifyChildIndexes();
            if (reset || dataChanged)
                InvalidateMeasure();
        }
        finally
        {
            EndSynchronize(changed => Synchronize(changed));
        }
    }

    internal void SynchronizeSelection()
    {
        foreach (var row in Realized.Values.OfType<DrawingTreeDataGridRow>())
            row.SynchronizeSelection();
    }

    protected override void ClearControl(DrawingControl control) => ((DrawingTreeDataGridRow)control).Clear();
    protected override void Recycle(DrawingControl control)
    {
        if (_pool.Count < 32)
            _pool.Push((DrawingTreeDataGridRow)control);
        else
            control.Dispose();
    }

    public override void ClearRealization()
    {
        base.ClearRealization();
        while (_pool.Count > 0)
            _pool.Pop().Dispose();
    }

    internal Rect BoundsForRow(int index) => new(0, _heights.Top(index), Extent.Width, _heights.Height(index));
    public override DrawingControl? BringIntoView(int index, Rect? rect = null)
    {
        if (Owner is not { } owner || owner.ActiveSource is not { } source || index < 0 || index >= source.Rows.Count)
            return null;
        var version = source.Version;
        Rect Request()
        {
            var bounds = BoundsForRow(index);
            return rect is { } part ? new Rect(part.X, bounds.Y + part.Y, part.Width, part.Height) : new Rect(Viewport.X, bounds.Y, Viewport.Width, bounds.Height);
        }

        bool Visible(double start, double length, double offset, double viewport) => length > viewport ? Math.Abs(start - offset) < .5 : start >= offset - .5 && start + length <= offset + viewport + .5;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (!ReferenceEquals(Owner, owner) || !ReferenceEquals(owner.ActiveSource, source) || source.Version != version)
                return null;
            owner.Scroll?.BringIntoView(Request());
            Synchronize(false);
            UpdateLayout();
            if (!ReferenceEquals(owner.ActiveSource, source) || source.Version != version)
                return null;
            var measured = Request();
            if (owner.Scroll is null || Visible(measured.Y, measured.Height, Viewport.Y, Viewport.Height) && (rect is null || Visible(measured.X, measured.Width, Viewport.X, Viewport.Width)))
                return TryGetElement(index);
        }

        return null;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!_externalViewport && !double.IsInfinity(constraint.Width) && !double.IsInfinity(constraint.Height))
            SetViewportCore(new Rect(0, 0, constraint.Width, constraint.Height));
        var changed = false;
        foreach (var pair in Realized.ToArray())
        {
            var height = (pair.Value as DrawingTreeDataGridRow)?.RowModel?.Height ?? GridLength.Auto;
            var requestedHeight = height.IsAbsolute ? Math.Max(1, height.Value) : 1;
            pair.Value.Measure(Math.Max(0, Viewport.Width), height.IsAbsolute ? requestedHeight : double.PositiveInfinity);
            // An explicit row height defines the slot even when the template's content is smaller.
            changed |= _heights.Set(pair.Key, Math.Max(requestedHeight, pair.Value.DesiredSize.Height));
        }

        if (Owner is { } owner)
        {
            owner.ColumnLayout.Update(Columns ?? new DrawingTreeDataGridColumns(), Viewport.Width, owner.ConfiguredFrozenColumnCount);
            Extent = new(owner.ColumnLayout.Extent, _heights.Top(Items?.Count ?? 0));
            if (changed)
                owner.ColumnHeadersPresenter?.InvalidateMeasure();
        }

        return new(Math.Min(constraint.Width, Viewport.Width), Math.Min(constraint.Height, Viewport.Height));
    }

    protected override void ArrangeOverride(Size size)
    {
        if (!_externalViewport)
            SetViewportCore(new Rect(0, 0, size.Width, size.Height));
        foreach (var pair in Realized.ToArray())
        {
            var rect = BoundsForRow(pair.Key);
            pair.Value.Arrange(new Rect(0, rect.Y - Viewport.Y, size.Width, rect.Height));
        }
    }
}

public partial class DrawingTreeDataGridCellsPresenter : DrawingTreeDataGridColumnarPresenterBase<DrawingTreeDataGridColumn>
{
    protected override void SynchronizeItems() => Synchronize();
    public DrawingTreeDataGridCellsPresenter() => InitializeDrawnInput();
    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, DrawingTreeDataGridGridLinesVisibility> GridLinesVisibilityProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, DrawingTreeDataGridGridLinesVisibility>.Create(nameof(GridLinesVisibility), DrawingTreeDataGridGridLinesVisibility.None, options: BindablePropertyOptions.AffectsRender);
    public DrawingTreeDataGridGridLinesVisibility GridLinesVisibility { get => GetValue(GridLinesVisibilityProperty); set => SetValue(GridLinesVisibilityProperty, value); }

    private readonly object _ownerSettings = new();
    public static readonly BindableProperty<DrawingTreeDataGridCellsPresenter, DrawingTreeDataGridRows?> RowsProperty = BindableProperty<DrawingTreeDataGridCellsPresenter, DrawingTreeDataGridRows?>.Create(nameof(Rows), null);
    public DrawingTreeDataGridRows? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public int RowIndex => _row?.RowIndex ?? -1;

    private DrawingTreeDataGridRow? _row;
    private readonly Dictionary<Type, Stack<DrawingTreeDataGridCell>> _pool = new();
    private readonly Dictionary<int, DrawingTreeDataGridCell> _parkedCells = new();
    internal void Attach(DrawingTreeDataGridRow row)
    {
        if (_row is not null && !ReferenceEquals(_row, row))
            throw new InvalidOperationException("Cells presenter already has a row.");
        _row = row;
        Default(ElementFactoryProperty, row.ElementFactory);
        Synchronize();
    }

    internal void Detach()
    {
        _row = null;
        ClearRealization();
    }

    public void Synchronize(bool dataChanged = true)
    {
        if (IsDisposed || _row?.Owner is not { } owner || _row.RowModel is not { } model || owner.ActiveSource is not { } source || !ReferenceEquals(_row.DataSource, source) || !source.TryModel(model.ModelIndexPath, out var currentModel) || !DrawingTreeDataGridSelectionModel.SameModel(currentModel, model.Model) || !BeginSynchronize(dataChanged))
            return;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = DrawingStyles.BeginUpdate();
            var revision = source.Version;
            bool Current() => !IsDisposed && _row?.Owner == owner && ReferenceEquals(_row.DataSource, source) && ReferenceEquals(owner.ActiveSource, source) && source.Version == revision;
            Default(ItemsProperty, source.Columns);
            Default(RowsProperty, source.Rows);
            Default(FrozenColumnCountProperty, owner.ConfiguredFrozenColumnCount);
            SetValueFromProvider(GridLinesVisibilityProperty, owner.GridLinesVisibility, BindableValuePriority.Localization, _ownerSettings);
            if (Realized.Any(pair => pair.Key >= source.Columns.Count || !ReferenceEquals(((DrawingTreeDataGridCell)pair.Value).Column, source.Columns[pair.Key])))
            {
                var previous = Realized.ToArray();
                var materialized = new HashSet<int>();
                Realized.Clear();
                foreach (var pair in previous)
                {
                    var cell = (DrawingTreeDataGridCell)pair.Value;
                    var target = cell.Column is { } column ? source.Columns.IndexOf(column) : -1;
                    if (Current() && target >= 0 && !Realized.ContainsKey(target))
                    {
                        Realized.Add(target, cell);
                        cell.Reindex(target);
                        if (_materialized.Contains(pair.Key))
                            materialized.Add(target);
                    }
                    else
                    {
                        cell.Clear();
                        Children.Remove(cell);
                        Recycle(cell);
                    }
                }

                _materialized.Clear();
                _materialized.UnionWith(materialized);
                if (!Current())
                {
                    RequestSynchronize();
                    return;
                }
            }

            var viewport = owner.RowsPresenter?.Viewport ?? default;
            var desired = new HashSet<int>(owner.ColumnLayout.Visible(viewport, owner.ColumnLayout.ResolveFrozenCount(FrozenColumnCount)));
            if (owner.EditingCell is { } editing && editing.Row?.ModelIndexPath == model.ModelIndexPath)
                desired.Add(editing.ColumnIndex);
            if (!Current() || !SynchronizeDrawn(desired, owner, model, Current))
            {
                RequestSynchronize();
                return;
            }

            var controls = new HashSet<int>(desired.Where(index => !DrawColumn(owner, source.Columns[index], index)));
            RemoveExcept(controls);
            foreach (var index in controls.OrderBy(index => index))
            {
                if (!Current())
                {
                    RequestSynchronize();
                    break;
                }

                var column = source.Columns[index];
                if (Realized.TryGetValue(index, out var current))
                {
                    var cell = (DrawingTreeDataGridCell)current;
                    if (!ReferenceEquals(cell.Column, column) || cell.Row?.ModelIndexPath != model.ModelIndexPath || !ReferenceEquals(cell.Row.Model, model.Model))
                    {
                        cell.Clear();
                        cell.Prepare(owner, column, model, index, RowIndex);
                    }

                    cell.SetGridLines(GridLinesVisibility);
                    continue;
                }

                var type = ElementFactory.GetKnownCellType(column);
                DrawingTreeDataGridCell? created = null;
                if (type is null)
                {
                    created = ElementFactory.CreateCell(column);
                    type = created.GetType();
                }
                DrawingTreeDataGridCell item;
                var reusingSlot = _parkedCells.TryGetValue(index, out var parked) && parked.GetType() == type;
                if (reusingSlot)
                {
                    _parkedCells.Remove(index);
                    item = parked!;
                    created?.Dispose();
                }
                else if (_pool.TryGetValue(type, out var pool) && pool.Count > 0)
                {
                    item = pool.Pop();
                    created?.Dispose();
                }
                else
                    item = created ?? ElementFactory.CreateCell(column);
                try
                {
                    ApplyContainerTheme(item);
                    item.Prepare(owner, column, model, index, RowIndex, alreadyCleared: reusingSlot);
                    item.SetGridLines(GridLinesVisibility);
                    if (!Current())
                    {
                        Children.Remove(item);
                        item.Dispose();
                        RequestSynchronize();
                        break;
                    }

                    Realized.Add(index, item);
                    if (!ReferenceEquals(item.VisualParent, this))
                        Children.Add(item);
                }
                catch
                {
                    Children.Remove(item);
                    item.Dispose();
                    throw;
                }
            }

            if (dataChanged)
            {
                NotifyChildIndexes();
                InvalidateMeasure();
            }
        }
        finally
        {
            try { ReleaseParkedCells(recycle: true); }
            finally { EndSynchronize(changed => Synchronize(changed)); }
        }
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == GridLinesVisibilityProperty)
            foreach (var cell in Realized.Values.OfType<DrawingTreeDataGridCell>())
                cell.SetGridLines(GridLinesVisibility);
    }

    internal void SynchronizeSelection()
    {
        foreach (var cell in Realized.Values.OfType<DrawingTreeDataGridCell>())
            cell.SynchronizeSelection();
    }

    protected override void ClearControl(DrawingControl control) => ((DrawingTreeDataGridCell)control).Clear();
    protected override void Recycle(DrawingControl control)
    {
        var type = control.GetType();
        if (!_pool.TryGetValue(type, out var pool))
            _pool[type] = pool = new();
        if (pool.Count < 16)
            pool.Push((DrawingTreeDataGridCell)control);
        else
            control.Dispose();
    }

    // A row that stays mounted can keep its cleared cell containers in place.
    // Synchronization rebinds compatible slots and detaches any unused ones.
    internal void RecycleRealization(bool keepSlots)
    {
        var cleanup = new TreeGridCleanup();
        cleanup.Run(ClearDrawn);
        if (keepSlots)
        {
            var cells = Realized.ToArray();
            Realized.Clear();
            if (cells.Length > 0)
                cleanup.Run(NotifyChildIndexes);
            foreach (var pair in cells)
            {
                var cell = (DrawingTreeDataGridCell)pair.Value;
                var cleared = false;
                cleanup.Run(() => { cell.ClearForViewportReuse(); cleared = true; });
                if (cleared && !cell.IsDisposed && _parkedCells.Count < 16)
                    _parkedCells.Add(pair.Key, cell);
                else
                {
                    cleanup.Run(() => Children.Remove(cell));
                    cleanup.Dispose(cell);
                }
            }
        }
        else
        {
            cleanup.Run(() => base.ClearRealization(recycle: true));
            cleanup.Run(() => ReleaseParkedCells(recycle: true));
            // The detached pool must not retain the old source's fallback
            // collections. A mounted slot keeps them until the next prepare.
            cleanup.Run(() => ClearValueFromProvider(ItemsProperty, OwnerDefaults));
            cleanup.Run(() => ClearValueFromProvider(RowsProperty, OwnerDefaults));
        }
        cleanup.ThrowIfAny();
    }
    private void ReleaseParkedCells(bool recycle)
    {
        if (_parkedCells.Count == 0)
            return;
        var cells = _parkedCells.Values.ToArray();
        _parkedCells.Clear();
        var cleanup = new TreeGridCleanup();
        foreach (var cell in cells)
        {
            cleanup.Run(() => Children.Remove(cell));
            if (recycle && !IsDisposed)
            {
                var cleared = false;
                cleanup.Run(() => { cell.Clear(); cleared = true; });
                if (cleared)
                {
                    cleanup.Run(() => Recycle(cell));
                    continue;
                }
            }
            cleanup.Dispose(cell);
        }
        cleanup.ThrowIfAny();
    }

    public override void ClearRealization()
    {
        ClearDrawn();
        ReleaseParkedCells(recycle: false);
        base.ClearRealization();
        foreach (var pool in _pool.Values)
            while (pool.Count > 0)
                pool.Pop().Dispose();
        _pool.Clear();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var height = 0d;
        if (_row?.Owner is not { } owner)
            return default;
        var source = owner.ActiveSource;
        var revision = source?.Version;
        foreach (var pair in Realized.ToArray())
        {
            if (source is null || !ReferenceEquals(owner.ActiveSource, source) || source.Version != revision || pair.Key >= source.Columns.Count || !Realized.TryGetValue(pair.Key, out var live) || !ReferenceEquals(live, pair.Value))
            {
                InvalidateMeasure();
                break;
            }

            var column = source.Columns[pair.Key];
            var width = column.Width.IsAuto ? double.PositiveInfinity : owner.ColumnLayout.Widths[pair.Key];
            pair.Value.Measure(width, constraint.Height);
            if (!ReferenceEquals(owner.ActiveSource, source) || source.Version != revision)
            {
                InvalidateMeasure();
                break;
            }

            owner.ColumnLayout.Report(column, pair.Value.DesiredSize.Width);
            height = Math.Max(height, pair.Value.DesiredSize.Height);
        }

        _measuredControlHeight = height;
        return new(double.IsInfinity(constraint.Width) ? owner.ColumnLayout.Extent : constraint.Width, Math.Max(height, MeasureDrawn(constraint)));
    }

    protected override void ArrangeOverride(Size size)
    {
        if (_row?.Owner is not { } owner)
            return;
        UpdateDrawnGeometry(owner, size);
        var viewport = owner.RowsPresenter?.Viewport ?? default;
        foreach (var pair in Realized.ToArray().OrderByDescending(pair => pair.Key))
        {
            if (pair.Key >= owner.ColumnLayout.Widths.Length)
                continue;
            var x = owner.ColumnLayout.X(pair.Key, viewport, owner.EffectiveFrozenColumnCount);
            var width = owner.ColumnLayout.Widths[pair.Key];
            var cut = pair.Key < owner.EffectiveFrozenColumnCount ? 0 : Math.Max(0, owner.ColumnLayout.FrozenWidth - x);
            if (pair.Value is DrawingTreeDataGridCell cell)
                cell.SetViewportClip(cut > 0 ? new Rect(cell.FlowDirection == DrawingFlowDirection.RightToLeft ? 0 : cut, 0, Math.Max(0, width - cut), size.Height) : null);
            pair.Value.Arrange(new Rect(x, 0, width, size.Height));
        }
    }
}

public partial class DrawingTreeDataGridColumnHeadersPresenter : DrawingTreeDataGridColumnarPresenterBase<DrawingTreeDataGridColumn>
{
    protected override void SynchronizeItems() => Synchronize();
    private DrawingTreeDataGrid? _owner;
    internal void Attach(DrawingTreeDataGrid owner)
    {
        if (_owner is not null && !ReferenceEquals(_owner, owner))
            throw new InvalidOperationException("Headers presenter already has an owner.");
        _owner = owner;
        Default(ElementFactoryProperty, owner.ElementFactory);
        Synchronize();
    }

    internal void Detach()
    {
        _owner = null;
        ClearRealization();
    }

    public void Synchronize(bool dataChanged = true)
    {
        if (IsDisposed || _owner is not { } owner || owner.ActiveSource is not { } source || !BeginSynchronize(dataChanged))
            return;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = DrawingStyles.BeginUpdate();
            var revision = source.Version;
            bool Current() => !IsDisposed && ReferenceEquals(_owner, owner) && ReferenceEquals(owner.ActiveSource, source) && source.Version == revision;
            owner.ColumnLayout.Update(source.Columns, owner.RowsPresenter?.Viewport.Width ?? 0, owner.ConfiguredFrozenColumnCount);
            Default(ItemsProperty, source.Columns);
            Default(FrozenColumnCountProperty, owner.ConfiguredFrozenColumnCount);
            var frozen = owner.ColumnLayout.ResolveFrozenCount(FrozenColumnCount);
            var desired = owner.EffectiveShowHeaders ? new HashSet<int>(owner.ColumnLayout.Visible(owner.RowsPresenter?.Viewport ?? default, frozen)) : new();
            if (owner.DraggedColumnIndex is var dragged && dragged >= 0 && dragged < source.Columns.Count)
                desired.Add(dragged);
            RemoveExcept(desired);
            foreach (var index in desired)
            {
                if (!Current())
                {
                    RequestSynchronize();
                    break;
                }

                if (Realized.TryGetValue(index, out var current))
                    ((DrawingTreeDataGridColumnHeader)current).Prepare(owner, source.Columns[index], index);
                else
                {
                    var header = ElementFactory.CreateColumnHeader();
                    ApplyContainerTheme(header);
                    header.Prepare(owner, source.Columns[index], index);
                    if (!Current())
                    {
                        header.Dispose();
                        RequestSynchronize();
                        break;
                    }

                    Realized.Add(index, header);
                    Children.Add(header);
                }
            }

            if (dataChanged)
            {
                NotifyChildIndexes();
                InvalidateMeasure();
            }
        }
        finally
        {
            EndSynchronize(changed => Synchronize(changed));
        }
    }

    protected override void ClearControl(DrawingControl control) => ((DrawingTreeDataGridColumnHeader)control).Clear();
    protected override Size MeasureOverride(Size constraint)
    {
        if (_owner is not { } owner || !owner.EffectiveShowHeaders)
            return default;
        var height = 0d;
        var source = owner.ActiveSource;
        var revision = source?.Version;
        foreach (var pair in Realized.ToArray())
        {
            if (source is null || !ReferenceEquals(owner.ActiveSource, source) || source.Version != revision || pair.Key >= source.Columns.Count || !Realized.TryGetValue(pair.Key, out var live) || !ReferenceEquals(live, pair.Value))
            {
                InvalidateMeasure();
                break;
            }

            var column = source.Columns[pair.Key];
            pair.Value.Measure(column.Width.IsAuto ? double.PositiveInfinity : column.ActualWidth, constraint.Height);
            if (!ReferenceEquals(owner.ActiveSource, source) || source.Version != revision)
            {
                InvalidateMeasure();
                break;
            }

            owner.ColumnLayout.Report(column, pair.Value.DesiredSize.Width);
            height = Math.Max(height, pair.Value.DesiredSize.Height);
        }

        return new(double.IsInfinity(constraint.Width) ? owner.ColumnLayout.Extent : constraint.Width, height);
    }

    protected override void ArrangeOverride(Size size)
    {
        if (_owner is not { } owner)
            return;
        var viewport = owner.RowsPresenter?.Viewport ?? default;
        var frozen = owner.ColumnLayout.ResolveFrozenCount(FrozenColumnCount);
        foreach (var pair in Realized.ToArray())
        {
            if (pair.Key < owner.ColumnLayout.Widths.Length)
            {
                var x = owner.ColumnLayout.X(pair.Key, viewport, frozen);
                var width = owner.ColumnLayout.Widths[pair.Key];
                var cut = pair.Key < frozen ? 0 : Math.Max(0, owner.ColumnLayout.FrozenWidth - x);
                ((DrawingTreeDataGridColumnHeader)pair.Value).SetViewportClip(cut > 0 ? new Rect(pair.Value.FlowDirection == DrawingFlowDirection.RightToLeft ? 0 : cut, 0, Math.Max(0, width - cut), size.Height) : null);
                pair.Value.Arrange(new Rect(x, 0, width, size.Height));
            }
        }
    }
}
