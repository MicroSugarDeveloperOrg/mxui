using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless two-axis table. Reuses ListBox's occurrence selection and keyboard contracts,
/// not its one-dimensional presenter. Columns are explicit; all row access is indexed.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_DataGridPresenter", typeof(IDrawingDataGridPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_HorizontalScrollBar", typeof(DrawingScrollBar), DrawingTemplatePartRequirement.Optional, Alias = "PART_HorizontalScrollbar")]
[DrawingTemplatePart("PART_VerticalScrollBar", typeof(DrawingScrollBar), DrawingTemplatePartRequirement.Optional, Alias = "PART_VerticalScrollbar")]
public partial class DrawingDataGrid : DrawingListBox, IDrawingDataGrid, IDrawingDataGridMultiSelection, IDrawingSemanticTableElement, IDrawingDragCaptureElement
{
    public static readonly RoutedCommand CopyCommand = ApplicationCommands.Copy;
    public static readonly RoutedCommand PasteCommand = ApplicationCommands.Paste;
    public static readonly RoutedCommand BeginEditCommand = new("BeginEdit", typeof(DrawingDataGrid));
    public static readonly RoutedCommand CancelEditCommand = new("CancelEdit", typeof(DrawingDataGrid));
    public static readonly RoutedCommand AdvanceCellCommand = new("AdvanceCell", typeof(DrawingDataGrid));
    static DrawingDataGrid()
    {
        SelectionKeyBindings.Register<DrawingDataGrid>(new SelectionKeyBindings.Entry[]
        {
            new(Key.C, CopyCommand, GestureModifiers.Shift, GestureModifiers.Primary),
            new(Key.V, PasteCommand, GestureModifiers.Shift, GestureModifiers.Primary),
            new(Key.F2, BeginEditCommand, GestureModifiers.None),
            new(Key.Escape, CancelEditCommand, SelectionKeyBindings.Any),
            new(Key.Tab, AdvanceCellCommand, SelectionKeyBindings.Any)
        }, static (grid, input, _) => grid.HandleKey(input),
            static (grid, target, key, input) => ReferenceEquals(grid, target) && grid.AcceptsSelectionKey(key, input));
        ForegroundProperty.OverrideMetadata<DrawingDataGrid, Brush?>(null, propertyChanged: static (g, _, _) => g._part?.RefreshForeground());
    }
    public override Type? ChildClipStateOwner => typeof(DrawingDataGrid);
    public bool IsPointerDragging => _cellPointer is not null;
    public new static readonly BindableProperty<DrawingDataGrid, IEnumerable?> ItemsSourceProperty = BindableProperty<DrawingDataGrid, IEnumerable?>.Create(nameof(ItemsSource), null,
        propertyChanged: static (g, _, _) => { g.ChangeGridSource(); g.RegenerateColumns(); });
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingDataGrid, double> RowHeightProperty = BindableProperty<DrawingDataGrid, double>.Create(nameof(RowHeight), 36,
        validateValue: static (_, v) => DrawingRangeBase.Positive(v), propertyChanged: static (g, _, v) => { g.ItemExtent = v; g.InvalidateRowLayout(); }, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Standard DataGrid.ColumnHeaderHeight: NaN (the default, "Auto") sizes each header level to its tallest
    /// header, at least <see cref="MinColumnHeaderHeight"/>; a number fixes the height of every header level that
    /// <see cref="ColumnHeaderLevelHeights"/> does not set.</summary>
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingDataGrid, double> ColumnHeaderHeightProperty = BindableProperty<DrawingDataGrid, double>.Create(nameof(ColumnHeaderHeight), double.NaN,
        validateValue: static (_, v) => double.IsNaN(v) || DrawingRangeBase.Positive(v), propertyChanged: static (g, _, _) => g.ColumnHeaderHeightChanged(), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>The smallest automatic header level height (themes set their control height, 36 DIP in Ant Design).</summary>
    public static readonly BindableProperty<DrawingDataGrid, double> MinColumnHeaderHeightProperty = BindableProperty<DrawingDataGrid, double>.Create(nameof(MinColumnHeaderHeight), 36,
        validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), propertyChanged: static (g, _, _) => g.ColumnHeaderHeightChanged(), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Heights of individual header levels, listed from the top level down and aligned with the bottom
    /// (column header) level: a single value sets the column header level, "40,Auto" sets the group level above it to 40
    /// and sizes the column header level automatically. Auto (NaN) sizes a level to its tallest header; levels not
    /// listed follow <see cref="ColumnHeaderHeight"/>.</summary>
    public static readonly BindableProperty<DrawingDataGrid, DoubleCollection?> ColumnHeaderLevelHeightsProperty = BindableProperty<DrawingDataGrid, DoubleCollection?>.Create(nameof(ColumnHeaderLevelHeights), null,
        validateValue: static (_, v) => v is null || v.All(static h => double.IsNaN(h) || DrawingRangeBase.Positive(h)), propertyChanged: static (g, _, _) => g.ColumnHeaderHeightChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingDataGrid, bool> IsReadOnlyProperty = BindableProperty<DrawingDataGrid, bool>.Create(nameof(IsReadOnly), false,
        coerceValue: static (g, value) => { g.ValidateTemplateMode(nameof(IsReadOnly), value); return value; },
        propertyChanged: static (g, _, v) => { if (v) { g.CancelRowEdit(); g.CancelEdit(); } });
    public static readonly BindableProperty<DrawingDataGrid, bool> CanUserSortColumnsProperty = BindableProperty<DrawingDataGrid, bool>.Create(nameof(CanUserSortColumns), true, propertyChanged: static (g, _, _) => g._part?.Refresh());
    public static readonly BindableProperty<DrawingDataGrid, bool> CanUserResizeColumnsProperty = BindableProperty<DrawingDataGrid, bool>.Create(nameof(CanUserResizeColumns), true, propertyChanged: static (g, _, _) =>
        { foreach (var column in g.Columns) column.RaisePropertyChanged(nameof(DrawingDataGridColumn.CanUserEffectivelyResize)); g._part?.Refresh(); });
    public static readonly BindableProperty<DrawingDataGrid, int> FrozenColumnCountProperty = BindableProperty<DrawingDataGrid, int>.Create(nameof(FrozenColumnCount), 0,
        validateValue: static (_, value) => value >= 0, propertyChanged: static (g, _, _) => { g.CancelEdit(); g.RetireMerges(); g._part?.InvalidateColumns(); }, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingDataGrid, int> CurrentColumnIndexProperty = BindableProperty<DrawingDataGrid, int>.Create(nameof(CurrentColumnIndex), 0,
        validateValue: static (_, v) => v >= 0, propertyChanged: static (g, _, _) => { g.CancelEdit(); g.SynchronizeContainers(); g.CheckCurrentCell(); }, defaultBindingMode: BindingMode.TwoWay);
    public new IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    IEnumerable? IDrawingListBox.ItemsSource { get => ItemsSource; set => ItemsSource = value; }
    public DrawingDataGridColumnCollection Columns { get; } = new();
    public double RowHeight { get => GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }
    public double ColumnHeaderHeight { get => GetValue(ColumnHeaderHeightProperty); set => SetValue(ColumnHeaderHeightProperty, value); }
    public double MinColumnHeaderHeight { get => GetValue(MinColumnHeaderHeightProperty); set => SetValue(MinColumnHeaderHeightProperty, value); }
    public DoubleCollection? ColumnHeaderLevelHeights { get => GetValue(ColumnHeaderLevelHeightsProperty); set => SetValue(ColumnHeaderLevelHeightsProperty, value); }
    /// <summary>The laid-out height of the column header level (the bottom level), as <see cref="GetColumnHeaderLevelHeight"/> gives it.</summary>
    public double ActualColumnHeaderHeight => GetColumnHeaderLevelHeight(HeaderGroupDepth);
    /// <summary>The laid-out height of header level <paramref name="level"/> (0 is the top group level,
    /// <see cref="HeaderGroupDepth"/> the column headers): its <see cref="ColumnHeaderLevelHeights"/> entry, else
    /// <see cref="ColumnHeaderHeight"/>; an automatic level takes its tallest realized header, at least <see cref="MinColumnHeaderHeight"/>.</summary>
    public double GetColumnHeaderLevelHeight(int level)
    {
        var depth = HeaderGroupDepth;
        if (level < 0 || level > depth) throw new ArgumentOutOfRangeException(nameof(level));
        var configured = ColumnHeaderHeight;
        if (ColumnHeaderLevelHeights is { } levels && levels.Count - 1 - (depth - level) is var index && index >= 0) configured = levels[index];
        if (!double.IsNaN(configured)) return configured;
        var measured = _autoColumnHeaderHeights.Length > level ? _autoColumnHeaderHeights[level] : 0;
        return Math.Max(MinColumnHeaderHeight, measured);
    }
    /// <summary>The top of header level <paramref name="level"/> within the header rows.</summary>
    public double GetColumnHeaderLevelTop(int level)
    {
        if (level < 0 || level > HeaderGroupDepth) throw new ArgumentOutOfRangeException(nameof(level));
        var top = 0d;
        for (var above = 0; above < level; above++) top += GetColumnHeaderLevelHeight(above);
        return top;
    }
    internal bool IsColumnHeaderLevelAuto(int level) => double.IsNaN(ColumnHeaderLevelHeights is { } levels && levels.Count - 1 - (HeaderGroupDepth - level) is var index && index >= 0
        ? levels[index] : ColumnHeaderHeight);
    private double[] _autoColumnHeaderHeights = Array.Empty<double>();
    /// <summary>Publishes the tallest realized header of every level; true when a laid-out level height changed.</summary>
    internal bool SetAutoColumnHeaderHeights(double[] tallest)
    {
        if (tallest.Length == _autoColumnHeaderHeights.Length &&
            tallest.Zip(_autoColumnHeaderHeights, static (a, b) => Math.Abs(a - b) <= .5).All(static same => same)) return false;
        var before = LevelHeights();
        _autoColumnHeaderHeights = tallest;
        if (before.SequenceEqual(LevelHeights())) return false;
        ColumnHeaderHeightChanged(); return true;
        double[] LevelHeights() => Enumerable.Range(0, HeaderGroupDepth + 1).Select(GetColumnHeaderLevelHeight).ToArray();
    }
    // Header geometry only: measured auto column widths stay (the presenter re-arranges headers when the height changes).
    private void ColumnHeaderHeightChanged() { RaisePropertyChanged(nameof(ActualColumnHeaderHeight)); RaisePropertyChanged(nameof(TotalColumnHeaderHeight)); _part?.InvalidateMeasure(); InvalidateMeasure(); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public bool CanUserSortColumns { get => GetValue(CanUserSortColumnsProperty); set => SetValue(CanUserSortColumnsProperty, value); }
    public bool CanUserResizeColumns { get => GetValue(CanUserResizeColumnsProperty); set => SetValue(CanUserResizeColumnsProperty, value); }
    public int FrozenColumnCount { get => GetValue(FrozenColumnCountProperty); set => SetValue(FrozenColumnCountProperty, value); }
    public IReadOnlyList<DrawingDataGridSortDescription> SortDescriptions { get; private set; } = Array.Empty<DrawingDataGridSortDescription>();
    public int CurrentColumnIndex { get => GetValue(CurrentColumnIndexProperty); set => SetValue(CurrentColumnIndexProperty, value); }
    public bool IsEditing => _editingCell is not null;
    public int CurrentRowIndex => CurrentSelectionIndex >= 0 && CurrentSelectionIndex < Rows.Count ? CurrentSelectionIndex : SelectedIndex;
    public int RealizedRowCount => _part?.RealizedRowCount ?? 0;
    public int RealizedCellCount => _part?.RealizedCellCount ?? 0;
    private static readonly BindablePropertyKey<DrawingDataGrid, bool> CanScrollHorizontalKey = BindableProperty<DrawingDataGrid, bool>.CreateReadOnly(nameof(CanScrollHorizontal), false);
    private static readonly BindablePropertyKey<DrawingDataGrid, bool> CanScrollVerticalKey = BindableProperty<DrawingDataGrid, bool>.CreateReadOnly(nameof(CanScrollVertical), false);
    public static readonly BindableProperty<DrawingDataGrid, bool> CanScrollHorizontalProperty = CanScrollHorizontalKey.BindableProperty;
    public static readonly BindableProperty<DrawingDataGrid, bool> CanScrollVerticalProperty = CanScrollVerticalKey.BindableProperty;
    public bool CanScrollHorizontal => GetValue(CanScrollHorizontalProperty);
    public bool CanScrollVertical => GetValue(CanScrollVerticalProperty);
    public string? EditError { get; private set; }
    private static readonly BindablePropertyKey<DrawingDataGrid, bool> IsValidKey = BindableProperty<DrawingDataGrid, bool>.CreateReadOnly(nameof(IsValid), true);
    /// <summary>False while the current edit has an error (standard IsValid); see <see cref="EditError"/>.</summary>
    public static readonly BindableProperty<DrawingDataGrid, bool> IsValidProperty = IsValidKey.BindableProperty;
    public bool IsValid => GetValue(IsValidProperty);
    public event EventHandler? CellEditEnded;
    public DrawingDataGridColumn? SortColumn { get; private set; }
    public ListSortDirection SortDirection { get; private set; }
    internal DrawingDataGridPresenter? Presenter => _part as DrawingDataGridPresenter;
    internal IList Rows => (IList)IndexedItems;
    private IDrawingDataGridPresenter? _part;
    private DataGridPresentationContext? _gridContext;
    private DrawingPresenterAttachment? _gridPresentation;
    private DrawingScrollBar? _horizontal, _vertical;
    private DrawingDataGridView? _view;
    private readonly Dictionary<DrawingDataGridColumn, IDisposable> _observedColumns = new();
    private IDrawingDataGridCellEditHost? _editingCell;
    private IDrawingTextEditorPart? _editor;
    private IDisposable? _editorValidation;
    private IDisposable? _editKeyReservation;
    private IDrawingElement? _editVisual;
    private DrawingDataGridEditContext? _editContext;
    public event EventHandler<DrawingDataGridCellEditEventArgs>? BeginningEdit;
    public event EventHandler<DrawingDataGridCellEditEventArgs>? PreparingCellForEdit;
    public event EventHandler<DrawingDataGridCellEditEventArgs>? CellEditEnding;
    private bool _syncBars, _committing, _cancelingEdit, _beginningEdit;
    private int[] _pendingSourceSelection = Array.Empty<int>();
    private int _pendingCurrentSource = -1, _lastCurrentRow = -1;
    private readonly IDisposable _editorKeys;
    private readonly List<IDisposable> _scrollBarInput = new();
    private readonly List<IDisposable> _cellRangeInput = new();
    private int? _cellPointer;
    private IAsyncIndexedItems? _pagedItems;
    private IDisposable? _pageSubscription;
    public DrawingDataGrid()
    {
        ItemExtent = RowHeight;
        RegisterControlTextRefresh(() => _distinct?.Refresh());
        Loaded += (_, _) => SetLiveObservation(IsLiveFiltering);
        Unloaded += (_, _) => { SetLiveObservation(false); CloseDistinctEditor(); CancelExports(); };
        Columns.Grid = this;
        Columns.CollectionChanged += ColumnsChanged;
        InitializeStandardMembers();
        _cellRangeInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) =>
        {
            if (_cellPointer != (args.Pointer.PointerId ?? 0) || SelectionUnit != DrawingDataGridSelectionUnit.Cell || _part is not { } presenter || args.GetPosition(this) is not Point gridPoint) return;
            var path = new Stack<IDrawingElement>(); IDrawingElement? node = presenter;
            for (; node is not null && !ReferenceEquals(node, this); node = node.VisualParent) path.Push(node);
            if (node is null) return;
            var point = gridPoint;
            while (path.Count > 0)
            { var child = path.Pop(); point = DrawingPresentation.GetTransform(child).Inverse().TransformPoint(new Point(point.X - child.LayoutRect.X, point.Y - child.LayoutRect.Y)); }
            presenter.SetSelectionDrag(point); UpdateDraggedRange(point); args.Handled = true;
        }, handledEventsToo: true));
        _cellRangeInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased,
            (_, args) => { if (!args.Pointer.IsSecondaryMouseButton) EndRangeDrag(); }, handledEventsToo: true));
        _cellRangeInput.Add(DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => EndRangeDrag(), handledEventsToo: true));
        SelectionChanged += (_, _) => { _selectionRevision++; if (!_committing) CancelEdit(); SynchronizeContainers(); };
        _editorKeys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (!IsEditing || args.Key.IsComposing || !IsInputEnabled ||
                !(ReferenceEquals(args.OriginalSource, this) || _editVisual is not null && DrawingInputOwnership.IsWithin(args.OriginalSource, _editVisual))) return;
            if (ReferenceEquals(args.OriginalSource, this)) return;
            var key = args.Key;
            var input = key.Handled ? new KeyEventArgs(key.Key, key.Modifiers, key.IsRepeat) : key;
            if (TryInvokeInputBinding(input, true, this)) args.Handled = key.Handled = true;
        }, handledEventsToo: true);
    }
    private void ChangeGridSource()
    {
        RestoreRowEdit(refresh: false); CancelEdit(); _view?.Dispose();
        _pageSubscription?.Dispose(); _pageSubscription = null;
        _pagedItems = ItemsSource as IAsyncIndexedItems;
        if (_pagedItems is not null) _pageSubscription = new WeakEventSubscription<IAsyncIndexedItems, DrawingDataGrid, DataPageLoadedEventArgs>(
            _pagedItems, this, static (source, handler) => source.PageLoaded += handler,
            static (source, handler) => source.PageLoaded -= handler, static (grid, sender, args) => grid.PageLoaded(sender, args));
        if (_pagedItems is not null)
        {
            Filter = null; ColumnFilters = Array.Empty<DrawingDataGridColumnFilter>(); GroupDescriptions = Array.Empty<DrawingDataGridGroupDescription>();
            SortDescriptions = Array.Empty<DrawingDataGridSortDescription>(); SortColumn = null;
            RaisePropertyChanged(nameof(Filter)); RaisePropertyChanged(nameof(GroupDescriptions)); RaisePropertyChanged(nameof(SortDescriptions));
            RaisePropertyChanged(nameof(ColumnFilters));
        }
        _view = new DrawingDataGridView(ItemsSource);
        SetLiveObservation(IsLiveFiltering && IsPresentationLoaded);
        _view.ObservedRowChanged += QueueLiveRefresh;
        _view.SortedSourceChanging += e =>
        {
            _pendingSourceSelection = SelectedIndexes.Select(i => DrawingDataGridView.MapSourceIndex(_view.SourceIndex(i), e)).Where(i => i >= 0).ToArray();
            _pendingCurrentSource = CurrentRowIndex < 0 ? -1 : DrawingDataGridView.MapSourceIndex(_view.SourceIndex(CurrentRowIndex), e);
        };
        _view.SortedSourceChanged += () => { RestoreSourceSelection(_pendingSourceSelection); if (_view.ViewIndex(_pendingCurrentSource) is var current && current >= 0) MoveSelectionCursor(current); _pendingSourceSelection = Array.Empty<int>(); };
        if (SortDescriptions.Count > 0) _view.Sort(SortKeys());
        if (Filter is not null || ColumnFilters.Count > 0 || GroupDescriptions.Count > 0) _view.Configure(ComposeFilter(Filter, ColumnFilters), GroupDescriptions.ToArray(), ObserveGroups);
        RebuildPageGroups();
        base.ItemsSource = _view;
    }
    protected override void OnItemsChanged()
    {
        if (_view is not null) _view.PendingLiveRefresh = null;
        PublishVisibleCount();
        _distinct?.Refresh();
        CancelExports(); RetireMerges(); AdvanceTableRevision(); var cellsChanged = ResetCellRange(); RestoreRowEdit(refresh: false); base.OnItemsChanged(); CancelEdit(); _measuredRowHeights.Clear(); _detailsStateRetired |= _expandedDetails.Count > 0; _expandedDetails.Clear(); RebuildPageGroups(); ObserveGroups(); InvalidateRowLayout(); RaisePropertyChanged(nameof(Groups)); if (cellsChanged) NotifyCellRangeChanged(); ApplyRowDetailsMode(); }
    public override void RefreshItems()
    {
        if (IsDisposed) return;
        if (_view is null) { base.RefreshItems(); return; }
        var selected = SelectedIndexes.Select(index => _view.SourceIndex(index)).ToArray();
        var current = CurrentRowIndex < 0 ? -1 : _view.SourceIndex(CurrentRowIndex);
        using var update = DrawingUpdates.Begin(this);
        _view.Refresh(); RestoreSourceSelection(selected);
        if (_view.ViewIndex(current) is var index && index >= 0) MoveSelectionCursor(index);
    }
    internal void RefreshCommittedValues()
    {
        if (SortDescriptions.Count > 0 || Filter is not null || ColumnFilters.Count > 0 || GroupDescriptions.Count > 0) { RefreshItems(); return; }
        // Value-only commits keep positional merges/details and the current provider query and semantic cell identity.
        // Reprojection still retires positional declarations through OnItemsChanged.
        _dataRevision++; _distinct?.Refresh(); _part?.Refresh();
    }
    internal override void SynchronizeContainers()
    {
        base.SynchronizeContainers(); _part?.SynchronizeSelection();
        if (_lastCurrentRow != CurrentRowIndex) { _lastCurrentRow = CurrentRowIndex; RaisePropertyChanged(nameof(CurrentRowIndex)); }
    }
    private void ColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ApplyColumnDefaults();
        PublishColumnCountState();
        _headerDepth = null; RetireMerges(); AdvanceTableRevision(); var cellsChanged = ResetCellRange();
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var subscription in _observedColumns.Values) subscription.Dispose();
            _observedColumns.Clear();
            foreach (var column in Columns) ObserveColumn(column);
        }
        else if (e.Action != NotifyCollectionChangedAction.Move)
        {
            if (e.OldItems is not null) foreach (DrawingDataGridColumn column in e.OldItems)
                { if (_observedColumns.TryGetValue(column, out var subscription)) subscription.Dispose(); _observedColumns.Remove(column); }
            if (e.NewItems is not null) foreach (DrawingDataGridColumn column in e.NewItems) ObserveColumn(column);
        }
        CancelEdit();
        if (_distinct is not null && !Columns.Contains(_distinct.Column)) CloseDistinctEditor();
        _part?.MarkColumnsDirty();
        PruneColumnFilters();
        if (SortDescriptions.Any(sort => !Columns.Contains(sort.Column))) SortByColumns(SortDescriptions.Where(sort => Columns.Contains(sort.Column)));
        CurrentColumnIndex = Math.Min(CurrentColumnIndex, Math.Max(0, Columns.Count - 1));
        _part?.InvalidateColumns(); InvalidateMeasure();
        if (cellsChanged) NotifyCellRangeChanged();
    }
    private void ColumnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsDisposed || DrawingDataGridColumn.IsDerivedState(e.PropertyName)) return;
        _headerDepth = null;
        if (e.PropertyName == nameof(DrawingDataGridColumn.IsVisible)) RetireMerges();
        if (e.PropertyName == nameof(DrawingDataGridColumn.Binding)) PruneColumnFilters();
        if (e.PropertyName == nameof(DrawingDataGridColumn.DistinctEqualityComparer) && ColumnFilters.Any(f => f.Column == sender && f.Values is not null))
            RefreshItems();
        else if (_distinct is not null && sender == _distinct.Column)
        {
            if (!Columns.Contains(_distinct.Column) || !_distinct.Column.CanUserFilter) CloseDistinctEditor();
            else if (e.PropertyName is nameof(DrawingDataGridColumn.DistinctLabel) or nameof(DrawingDataGridColumn.DistinctComparer)
                or nameof(DrawingDataGridColumn.DistinctEqualityComparer) or nameof(DrawingDataGridColumn.Binding)
                or nameof(DrawingDataGridColumn.StringFormat)) _distinct.Refresh();
        }
        AdvanceTableRevision();
        if (ReferenceEquals(_editingCell?.Column, sender)) CancelEdit();
        if (SortDescriptions.Any(sort => ReferenceEquals(sort.Column, sender)) && e.PropertyName is nameof(DrawingDataGridColumn.Binding) or nameof(DrawingDataGridColumn.CustomSortComparer)) SortByColumns(SortDescriptions.Where(sort => sort.Column.SortAccessor is not null));
        _part?.InvalidateColumns(); InvalidateMeasure();
    }
    private void ObserveColumn(DrawingDataGridColumn column)
    {
        if (!_observedColumns.ContainsKey(column)) _observedColumns.Add(column,
            new DrawingWeakPropertySubscription<DrawingDataGrid>(column, this, static (grid, sender, args, _) => grid.ColumnChanged(sender, args)));
    }
    public void SortBy(DrawingDataGridColumn? column, ListSortDirection direction = ListSortDirection.Ascending)
    {
        if (direction is not (ListSortDirection.Ascending or ListSortDirection.Descending)) throw new ArgumentOutOfRangeException(nameof(direction));
        SortByColumns(column is null ? Array.Empty<DrawingDataGridSortDescription>() : new[] { new DrawingDataGridSortDescription(column, direction) });
    }
    private (IDrawingDataGridValueAccessor Accessor, ListSortDirection Direction)[] SortKeys() => SortDescriptions.Select(sort => (sort.Column.SortAccessor!, sort.Direction)).ToArray();
    public void SortByColumns(IEnumerable<DrawingDataGridSortDescription> descriptions)
    {
        if (IsDisposed) return;
        if (descriptions is null) throw new ArgumentNullException(nameof(descriptions));
        var sorts = descriptions.ToArray(); var seen = new HashSet<DrawingDataGridColumn>();
        if (_pagedItems is not null && sorts.Length > 0) throw new InvalidOperationException("Remote sorting must use the provider query, not local placeholder sorting.");
        foreach (var sort in sorts)
            if (sort is null || !Columns.Contains(sort.Column) || sort.Column.SortAccessor is null || !seen.Add(sort.Column)) throw new ArgumentException("Sort keys require distinct declared columns with value accessors.", nameof(descriptions));
        if (IsRowEditing && !CancelRowEdit()) return;
        CancelEdit(); using var update = DrawingUpdates.Begin(this);
        // Preserve selected source occurrences, not merely equals-equal row values.
        var selected = SelectedIndexes.Select(i => _view?.SourceIndex(i) ?? i).ToArray();
        var currentSource = CurrentRowIndex < 0 ? -1 : _view?.SourceIndex(CurrentRowIndex) ?? CurrentRowIndex;
        void PublishSort()
        { SortDescriptions = Array.AsReadOnly(sorts); SortColumn = sorts.FirstOrDefault()?.Column; SortDirection = sorts.FirstOrDefault()?.Direction ?? ListSortDirection.Ascending; }
        if (_view is not null) _view.Sort(sorts.Select(sort => (sort.Column.SortAccessor!, sort.Direction)).ToArray(), PublishSort);
        else PublishSort();
        RestoreSourceSelection(selected);
        if (_view?.ViewIndex(currentSource) is int current && current >= 0) MoveSelectionCursor(current);
        ObserveGroups(); InvalidateRowLayout();
        _part?.Refresh();
        RaisePropertyChanged(nameof(SortDescriptions));
    }
    private void RestoreSourceSelection(IEnumerable<int> selected)
    {
        if (!IsDisposed) RestoreSelectionIndexes(selected.Select(source => _view?.ViewIndex(source) ?? -1).Where(index => index >= 0));
    }
    internal void SortHeader(DrawingDataGridColumn column, bool append = false)
    {
        if (!CanUserSortColumns || !column.CanUserSort || column.SortAccessor is null || _pagedItems is not null) return;
        var existing = SortDescriptions.FirstOrDefault(sort => ReferenceEquals(sort.Column, column));
        var direction = existing?.Direction == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        if (!append) { SortBy(column, direction); return; }
        var sorts = SortDescriptions.ToList(); var index = sorts.FindIndex(sort => ReferenceEquals(sort.Column, column));
        var next = new DrawingDataGridSortDescription(column, direction);
        if (index >= 0) sorts[index] = next; else sorts.Add(next);
        SortByColumns(sorts);
    }
    public override void ScrollIntoView(int index)
    {
        if (index < 0 || index >= Rows.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (Columns.Count > 0) ScrollIntoView(index, Math.Min(CurrentColumnIndex, Columns.Count - 1));
    }
    public void ScrollIntoView(int rowIndex, int columnIndex)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count) throw new ArgumentOutOfRangeException(nameof(rowIndex));
        if (columnIndex < 0 || columnIndex >= Columns.Count) throw new ArgumentOutOfRangeException(nameof(columnIndex));
        ExpandRowGroups(rowIndex);
        _part?.ScrollIntoView(rowIndex, columnIndex);
    }
    public void ScrollTo(double horizontalOffset, double verticalOffset)
    {
        if (!DrawingRangeBase.Finite(horizontalOffset) || !DrawingRangeBase.Finite(verticalOffset) || horizontalOffset < 0 || verticalOffset < 0) throw new ArgumentOutOfRangeException(nameof(horizontalOffset));
        _part?.ScrollTo(horizontalOffset, verticalOffset);
    }
    // A pointer already hit a visible cell. Revealing the whole grid at focus
    // would move an enclosing page underneath the in-flight touch gesture.
    private void FocusFromPointer()
    {
        if (VisualRoot is DrawingScene scene) scene.RequestFocusWithoutReveal(this);
        else Focus();
    }
    protected override void PointerSelect(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled) return;
        for (var node = args.OriginalSource; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
        {
            if (node is not IDrawingDataGridCellPresentation && (node is IDrawingPointerInputOwner || node.Focusable)) return;
            if (node is IDrawingDataGridCellPresentation cell && IsActiveCell(cell))
            {
                if (args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left) return;
                if (IsEditing && !ReferenceEquals(_editingCell, cell) && !CommitEdit()) { args.Handled = true; return; }
                if (SelectionUnit == DrawingDataGridSelectionUnit.Cell)
                {
                    if (!RequestCell(cell.RowIndex, cell.ColumnIndex, args.Pointer.Modifiers,
                        DrawingSelectionRequestedEventArgs.FromModifiers(args.Pointer.Modifiers), fromPointer: true))
                    { args.Handled = true; return; }
                    if (args.Pointer.Device == PointerDeviceType.Mouse && args.OriginalSource is { } source &&
                        VisualRoot is IDrawingPointerCapture capture && capture.TryTransferPointerCapture(args.Pointer.PointerId ?? 0, source, this))
                        _cellPointer = args.Pointer.PointerId ?? 0;
                    FocusFromPointer(); args.Handled = args.Pointer.Device == PointerDeviceType.Mouse; return;
                }
                if (!RequestSelection(cell.RowIndex, args.Pointer.Modifiers, column: cell.ColumnIndex))
                { args.Handled = true; return; }
                FocusFromPointer(); args.Handled = args.Pointer.Device == PointerDeviceType.Mouse;
                return;
            }
        }
        base.PointerSelect(sender, args);
    }
    internal override void SetSelectionColumn(int column) => CurrentColumnIndex = column;

    private bool RequestCell(int row, int column, ModifierKeys modifiers, DrawingSelectionAction proposed, bool fromPointer = false)
    {
        if (row < 0 || row >= Rows.Count || column < 0 || column >= Columns.Count) return false;
        var target = Columns[column];
        var action = ResolveSelection(row, modifiers, proposed, _cellAnchorRow, column);
        if (action is null || SelectionUnit != DrawingDataGridSelectionUnit.Cell || column >= Columns.Count ||
            !ReferenceEquals(Columns[column], target) || row >= Rows.Count) return false;
        if (action == DrawingSelectionAction.SelectAll)
        {
            SelectCells(0, 0, Rows.Count - 1, Columns.Count - 1);
            return false; // A whole-grid operation must not start a drag.
        }
        if (action == DrawingSelectionAction.MoveCurrent)
        {
            CurrentColumnIndex = column;
            MoveSelectionCursor(row);
            return false;
        }
        if (fromPointer) CurrentColumnIndex = column;
        BeginCellSelectionGesture(row, column, action is DrawingSelectionAction.Extend or DrawingSelectionAction.AppendRange,
            action is DrawingSelectionAction.Toggle or DrawingSelectionAction.AppendRange);
        return !IsDisposed;
    }

    internal override bool AcceptsSelectionKey(Key key, KeyEventArgs? input) => IsEditing
        ? key is Key.Enter or Key.Tab or Key.Escape
        : IsFocused && key is not (Key.Tab or Key.Escape);
    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.IsComposing || !IsInputEnabled) return;
        if (IsEditing)
        {
            e.Handled = true;
            if (SelectionKeyBindings.ActionKey(e) == Key.Escape) CancelEdit();
            else if (!CommitEdit()) return;
            Focus();
            if (SelectionKeyBindings.ActionKey(e) == Key.Tab) MoveColumn((e.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            return;
        }
        if (SelectionKeyBindings.ActionKey(e) is Key.C or Key.V or Key.A)
        {
            if (SelectionKeyBindings.ActionKey(e) == Key.C && ClipboardCopyMode != DataGridClipboardCopyMode.None) { e.Handled = true; _ = CopyAsync(ClipboardCopyMode == DataGridClipboardCopyMode.IncludeHeader); return; }
            if (SelectionKeyBindings.ActionKey(e) == Key.V) { e.Handled = true; _ = PasteAsync(); return; }
            if (SelectionKeyBindings.ActionKey(e) == Key.A && SelectionUnit == DrawingDataGridSelectionUnit.Cell && Rows.Count > 0 && Columns.Count > 0) {
                RequestCell(Math.Max(0, CurrentRowIndex), CurrentColumnIndex, e.Modifiers, DrawingSelectionAction.SelectAll);
                e.Handled = true; return;
            }
        }
        if (SelectionUnit == DrawingDataGridSelectionUnit.Cell && Rows.Count > 0 && Columns.Count > 0 && SelectionKeyBindings.ActionKey(e) is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown)
        {
            var row = Math.Max(0, Math.Min(Rows.Count - 1, CurrentRowIndex + (SelectionKeyBindings.ActionKey(e) == Key.Up ? -1 : SelectionKeyBindings.ActionKey(e) == Key.Down ? 1 : 0)));
            var column = CurrentColumnIndex;
            if (GetMerge(Math.Max(0, CurrentRowIndex), column) is { } currentMerge)
            {
                if (SelectionKeyBindings.ActionKey(e) == Key.Down) row = Math.Min(Rows.Count - 1, currentMerge.LastRow + 1);
                if (SelectionKeyBindings.ActionKey(e) == Key.Up) row = Math.Max(0, currentMerge.Row - 1);
                if (SelectionKeyBindings.ActionKey(e) is Key.Left or Key.Right)
                    column = DrawingFlowLayout.HorizontalStep(this, SelectionKeyBindings.ActionKey(e) == Key.Left ? -1 : 1) > 0 ? currentMerge.LastColumn : currentMerge.Column;
            }
            if (SelectionKeyBindings.ActionKey(e) is Key.Left or Key.Right) { var delta = DrawingFlowLayout.HorizontalStep(this, SelectionKeyBindings.ActionKey(e) == Key.Left ? -1 : 1); do { column += delta; } while (column >= 0 && column < Columns.Count && !Columns[column].IsVisible); }
            if (SelectionKeyBindings.ActionKey(e) is Key.Home or Key.End)
            {
                column = SelectionKeyBindings.ActionKey(e) == Key.Home ? 0 : Columns.Count - 1;
                var delta = SelectionKeyBindings.ActionKey(e) == Key.Home ? 1 : -1; while (column >= 0 && column < Columns.Count && !Columns[column].IsVisible) column += delta;
                if (e.Modifiers.HasPrimary()) row = SelectionKeyBindings.ActionKey(e) == Key.Home ? 0 : Rows.Count - 1;
            }
            if (SelectionKeyBindings.ActionKey(e) is Key.PageUp or Key.PageDown)
                row = Math.Max(0, Math.Min(Rows.Count - 1, row + (SelectionKeyBindings.ActionKey(e) == Key.PageUp ? -1 : 1) * Math.Max(1, (int)((_part?.BodyHeight ?? RowHeight) / RowHeight))));
            if (column >= 0 && column < Columns.Count && RequestCell(row, column, e.Modifiers,
                (e.Modifiers & ModifierKeys.Shift) != 0 ? DrawingSelectionAction.Extend : DrawingSelectionAction.Replace))
                ScrollIntoView(row, column);
            e.Handled = true; return;
        }
        if (SelectionKeyBindings.ActionKey(e) is Key.F2 or Key.Enter) { if (e.Modifiers == ModifierKeys.None) e.Handled = BeginEdit(); return; }
        if (SelectionKeyBindings.ActionKey(e) is Key.Left or Key.Right) { MoveColumn(DrawingFlowLayout.HorizontalStep(this, SelectionKeyBindings.ActionKey(e) == Key.Left ? -1 : 1)); e.Handled = true; return; }
        base.HandleKey(e);
        if (e.Handled) SynchronizeContainers();
    }
    private void MoveColumn(int delta)
    {
        var column = CurrentColumnIndex + delta;
        while (column >= 0 && column < Columns.Count && !Columns[column].IsVisible) column += delta;
        if (column < 0 || column >= Columns.Count) return;
        CurrentColumnIndex = column;
        if (CurrentRowIndex >= 0) ScrollIntoView(CurrentRowIndex, column);
    }
    public bool BeginEdit()
    {
        if (_beginningEdit || IsDisposed || !IsInputEnabled || IsReadOnly || CurrentRowIndex < 0 || CurrentColumnIndex >= Columns.Count) return false;
        if (IsRowEditing && _rowEditIndex != CurrentRowIndex || _pagedItems is not null && !_pagedItems.IsLoaded(CurrentRowIndex)) return false;
        if (IsEditing) return true;
        if (GetMerge(CurrentRowIndex, CurrentColumnIndex) is { } merge) { CurrentColumnIndex = merge.Column; MoveSelectionCursor(merge.Row); }
        if (!IsRowLoaded(CurrentRowIndex)) return false;
        var column = Columns[CurrentColumnIndex];
        if (!column.IsVisible || column.IsReadOnly || column.Binding?.CanWrite != true || column.CellTemplate is not null && column.CellEditingTemplate is null) return false;
        ScrollIntoView(CurrentRowIndex, CurrentColumnIndex);
        var presentedCell = _part?.FindPresentedCell(CurrentRowIndex, CurrentColumnIndex);
        if (presentedCell is null || !IsActiveCell(presentedCell)) return false;
        if (presentedCell is not IDrawingDataGridCellEditHost cell)
            throw new InvalidOperationException("An editable presenter must provide IDrawingDataGridCellEditHost for editable cells.");
        _beginningEdit = true;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            var revision = _dataRevision;
            var item = cell.DataContext; var rowIndex = cell.RowIndex; var binding = column.Binding;
            var value = binding.Read(item);
            var context = new DrawingDataGridEditContext(item, value, column, rowIndex, binding.Format(value, null, CultureInfo.CurrentCulture));
            var beginning = new DrawingDataGridCellEditEventArgs(context); BeginningEdit?.Invoke(this, beginning);
            bool StillCurrent() => !IsDisposed && !cell.IsDisposed && revision == _dataRevision && CurrentRowIndex == context.RowIndex &&
                CurrentColumnIndex >= 0 && CurrentColumnIndex < Columns.Count && ReferenceEquals(Columns[CurrentColumnIndex], column) &&
                ReferenceEquals(_part?.FindPresentedCell(context.RowIndex, CurrentColumnIndex), cell) && IsActiveCell(cell) && IsInputEnabled && !IsReadOnly && !column.IsReadOnly;
            if (beginning.Cancel || !StillCurrent()) return false;
            var visual = column.CellEditingTemplate is { } template ? DrawingTree.CreateDataTemplate(template, context, cell)
                : new DrawingTextBox { Text = context.Text, CaretIndex = context.Text.Length, AutomationName = column.Header };
            if (!StillCurrent())
            { DrawingTemplatedControl.DisposeGeneratedContent(visual); return false; }
            var editor = visual as IDrawingTextEditorPart ?? DrawingTemplatedControl.EnumerateGeneratedTree(visual).OfType<IDrawingTextEditorPart>().FirstOrDefault();
            _editingCell = cell; _editor = editor; _editVisual = visual; _editContext = context;
            try
            {
                SetEditError(null);
                if (!StillCurrent() || !ReferenceEquals(_editContext, context)) { CloseEditor(); return false; }
                cell.ShowEditor(visual); RaisePropertyChanged(nameof(IsEditing));
                if (!StillCurrent() || !ReferenceEquals(_editContext, context)) { CloseEditor(); return false; }
                if (editor is IDrawingTextEditorValidationPart validation)
                {
                    var observation = validation.ObserveValidation(cell.ValidationSource, cell.ValidationProperty)
                        ?? throw new InvalidOperationException("Validation observation must return a lease.");
                    if (ReferenceEquals(_editContext, context) && StillCurrent()) _editorValidation = observation; else observation.Dispose();
                }
                if (editor is not null && ReferenceEquals(_editContext, context) && StillCurrent())
                {
                    var reservation = editor.RegisterKeyReservation(key => ReferenceEquals(_editContext, context) &&
                        !IsDisposed && IsInputEnabled && !key.IsComposing && editor.EditingState?.Composition is null && key.Key is Key.Enter or Key.Tab or Key.Escape)
                        ?? throw new InvalidOperationException("Key reservation must return a lease.");
                    if (ReferenceEquals(_editContext, context) && StillCurrent()) _editKeyReservation = reservation; else reservation.Dispose();
                }
                if (ReferenceEquals(_editContext, context) && StillCurrent()) PreparingCellForEdit?.Invoke(this, new(context, visual));
            }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                if (ReferenceEquals(_editContext, context)) cleanup.Run(CloseEditor);
                cleanup.ThrowIfAny(); throw;
            }
            if (!ReferenceEquals(_editContext, context)) return false;
            if (visual.IsDisposed || !StillCurrent()) { CloseEditor(); return false; }
            if (editor is not null) { editor.Focus(); if (!editor.IsDisposed && ReferenceEquals(_editContext, context)) editor.Selection = new(0, editor.Text.Length); }
            else visual.Focus();
            return !IsDisposed && ReferenceEquals(_editContext, context) && IsEditing;
        }
        finally { _beginningEdit = false; }
    }
    public bool CommitEdit()
    {
        if (_committing) return false;
        if (_editingCell is not { } cell || _editContext is not { } context) return true;
        if (_editor?.EditingState?.Composition is not null) return false;
        _committing = true;
        try
        {
            string? error = null;
            if (cell.Column?.CellEditingTemplate is null && _editor is { } editor) context.Text = editor.Text;
            var ending = new DrawingDataGridCellEditEventArgs(context, _editVisual, isCommit: true); CellEditEnding?.Invoke(this, ending);
            if (ending.Cancel || IsDisposed || cell.IsDisposed || !ReferenceEquals(_editContext, context) || !ReferenceEquals(_editingCell, cell) || !IsActiveCell(cell)) return false;
            if (cell.Column?.Binding is not { } binding || !binding.TryWrite(cell.DataContext, context.Text, CultureInfo.CurrentCulture, out error))
            { SetEditError(error ?? "The cell is read-only."); return false; }
            var modelErrors = DataValidationObserver.ReadErrors(cell.ValidationSource, cell.ValidationProperty);
            if (modelErrors.Count != 0) { SetEditError(string.Join("\n", modelErrors.Select(value => value.Message))); return false; }
            if (!IsDisposed) { CloseEditor(); CellEditEnded?.Invoke(this, EventArgs.Empty); if (!IsRowEditing) RefreshCommittedValues(); }
            return true;
        }
        finally { _committing = false; }
    }
    private void SetEditError(string? error)
    {
        EditError = error;
        SetValue(IsValidKey, error is null);
        if (_editingCell is { IsDisposed: false } cell)
        {
            cell.PresentValidation(this, error);
        }
        if (_editor is IDrawingTextEditorValidationPart { IsDisposed: false } editor)
            editor.PresentValidation(this, error);
        SetValidationErrors(CurrentColumnIndexProperty, this, error is null ? [] : [new(error)]);
        RaisePropertyChanged(nameof(EditError));
    }
    public void CancelEdit()
    {
        if (_cancelingEdit) { CloseEditor(); return; }
        _cancelingEdit = true;
        try { if (_editContext is { } context && !_committing && !IsDisposed) CellEditEnding?.Invoke(this, new(context, _editVisual)); }
        finally { try { CloseEditor(); } finally { _cancelingEdit = false; } }
    }
    private void CloseEditor()
    {
        var cell = _editingCell; var editor = _editor; var visual = _editVisual; _editingCell = null; _editor = null; _editVisual = null; _editContext = null;
        var hadFocus = editor?.IsFocused == true;
        var cleanup = new DrawingNotificationBatch();
        if (_editKeyReservation is { } reservation) { _editKeyReservation = null; cleanup.Run(reservation.Dispose); }
        if (_editorValidation is { } validation) { _editorValidation = null; cleanup.Run(validation.Dispose); }
        if (cell is not null) cleanup.Run(() => cell.PresentValidation(this, null));
        if (visual is not null) cleanup.Run(() => DrawingTemplatedControl.DisposeGeneratedContent(visual));
        if (cell is { IsDisposed: false }) cleanup.Run(cell.HideEditor);
        if (cell is not null && !IsDisposed) cleanup.Run(() => { SetEditError(null); RaisePropertyChanged(nameof(IsEditing)); });
        if (hadFocus && !IsDisposed) cleanup.Run(() => Focus());
        cleanup.ThrowIfAny();
    }
    internal void CancelEditForRecycle(IDrawingDataGridCellPresentation cell) { if (ReferenceEquals(_editingCell, cell)) CancelEdit(); }
    protected override void ValidateTemplateCapabilities(DrawingNameScope scope, string? mode, bool value)
    {
        base.ValidateTemplateCapabilities(scope, mode, value);
        if (MergedCells.Count > 0 && scope.Find<IDrawingDataGridPresenter>("PART_DataGridPresenter") is not IDrawingDataGridSpansPresenter { SupportsMergedCells: true })
            throw new NotSupportedException("This template presenter does not support merged cells.");
        if (HeaderGroupDepth > 0 && scope.Find<IDrawingDataGridPresenter>("PART_DataGridPresenter") is not IDrawingDataGridSpansPresenter { SupportsHeaderGroups: true })
            throw new NotSupportedException("This template presenter does not support grouped headers.");
        var readOnly = mode == nameof(IsReadOnly) ? value : IsReadOnly;
        if (!readOnly && scope.Find<IDrawingDataGridPresenter>("PART_DataGridPresenter") is { SupportsEditing: false })
            throw new DrawingTemplatePartException("PART_DataGridPresenter", typeof(IDrawingDataGridPresenter), nameof(IsReadOnly), "does not support editable mode; set IsReadOnly or supply editing hosts");
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        var part = e.NameScope.Find<IDrawingDataGridPresenter>("PART_DataGridPresenter");
        if (part is not null)
        {
            var context = new DataGridPresentationContext(this); _part = part; _gridContext = context;
            var attachment = DrawingPresenterAttachment.Attach(this, part, () =>
            {
                if (ReferenceEquals(_gridContext, context)) { _gridContext = null; _gridPresentation = null; _part = null; }
                context.Dispose(); CancelEdit();
            }, () => part.Attach(context));
            if (context.IsActive) _gridPresentation = attachment; else attachment.Dispose();
        }
        _horizontal = e.NameScope.Find<DrawingScrollBar>("PART_HorizontalScrollBar"); _vertical = e.NameScope.Find<DrawingScrollBar>("PART_VerticalScrollBar");
        _horizontalForcedShown = _verticalForcedShown = false; UpdateScrollBarVisibility();
        if (_horizontal is not null) { _horizontal.ValueSetCompleted += BarChanged; _horizontal.Scroll += HorizontalBarScrolled; }
        if (_vertical is not null) { _vertical.ValueSetCompleted += BarChanged; _vertical.Scroll += VerticalBarScrolled; }
        foreach (var bar in new[] { _horizontal, _vertical })
            if (bar is not null)
            {
                _scrollBarInput.Add(DrawingTree.AddHandler(bar, DrawingInputRoutedEvents.PointerReleased, (_, _) => _part?.FlushPendingScroll(), handledEventsToo: true));
                _scrollBarInput.Add(DrawingTree.AddHandler(bar, DrawingInputRoutedEvents.PointerCancelled, (_, _) => _part?.FlushPendingScroll(), handledEventsToo: true));
            }
        SynchronizeBars();
    }
    internal void SynchronizeBars()
    {
        if (_syncBars || IsDisposed || _part is not { } part) return;
        _syncBars = true;
        try
        {
            SetValue(CanScrollHorizontalKey, !IsHorizontalScrollDisabled && part.ScrollingExtentWidth > part.ScrollingViewportWidth && part.ScrollingViewportWidth > 0);
            if (IsDisposed || !ReferenceEquals(_part, part)) return;
            SetValue(CanScrollVerticalKey, !IsVerticalScrollDisabled && RowExtent > part.BodyHeight && part.BodyHeight > 0);
            if (IsDisposed || !ReferenceEquals(_part, part)) return;
            void Sync(DrawingScrollBar? bar, double extent, double viewport, double offset)
            {
                if (bar is not { IsDisposed: false }) return;
                bar.Maximum = Math.Max(0, extent - viewport); bar.ViewportSize = viewport; bar.LargeChange = Math.Max(1, viewport); bar.SmallChange = RowHeight;
                bar.Value = offset;
            }
            Sync(_horizontal, part.ScrollingViewportWidth > 0 ? part.ScrollingExtentWidth : 0, part.ScrollingViewportWidth, part.HorizontalOffset);
            Sync(_vertical, RowExtent, part.BodyHeight, part.VerticalOffset);
        }
        finally { _syncBars = false; }
    }
    private void BarChanged(object? sender, EventArgs e)
    { if (!_syncBars && _part is { } part) part.ScrollFromBar(_horizontal?.Value ?? part.HorizontalOffset, _vertical?.Value ?? part.VerticalOffset, (sender as DrawingScrollBar)?.IsDragging == true); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsEnabledProperty || property == CanUserFilterColumnsProperty) _distinct?.UpdateCommands();
        if (property == HorizontalContentAlignmentProperty || property == VerticalContentAlignmentProperty) _part?.RefreshAlignment();
    }
    protected override void OnEffectiveInputStateChanged()
    {
        base.OnEffectiveInputStateChanged();
        _distinct?.UpdateCommands();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        EndRangeDrag();
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(CancelEdit);
        if (_horizontal is not null) { _horizontal.ValueSetCompleted -= BarChanged; _horizontal.Scroll -= HorizontalBarScrolled; }
        if (_vertical is not null) { _vertical.ValueSetCompleted -= BarChanged; _vertical.Scroll -= VerticalBarScrolled; }
        foreach (var input in _scrollBarInput) cleanup.Run(input.Dispose); _scrollBarInput.Clear();
        var part = _part; _horizontal = _vertical = null; _part = null;
        cleanup.Dispose(_gridPresentation); _gridPresentation = null;
        cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    protected override void OnDispose()
    {
        SetLiveObservation(false);
        CloseDistinctEditor();
        CancelExports();
        EndRangeDrag();
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("DataGrid.Retire", AutomationName ?? nameof(DrawingDataGrid));
        // Retiring owned rows/cells must not reevaluate their styles between
        // individual removals. Flush once after the generated grid tree is gone.
        // Tree, binding and public disposal notifications remain synchronous.
        using var styles = DrawingStyles.BeginUpdate();
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => RestoreRowEdit(refresh: false)); cleanup.Run(CancelEdit); cleanup.Run(_editorKeys.Dispose);
        foreach (var input in _cellRangeInput) cleanup.Run(input.Dispose); _cellRangeInput.Clear(); Columns.CollectionChanged -= ColumnsChanged;
        cleanup.Dispose(_mergeDeclarationsLease); _mergeDeclarationsLease = null;
        cleanup.Dispose(_groupDeclarationsLease); _groupDeclarationsLease = null;
        cleanup.Dispose(_detailsDeclarationsLease); _detailsDeclarationsLease = null;
        foreach (var subscription in _observedColumns.Values) cleanup.Run(subscription.Dispose);
        _observedColumns.Clear();
        if (_view is not null) cleanup.Run(_view.Dispose); _view = null;
        if (_pageSubscription is not null) cleanup.Run(_pageSubscription.Dispose); _pageSubscription = null; _pagedItems = null;
        foreach (var subscription in _observedGroups.Values) cleanup.Run(subscription.Dispose); _observedGroups.Clear();
        cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny();
    }
    private void PageLoaded(object? sender, DataPageLoadedEventArgs args)
    {
        if (IsDisposed || !ReferenceEquals(sender, _pagedItems)) return;
        AdvanceTableRevision();
        PublishVisibleCount();
        RefreshPageRowHeights(args.StartIndex, args.Count);
        if (!IsDisposed && ReferenceEquals(sender, _pagedItems)) _part?.RefreshPage(args.StartIndex, args.Count);
    }
    internal void RequestPageRange(int start, int count)
    {
        if (_pagedItems is IAsyncIndexedRanges ranges && count > 0 && MergedCells.Count > 0)
        {
            var demands = new List<DataIndexRange> { new(start, count) };
            foreach (var merge in MergedCells)
                if (merge.Row < start && merge.LastRow >= start && GetMergeFragments(merge).Any(fragment => fragment.FirstRow < (long)start + count && fragment.LastRow >= start))
                    demands.Add(new(merge.Row, 1));
            ranges.RequestRanges(demands);
        }
        else _pagedItems?.RequestRange(start, count);
    }
    private void EndRangeDrag() { _cellPointer = null; _part?.EndSelectionDrag(); }
    internal void UpdateDraggedRange(Point position)
    {
        if (_cellPointer is null || _part is not { } part || !IsInputEnabled || part.LayoutRect.Width <= 0 || part.BodyHeight <= 0) return;
        var point = new Point(Math.Max(0, Math.Min(part.LayoutRect.Width - .001, position.X)),
            Math.Max(TotalColumnHeaderHeight, Math.Min(part.LayoutRect.Height - .001, position.Y)));
        if (part.HitCell(point) is { } cell && IsActiveCell(cell) && _cellAnchorRow >= 0 && _cellAnchorColumn >= 0)
            UpdateCellSelectionGesture(cell.RowIndex, cell.ColumnIndex);
    }
}
