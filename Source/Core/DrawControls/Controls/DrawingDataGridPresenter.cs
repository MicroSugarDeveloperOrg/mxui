using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Viewport-local two-axis realization. No nodes are allocated for offscreen data.</summary>
public partial class DrawingDataGridPresenter : DrawingPanel, IDrawingDataGridFragmentPresenter
{
    public static readonly RoutedCommand ScrollWheelCommand = new("ScrollWheel", typeof(DrawingDataGridPresenter));
    static DrawingDataGridPresenter()
    {
        InputDefaults.Register(typeof(DrawingDataGridPresenter), static () => new[] { new PointerBinding
        {
            Gesture = new PointerGesture(PointerGestureAction.Wheel, modifiers: null, devices: PointerGestureDevices.All),
            Command = ScrollWheelCommand
        } });
        CommandManager.RegisterClassCommandBinding(typeof(DrawingDataGridPresenter), new CommandBinding(ScrollWheelCommand,
            static (_, e) =>
            {
                e.Handled = false;
                if (e.Pointer is not { } pointer) return;
                ((DrawingDataGridPresenter)e.Source).Wheel(pointer);
                e.Handled = pointer.Handled;
            }));
    }

    public override Type? ChildClipStateOwner => typeof(DrawingDataGridPresenter);
    // The viewport measures from its constraints/owner, never from realized rows.
    // Keep recycling and cell text changes inside it. Custom derived layouts may
    // depend on child desired sizes and therefore retain ordinary propagation.
    protected override bool ContainsChildMeasureInvalidation => GetType() == typeof(DrawingDataGridPresenter);
    protected override bool ContainsChildArrangeInvalidation => GetType() == typeof(DrawingDataGridPresenter);
    internal readonly struct ColumnSlot(int index, double left, double width, bool frozen)
    {
        internal int Index { get; } = index; internal double Left { get; } = left; internal double Width { get; } = width;
        internal bool Frozen { get; } = frozen;
        internal double Position(double offset, double frozenExtent) => Frozen ? Left : Left - frozenExtent - offset;
    }
    private sealed class HeaderPanel : DrawingPanel, IDrawingSemanticTablePartElement
    {
        internal DrawingDataGrid? Owner;
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Row;
        public string? SemanticName => DrawingControlText.Get(this,"Grid.Headers");
        public bool IsSemanticEnabled => IsInputEnabled;
        public IDrawingSemanticTableElement? SemanticTable => Owner;
        public int SemanticRowIndex => -1;
        public int SemanticColumnIndex => -1;
        public bool SemanticIsSelected => false;
        public bool SelectSemantic(bool selected, bool addToSelection = false) => false;
        public bool InvokeSemantic() => false;
    }
    private readonly HeaderPanel _headers = new();
    private readonly DrawingPanel _frozenHeaders = new(), _scrollingHeaders = new();
    private readonly DrawingPanel _body = new();
    // The viewport stays fixed; retained rows share one translated content layer.
    // Rebase occasionally so very large data offsets never become row-local coordinates.
    private readonly DrawingPanel _rowContent = new() { ClipToBounds = false };
    private double _rowAnchorOffset;
    private readonly DrawingDataGridColumnDropIndicator _dropIndicator = new();
    private int _dropColumn = -1;
    private readonly Dictionary<int, DrawingDataGridRow> _rows = new();
    private readonly Dictionary<DrawingDataGridGroup, DrawingDataGridRowGroupHeader> _groupHeaders = new();
    // Presenter-painted appearance in body coordinates: the row background beneath the rows, grid lines above them
    // (below merged cells, which interrupt them). One pass per realized row; no per-cell border nodes.
    private readonly DecorationLayer _rowBackgrounds, _gridLines;
    private sealed class DecorationLayer : DrawingElement
    {
        private readonly DrawingDataGridPresenter _presenter; private readonly bool _lines;
        internal DecorationLayer(DrawingDataGridPresenter presenter, bool lines)
        { _presenter = presenter; _lines = lines; IsHitTestVisible = false; ClipToBounds = true; }
        protected override void OnDraw(IDrawingContext context)
        { if (_lines) _presenter.DrawGridLines(context); else _presenter.DrawRowBackgrounds(context); }
    }
    private int _lastRowLayoutVersion = -1;
    private readonly Dictionary<int, DrawingDataGridColumnHeader> _headerCells = new();
    private readonly Stack<DrawingDataGridRow> _spareRows = new();
    private readonly Stack<DrawingDataGridColumnHeader> _spareHeaders = new();
    private readonly List<ColumnSlot> _columns = new();
    private readonly List<ColumnSlot> _visibleColumns = new();
    private readonly HashSet<int> _visibleColumnIndexes = new();
    private readonly List<int> _retiredRowIndexes = new();
    private readonly Queue<DrawingDataGridRow> _freeRows = new();
    private readonly List<(DrawingDataGridRow Row, int Index, double Top, double CellHeight, double DetailsHeight, bool ArrangeCells)> _preparedRows = new();
    private readonly List<(DrawingButton Header, double Top, double Height)> _preparedGroups = new();
    private readonly Dictionary<DrawingDataGridColumn, double> _autoWidths = new();
    private readonly Dictionary<DrawingDataGridColumn, (string Text, FontDescriptor Font, double Width)> _autoHeaders = new();
    private readonly IDisposable[] _input;
    private bool _columnsDirty = true, _refreshing, _pendingPageRefresh;
    private (double Width, double Height, double X, double Y, double RowHeight, double HeaderHeight, int Count)? _lastViewport;
    private double _columnsWidth = -1;
    private int _columnsVersion, _lastColumnsVersion = -1;
    private int _visibleColumnStart = -1, _visibleColumnEnd = -1;
    private int _lastRowWindowStart = -1, _lastRowWindowEnd = -1;
    private int _frozenColumnCount;
    internal double FrozenExtentWidth { get; private set; }
    internal double FrozenViewportWidth => Math.Min(ContentWidth, FrozenExtentWidth);
    public double ScrollingViewportWidth => Math.Max(0, ContentWidth - FrozenViewportWidth);
    public double ScrollingExtentWidth => Math.Max(0, ExtentWidth - FrozenExtentWidth);
    private double MaximumHorizontalOffset => ScrollingViewportWidth <= 0 || _owner?.IsHorizontalScrollDisabled == true ? 0 : Math.Max(0, ScrollingExtentWidth - ScrollingViewportWidth);
    private long _scrollRequestVersion;
    private IDisposable? _pendingScrollWork;
    private IDrawingElement? _pendingScrollRoot;
    private DrawingDataGrid? _owner;
    private int? _touch;
    private Point _lastTouch, _startTouch;
    private bool _panning;
    private double MaximumVerticalOffset(DrawingDataGrid owner) => owner.IsVerticalScrollDisabled ? 0 : Math.Max(0, owner.RowExtent - BodyHeight);
    /// <summary>Re-applies the offset limits after a scroll bar visibility change (Disabled pins the axis at 0).</summary>
    internal void ReclampOffsets()
    {
        if (_owner is not { IsDisposed: false } owner || IsDisposed) return;
        var x = Math.Min(HorizontalOffset, MaximumHorizontalOffset); var y = Math.Min(VerticalOffset, MaximumVerticalOffset(owner));
        if (x != HorizontalOffset || y != VerticalOffset) SetScrollOffset(x, y, deferVisual: false);
    }
    public double HorizontalOffset { get; private set; }
    public double VerticalOffset { get; private set; }
    public double ExtentWidth { get; private set; }
    public double BodyHeight => Math.Max(0, LayoutRect.Height - (_owner?.TotalColumnHeaderHeight ?? 0));
    public IReadOnlyCollection<DrawingDataGridRow> RealizedRows => _rows.Values;
    public int RealizedCellCount => _rows.Values.Sum(row => row.RealizedCells.Count) + _merged.Count;
    public int RealizedRowCount => _rows.Count;
    public bool SupportsEditing => true;
    public bool SupportsMergedCells => true;
    public bool SupportsHeaderGroups => true;
    private IDrawingDataGridPresentationContext? _presentationContext;
    internal IDrawingDataGridPresentationContext? PresentationContext => _presentationContext;
    public IDisposable Attach(IDrawingDataGridPresentationContext context)
    {
        if (_presentationContext is not null) throw new InvalidOperationException("Presenter is already attached.");
        if (!context.IsActive || context.Scope is not DrawingDataGrid owner) throw new ArgumentException("An active grid context is required.", nameof(context));
        _presentationContext = context;
        try { Attach(owner); return new PresentationLease(this, context); }
        catch { _presentationContext = null; Detach(); throw; }
    }
    private sealed class PresentationLease(DrawingDataGridPresenter presenter, IDrawingDataGridPresentationContext context) : IDisposable
    {
        private DrawingDataGridPresenter? _presenter = presenter;
        public void Dispose()
        { var part = _presenter; _presenter = null; if (part is not null && ReferenceEquals(part._presentationContext, context)) { part._presentationContext = null; part.Detach(); } }
    }
    public IDrawingDataGridCellPresentation? FindPresentedCell(int row, int column) => FindCell(row, column);
    public IDrawingDataGridCellPresentation? HitCell(Point position) => HitPresentedCell(position);
    void IDrawingDataGridPresenter.Refresh(bool force) => Refresh(force);
    void IDrawingDataGridPresenter.InvalidateColumns() => InvalidateColumns();
    void IDrawingDataGridPresenter.MarkColumnsDirty() => MarkColumnsDirty();
    void IDrawingDataGridPresenter.SynchronizeSelection() => SynchronizeSelection();
    void IDrawingDataGridPresenter.RefreshForeground() => RefreshForeground();
    void IDrawingDataGridPresenter.RefreshAlignment() => RefreshAlignment();
    void IDrawingDataGridPresenter.RefreshPage(int start, int count) => RefreshPage(start, count);
    void IDrawingDataGridPresenter.ScrollIntoView(int row, int column) => ScrollIntoView(row, column);
    void IDrawingDataGridPresenter.ScrollFromBar(double x, double y, bool deferVisual) => ScrollFromBar(x, y, deferVisual);
    void IDrawingDataGridPresenter.FlushPendingScroll() => FlushPendingScroll();
    void IDrawingDataGridPresenter.SetSelectionDrag(Point point) => SetSelectionDrag(point);
    void IDrawingDataGridPresenter.EndSelectionDrag() => EndSelectionDrag();
    void IDrawingDataGridPresenter.CancelColumnDrop() => CancelColumnDrop();
    public DrawingDataGridPresenter()
    {
        _headers.Children.Add(_frozenHeaders); _headers.Children.Add(_scrollingHeaders);
        _rowBackgrounds = new DecorationLayer(this, lines: false); _gridLines = new DecorationLayer(this, lines: true);
        _body.Children.Add(_rowBackgrounds); _body.Children.Add(_rowContent); _body.Children.Add(_gridLines);
        _body.Children.Add(_mergedFrozen); _body.Children.Add(_mergedScrolling);
        Children.Add(_headers); Children.Add(_body); InitializeRowHeaders(); Children.Add(_dropIndicator);
        _input = new[]
        {
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, TouchPressed),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, TouchMoved),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, TouchEnded, handledEventsToo: true),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, TouchEnded, handledEventsToo: true)
        };
    }
    internal void Attach(DrawingDataGrid owner) { _owner = owner; _headers.Owner = owner; _dropIndicator.Attach(owner); InvalidateColumns(); }
    internal void Detach() { EndSelectionDrag(); CancelPendingScroll(); CancelColumnDrop(); _owner = null; _headers.Owner = null; _dropIndicator.Attach(null); ClearRows(); _lastViewport = null; }
    internal void InvalidateColumns()
    {
        MarkColumnsDirty(); Refresh(); InvalidateMeasure();
    }
    internal void MarkColumnsDirty() { _autoWidths.Clear(); _autoHeaders.Clear(); _columnsDirty = true; }
    internal void SynchronizeSelection() { foreach (var row in _rows.Values) row.RefreshSelection(); foreach (var cell in _merged.Values) RefreshMergedSelection(cell.Cell); }
    internal void RefreshForeground() { if (_owner is not { } owner) return; foreach (var cell in _merged.Values) cell.Cell.ApplyForeground(owner.Foreground); foreach (var row in _rows.Values) foreach (var cell in row.RealizedCells) cell.ApplyForeground(owner.Foreground); }
    internal void RefreshAlignment() { if (_owner is not { } owner) return; foreach (var cell in _merged.Values) cell.Cell.ApplyAlignment(owner); foreach (var row in _rows.Values) foreach (var cell in row.RealizedCells) cell.ApplyAlignment(owner); }
    internal void RefreshPage(int start, int count)
    {
        if (_refreshing) { _pendingPageRefresh = true; return; }
        if (IsDisposed || _owner is not { IsDisposed: false } owner) return;
        if (_lastRowLayoutVersion != owner.RowLayoutVersion) { Refresh(); return; }
        using var timing = RenderPerformanceDiagnostics.Begin("DataGrid.PageLoaded", owner.AutomationName ?? nameof(DrawingDataGrid));
        using var update = DrawingUpdates.Begin(this);
        using var damage = (VisualRoot as DrawingScene)?.BeginDamageUpdate(this);
        // A provider result only retargets overlapping realized rows. Offscreen page
        // completion must not force header rebinding or whole-viewport realization.
        foreach (var pair in _rows.ToArray())
        {
            if (IsDisposed || owner.IsDisposed || !ReferenceEquals(_owner, owner)) return;
            if (pair.Key < start || pair.Key >= (long)start + count || pair.Key >= owner.Rows.Count || pair.Value.IsDisposed) continue;
            var row = pair.Value; row.Bind(owner, pair.Key, owner.Rows[pair.Key]);
            if (IsDisposed || owner.IsDisposed || row.IsDisposed) return;
            row.ArrangeCells(_visibleColumns, _visibleColumnIndexes, HorizontalOffset, ContentWidth, owner.RowLayout?.RowCellHeight(pair.Key) ?? owner.RowHeight, FrozenExtentWidth, refreshValues: true, membershipChanged: false);
            row.ArrangeDetails(owner, ContentWidth, owner.RowLayout?.RowCellHeight(pair.Key) ?? owner.RowHeight, owner.RowLayout?.RowDetailsHeight(pair.Key) ?? 0, DetailsX(owner), DetailsWidth(owner));
            if (owner.AutoRowHeight) owner.AcceptMeasuredHeight(pair.Key, row.MeasureNaturalCellHeight());
        }
        if (!IsDisposed && !owner.IsDisposed && ReferenceEquals(_owner, owner)) RefreshMerges(owner, force: true);
        // A page completion changes the request revision globally, but does not
        // reread or rebind unrelated rows. Refresh their capability tokens from
        // the retained occurrences only after the affected rows have committed.
        if (!IsDisposed && !owner.IsDisposed && ReferenceEquals(_owner, owner))
            foreach (var row in _rows.Values)
                foreach (var cell in row.RealizedCells) cell.RefreshPresentationIdentity();
    }
    public DrawingDataGridCell? FindCell(int row, int column) => _owner?.GetMerge(row,column) is { } merge ? FindMergedCell(merge, row) : _rows.TryGetValue(row, out var realized) ? realized.FindCell(column) : null;
    internal bool TryGetBoundInputItem(int index, out object? item)
    {
        item = null;
        return _owner is { IsDisposed: false } owner && _rows.TryGetValue(index, out var row) && row.TryGetInputItem(owner, index, out item);
    }
    internal void PreviewColumnDrop(DrawingDataGridColumn column, DrawingDataGridColumnHeader header, Point position, bool presenterCoordinates = false)
    {
        if (_owner is not { IsDisposed: false, CanUserReorderColumns: true } owner) return;
        if (!presenterCoordinates) for (IDrawingElement? node = header; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
        { position = DrawingPresentation.GetTransform(node).TransformPoint(position); position = new(position.X + node.LayoutRect.X, position.Y + node.LayoutRect.Y); }
        _dragColumn = column; _dragHeader = header; _dragPosition = position; ScheduleDrag();
        // Creating the frame lease can synchronously cancel this drag (unmount/focus loss).
        if (IsDisposed || !ReferenceEquals(_dragColumn, column) || !ReferenceEquals(_dragHeader, header)) return;
        var x = Math.Max(0, Math.Min(ContentWidth, (DrawingFlowLayout.IsRightToLeft(this) ? LayoutRect.Width - position.X : position.X) - RowHeaderExtent));
        var target = _visibleColumns.Where(slot => slot.Frozen ? x < FrozenViewportWidth : x >= FrozenViewportWidth)
            .OrderBy(slot => slot.Index).FirstOrDefault(slot => x <= (slot.Frozen ? 0 : FrozenViewportWidth) + slot.Position(HorizontalOffset, FrozenExtentWidth) + slot.Width / 2);
        var after = target.Width <= 0;
        if (target.Width <= 0) target = _visibleColumns.LastOrDefault(slot => slot.Frozen ? x < FrozenViewportWidth : x >= FrozenViewportWidth);
        if (target.Width <= 0) return;
        var sourceIndex = owner.Columns.IndexOf(column); if (sourceIndex < 0) { CancelColumnDrop(); return; }
        var insertion = target.Index + (after ? 1 : 0);
        _dropColumn = Math.Min(owner.Columns.Count - 1, insertion - (sourceIndex < insertion ? 1 : 0));
        var edge = (target.Frozen ? 0 : FrozenViewportWidth) + target.Position(HorizontalOffset, FrozenExtentWidth) + (after ? target.Width : 0);
        _dropIndicator.Update(_dropColumn, RowHeaderExtent + edge);
        if (IsDisposed || !ReferenceEquals(_dragColumn, column) || !ReferenceEquals(_dragHeader, header)) return;
        _dropIndicator.Measure(LayoutRect.Width, LayoutRect.Height);
        _dropIndicator.Arrange(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height));
        InvalidateVisual();
    }
    internal void CompleteColumnDrop(DrawingDataGridColumn column)
    { var target = _dropColumn; CancelColumnDrop(); if (_owner is { } owner && target >= 0 && target < owner.Columns.Count && owner.Columns.Contains(column)) owner.ReorderColumn(owner.Columns.IndexOf(column), target); }
    internal void CancelColumnDrop() { _dropColumn = -1; _dragColumn = null; _dragHeader = null; if (!_selectionDrag) StopDragClock(); _dropIndicator.Update(-1, 0); }
    internal (int Row, int Column)? CellAt(Point position) =>
        HitPresentedCell(position) is { } cell ? (cell.RowIndex, cell.ColumnIndex) : null;
    private DrawingDataGridCell? HitPresentedCell(Point position)
    {
        if (position.Y < (_owner?.TotalColumnHeaderHeight ?? 0)) return null;
        foreach (var merged in _merged.Values)
            if (DrawingItemsViewportHitTesting.TryGeometry(this, merged.Cell, position, out _)) return merged.Cell;
        foreach (var row in _rows.Values)
            foreach (var cell in row.RealizedCells)
                if (DrawingItemsViewportHitTesting.TryGeometry(this, cell, position, out _)) return cell;
        return null;
    }
    public void ScrollTo(double horizontalOffset, double verticalOffset)
        => SetScrollOffset(horizontalOffset, verticalOffset, deferVisual: false);
    internal void ScrollFromBar(double horizontalOffset, double verticalOffset, bool deferVisual)
        => SetScrollOffset(horizontalOffset, verticalOffset, deferVisual);
    private void SetScrollOffset(double horizontalOffset, double verticalOffset, bool deferVisual)
    {
        if (!DrawingRangeBase.Finite(horizontalOffset) || !DrawingRangeBase.Finite(verticalOffset) || horizontalOffset < 0 || verticalOffset < 0) throw new ArgumentOutOfRangeException(nameof(horizontalOffset));
        if (_owner is not { IsDisposed: false } owner || IsDisposed) return;
        _scrollRequestVersion++;
        using var update = DrawingUpdates.Begin(this);
        using var damage = (VisualRoot as DrawingScene)?.BeginDamageUpdate(this);
        if (owner.IsEditing && !owner.CommitEdit()) { owner.SynchronizeBars(); return; }
        EnsureColumns();
        HorizontalOffset = Math.Min(horizontalOffset, MaximumHorizontalOffset);
        VerticalOffset = Math.Min(verticalOffset, MaximumVerticalOffset(owner));
        if (deferVisual && VisualRoot is IDrawingFrameScheduler scheduler)
        {
            if (!ReferenceEquals(_pendingScrollRoot, VisualRoot)) CancelPendingScroll();
            if (_pendingScrollWork is not null)
            { owner.SynchronizeBars(); InvalidateVisual(); return; }
            var root = VisualRoot; _pendingScrollRoot = root;
            IDisposable? work;
            try { work = scheduler.ScheduleBeforeRender(this, FlushPendingScroll, CancelPendingScroll); }
            catch { CancelPendingScroll(); throw; }
            if (work is not null && ReferenceEquals(_pendingScrollRoot, root))
            { _pendingScrollWork = work; owner.SynchronizeBars(); InvalidateVisual(); return; }
            work?.Dispose(); _pendingScrollRoot = null;
        }
        CancelPendingScroll();
        Refresh(force: false);
        // A clamped request may leave the viewport unchanged and skip Refresh. Still
        // publish the accepted offset back to a scrollbar that initiated the request.
        owner.SynchronizeBars(); InvalidateVisual();
    }
    internal void FlushPendingScroll()
    {
        if (_pendingScrollRoot is null) return;
        var root = _pendingScrollRoot; CancelPendingScroll();
        if (IsDisposed || _owner is not { IsDisposed: false } owner || !ReferenceEquals(VisualRoot, root)) return;
        using var update = DrawingUpdates.Begin(this);
        Refresh(force: false); owner.SynchronizeBars(); InvalidateVisual();
    }
    private void CancelPendingScroll()
    { var work = _pendingScrollWork; _pendingScrollWork = null; _pendingScrollRoot = null; work?.Dispose(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        EndSelectionDrag(); CancelColumnDrop();
        var pending = _pendingScrollRoot is not null;
        CancelPendingScroll();
        if (pending && !IsDisposed) InvalidateArrange();
        base.OnVisualRootChanged(e);
    }
    internal void ScrollIntoView(int row, int column)
    {
        if (_owner is not { } owner) return;
        EnsureColumns();
        var y = VerticalOffset; var top = owner.RowLayout?.RowTop(row) ?? row * owner.RowHeight;
        var height = owner.RowLayout?.RowCellHeight(row) ?? owner.RowHeight;
        if (top < y) y = top; else if (top + height > y + BodyHeight) y = Math.Max(0, top + height - BodyHeight);
        ScrollTo(ColumnOffsetIntoView(column), y);
    }
    private double ColumnOffsetIntoView(int column)
    {
        foreach (var slot in _columns)
        {
            if (slot.Index != column) continue;
            if (slot.Frozen) break;
            var left = slot.Left - FrozenExtentWidth;
            if (left < HorizontalOffset) return left;
            if (left + slot.Width > HorizontalOffset + ScrollingViewportWidth)
                return Math.Max(0, left + slot.Width - ScrollingViewportWidth);
            break;
        }
        return HorizontalOffset;
    }
    protected override Size MeasureOverride(Size constraint) => new(
        double.IsInfinity(constraint.Width) ? _owner is { Width: var width } && IsExplicitLayoutLength(width) ? width : 640 : constraint.Width,
        Math.Min(constraint.Height, _owner is { Height: var height } && IsExplicitLayoutLength(height) ? height : double.IsInfinity(constraint.Height) ? 320 : constraint.Height));
    protected override void ArrangeOverride(Size size)
    {
        _headers.IsVisible = _owner?.ShowsColumnHeaders != false;
        var headerHeight = Math.Min(size.Height, _owner?.TotalColumnHeaderHeight ?? 0); var rowHeaders = RowHeaderExtent;
        _headers.Arrange(new Rect(rowHeaders, 0, Math.Max(0, size.Width - rowHeaders), headerHeight));
        _body.Arrange(new Rect(rowHeaders, headerHeight, Math.Max(0, size.Width - rowHeaders), BodyHeight));
        ArrangeRowHeaderFrame(size, _owner?.ShowsColumnHeaders != false ? headerHeight : 0);
        Refresh(force: false);
        _dropIndicator.Measure(size.Width, size.Height);
        _dropIndicator.Arrange(new Rect(0, 0, size.Width, size.Height));
    }
    private void EnsureColumns()
    {
        if (_owner is not { } owner || !_columnsDirty && _columnsWidth == ContentWidth) return;
        var viewportChanged = _columnsWidth != ContentWidth;
        var previousFrozenWidth = FrozenExtentWidth;
        _columnsDirty = false; _columnsWidth = ContentWidth; _columnsVersion++; _columns.Clear();
        double fixedWidth = 0, stars = 0;
        foreach (var column in owner.Columns.Where(c => c.IsVisible))
        { if (column.Width is { IsStar: true, Value: > 0 }) stars += column.Width.Value; else fixedWidth += Width(column, column.Width.IsAuto ? AutoWidth(column) : column.Width.Value); }
        double left = 0; _frozenColumnCount = 0; FrozenExtentWidth = 0;
        for (var i = 0; i < owner.Columns.Count; i++)
        {
            var column = owner.Columns[i]; if (!column.IsVisible) { column.SetActualWidth(0); continue; }
            var width = Width(column, column.Width is { IsStar: true, Value: > 0 } ? Math.Max(0, ContentWidth - fixedWidth) * column.Width.Value / stars : column.Width.IsAuto ? AutoWidth(column) : column.Width.Value);
            var frozen = _columns.Count < owner.FrozenColumnCount;
            _columns.Add(new(i, left, width, frozen)); left += width; column.SetActualWidth(width);
            if (frozen) { _frozenColumnCount++; FrozenExtentWidth = left; }
        }
        ExtentWidth = left;
        if (DrawingTableViewport.NeedsScrollingFallback(ContentWidth, FrozenExtentWidth, ExtentWidth))
        {
            for (var i = 0; i < _frozenColumnCount; i++)
            {
                var slot = _columns[i];
                _columns[i] = new(slot.Index, slot.Left, slot.Width, frozen: false);
            }
            _frozenColumnCount = 0;
            FrozenExtentWidth = 0;
        }
        if (owner.IsEditing && (viewportChanged || FrozenExtentWidth != previousFrozenWidth))
            HorizontalOffset = Math.Min(ColumnOffsetIntoView(owner.CurrentColumnIndex), MaximumHorizontalOffset);
        static double Width(DrawingDataGridColumn column, double value) => Math.Max(column.MinWidth, Math.Min(Math.Max(column.MinWidth, column.MaxWidth), value));
        double AutoWidth(DrawingDataGridColumn column) => _autoWidths.TryGetValue(column, out var width) ? width : Math.Max(column.MinWidth, 80);
    }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (context is not ITextLayoutContext text || _owner is not { IsDisposed: false } owner) return;
        var changed = false;
        // Auto widths grow from visible samples; never enumerate offscreen rows/columns for fitting.
        foreach (var slot in _visibleColumns)
        {
            var column = owner.Columns[slot.Index]; if (!column.Width.IsAuto) continue;
            _headerCells.TryGetValue(slot.Index, out var header);
            var width = 0d;
            if (owner.ShowsColumnHeaders)
            {
                var headerText = header?.Content?.ToString() ?? column.Header?.ToString() ?? "";
                if (header is not null)
                {
                    // WPF DataGridLength.Auto: the realized header's desired width counts its padding, separator and
                    // filter button. A plain text header also counts its text in the font that text renders with
                    // (application text styles included), exact even before the text block has backend metrics.
                    var (desired, chrome, shown) = header.MeasureAutoWidth(HeaderSlot(owner, slot));
                    width = shown is null ? desired : Math.Max(desired, chrome + HeaderTextWidth(column, headerText, shown.EffectiveFont));
                }
                // Not realized yet: estimate the padding, resize grip and optional filter control.
                else width = HeaderTextWidth(column, headerText, EffectiveFont) + 32;
            }
            foreach (var row in _rows.Values) if (row.FindCell(slot.Index) is { } cell) width = Math.Max(width, cell.MeasureAutoWidth(text));
            width = Math.Max(column.MinWidth, Math.Min(Math.Max(column.MinWidth, column.MaxWidth), width));
            if (!_autoWidths.TryGetValue(column, out var previous) || width > previous + 0.5)
            { _autoWidths[column] = Math.Max(width, previous); changed = true; }
        }
        if (changed) { _columnsDirty = true; InvalidateMeasure(); }
        // WPF ColumnHeaderHeight NaN: each automatic header level grows to its tallest realized header (wrapped text,
        // templates); fixed levels are not measured.
        if (owner.ShowsColumnHeaders)
        {
            var depth = owner.HeaderGroupDepth;
            var tallest = new double[depth + 1];
            if (owner.IsColumnHeaderLevelAuto(depth))
                foreach (var header in _headerCells.Values) tallest[depth] = Math.Max(tallest[depth], header.MeasureAutoHeight());
            foreach (var entry in _headerGroups)
                if (entry.Key.Level < depth && owner.IsColumnHeaderLevelAuto(entry.Key.Level))
                    tallest[entry.Key.Level] = Math.Max(tallest[entry.Key.Level], entry.Value.MeasureAutoHeight());
            if (owner.SetAutoColumnHeaderHeights(tallest)) { _columnsDirty = true; InvalidateMeasure(); }
        }

        double HeaderTextWidth(DrawingDataGridColumn column, string headerText, FontDescriptor font)
        {
            if (!_autoHeaders.TryGetValue(column, out var measured) || measured.Text != headerText || !Equals(measured.Font, font))
            {
                using var layout = text.CreateTextLayout(new(headerText, font, new Size(double.PositiveInfinity, double.PositiveInfinity)));
                measured = (headerText, font, layout.Metrics.Size.Width);
                _autoHeaders[column] = measured;
            }
            return measured.Width;
        }
    }
    internal void Refresh(bool force = true)
    {
        if (_refreshing || IsDisposed || _owner is not { IsDisposed: false } owner || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        var viewport = (ContentWidth, LayoutRect.Height, HorizontalOffset, VerticalOffset, owner.RowHeight, owner.TotalColumnHeaderHeight, owner.Rows.Count);
        if (!force && !_columnsDirty && _lastColumnsVersion == _columnsVersion && _lastViewport == viewport && _lastRowLayoutVersion == owner.RowLayoutVersion) return;
        using var timing = RenderPerformanceDiagnostics.Begin("DataGrid.Realize", owner.AutomationName ?? nameof(DrawingDataGrid));
        if (force) CancelPendingScroll();
        using var update = DrawingUpdates.Begin(this);
        _refreshing = true;
        var free = _freeRows;
        try
        {
            EnsureColumns(); HorizontalOffset = Math.Min(HorizontalOffset, MaximumHorizontalOffset);
            _frozenHeaders.Arrange(new Rect(0, 0, FrozenViewportWidth, owner.TotalColumnHeaderHeight));
            _scrollingHeaders.Arrange(new Rect(FrozenViewportWidth, 0, ScrollingViewportWidth, owner.TotalColumnHeaderHeight));
            VerticalOffset = Math.Min(VerticalOffset, MaximumVerticalOffset(owner));
            var rebaseRows = force || _lastViewport is null || Math.Abs(VerticalOffset - _rowAnchorOffset) > Math.Max(BodyHeight, owner.RowHeight * 2);
            if (rebaseRows)
                _rowAnchorOffset = VerticalOffset;
            _rowContent.LocalInkBounds = new Rect(0, 0, ContentWidth, BodyHeight);
            _rowContent.Arrange(new Rect(0, _rowAnchorOffset - VerticalOffset, ContentWidth, BodyHeight));
            TranslateRowHeaders(_rowAnchorOffset - VerticalOffset);
            // Decorations follow every row move, including the translation-only fast path below.
            _rowBackgrounds.Arrange(new Rect(0, 0, ContentWidth, BodyHeight)); _gridLines.Arrange(new Rect(0, 0, ContentWidth, BodyHeight));
            InvalidateDecorations();
            var columnGeometryChanged = force || _lastViewport is not { } previous || _lastColumnsVersion != _columnsVersion || previous.Width != ContentWidth;
            var horizontalChanged = _lastViewport?.X != HorizontalOffset;
            var columnWindowChanged = columnGeometryChanged;
            if (columnGeometryChanged || horizontalChanged)
            {
                var lo = _frozenColumnCount; var hi = _columns.Count;
                var leftEdge = FrozenExtentWidth + HorizontalOffset;
                while (lo < hi) { var mid = lo + (hi - lo) / 2; if (_columns[mid].Left + _columns[mid].Width <= leftEdge) lo = mid + 1; else hi = mid; }
                var first = Math.Max(_frozenColumnCount, lo - 1); var last = first;
                if (ScrollingViewportWidth > 0)
                    while (last < _columns.Count) { var slot = _columns[last++]; if (slot.Left > leftEdge + ScrollingViewportWidth) break; }
                columnWindowChanged |= first != _visibleColumnStart || last != _visibleColumnEnd;
                if (columnWindowChanged)
                {
                    _visibleColumnStart = first; _visibleColumnEnd = last;
                    _visibleColumns.Clear(); _visibleColumnIndexes.Clear();
                    for (var i = 0; i < _frozenColumnCount && _columns[i].Left < FrozenViewportWidth; i++)
                    { _visibleColumns.Add(_columns[i]); _visibleColumnIndexes.Add(_columns[i].Index); }
                    for (var i = first; i < last; i++) { _visibleColumns.Add(_columns[i]); _visibleColumnIndexes.Add(_columns[i].Index); }
                }
            }
            var cellsNeedLayout = columnGeometryChanged || horizontalChanged || _lastViewport?.RowHeight != owner.RowHeight || _lastRowLayoutVersion != owner.RowLayoutVersion;
            if (columnWindowChanged) RefreshHeaders(owner);
            else if (horizontalChanged || _lastViewport?.HeaderHeight != owner.TotalColumnHeaderHeight)
                foreach (var slot in _visibleColumns)
                {
                    if (IsDisposed || owner.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    if (_headerCells.TryGetValue(slot.Index, out var header) && !header.IsDisposed)
                        header.Arrange(HeaderSlot(owner, slot));
                }
            if (IsDisposed || owner.IsDisposed || !ReferenceEquals(_owner, owner)) return;
            RefreshMerges(owner, force);
            if (columnGeometryChanged || horizontalChanged || columnWindowChanged) RefreshHeaderGroups(owner);
            var layout = owner.RowLayout;
            var layoutVersion = owner.RowLayoutVersion;
            var start = layout is null ? Math.Max(0, (int)(VerticalOffset / owner.RowHeight) - 1) : Math.Max(0, layout.At(VerticalOffset) - 1);
            var end = layout is null ? Math.Min(owner.Rows.Count, (int)Math.Ceiling((VerticalOffset + BodyHeight) / owner.RowHeight) + 1) : Math.Min(layout.Entries.Length, layout.At(VerticalOffset + BodyHeight) + 2);
            if (BodyHeight <= 0 || _visibleColumns.Count == 0) end = start = 0;
            // A fixed-height retained window needs only the shared translation.
            // Auto heights, grouping/details, rebasing and any geometry/source
            // change still use the complete realization path below.
            if (layout is null && !owner.AutoRowHeight && !rebaseRows && !cellsNeedLayout && !columnWindowChanged &&
                start == _lastRowWindowStart && end == _lastRowWindowEnd &&
                _lastViewport is { } retained && retained.Height == LayoutRect.Height &&
                retained.HeaderHeight == owner.TotalColumnHeaderHeight && retained.Count == owner.Rows.Count)
            {
                _lastViewport = (ContentWidth, LayoutRect.Height, HorizontalOffset, VerticalOffset, owner.RowHeight, owner.TotalColumnHeaderHeight, owner.Rows.Count);
                owner.SynchronizeBars();
                return;
            }
            if (layout is null && end > start) owner.RequestPageRange(start, end - start);
            HashSet<int>? wantedRows = layout is null ? null : new();
            var wantedGroups = new HashSet<DrawingDataGridGroup>();
            if (layout is not null)
                for (var entry = start; entry < end; entry++)
                { if (layout.Entries[entry].Group is { } group) wantedGroups.Add(group); else wantedRows!.Add(layout.Entries[entry].Row); }
            if (wantedRows is { Count: > 0 })
            { var firstRow = wantedRows.Min(); owner.RequestPageRange(firstRow, wantedRows.Max() - firstRow + 1); }
            foreach (var group in _groupHeaders.Keys.Where(group => !wantedGroups.Contains(group)).ToArray())
            { var header = _groupHeaders[group]; _groupHeaders.Remove(group); owner.RaiseUnloadingRowGroup(header); header.Dispose(); }
            _retiredRowIndexes.Clear();
            foreach (var pair in _rows) if (wantedRows is null ? pair.Key < start || pair.Key >= end : !wantedRows.Contains(pair.Key)) _retiredRowIndexes.Add(pair.Key);
            foreach (var index in _retiredRowIndexes) { owner.RaiseUnloadingRow(_rows[index], index); free.Enqueue(_rows[index]); _rows.Remove(index); }
            using (DrawingStyles.BeginUpdate())
            {
                for (var entry = start; entry < end && !owner.IsDisposed; entry++)
                {
                    if (layout is null && entry >= owner.Rows.Count) { _lastViewport = null; InvalidateArrange(); return; }
                    if (layout?.Entries[entry].Group is { } group)
                    {
                        if (!_groupHeaders.TryGetValue(group, out var header))
                        { header = new DrawingDataGridRowGroupHeader(); header.Click += (_, _) => owner.SetGroupExpanded(group, !group.IsExpanded); _groupHeaders.Add(group, header); _rowContent.Children.Add(header); owner.RaiseLoadingRowGroup(header); header.RefreshControlTheme(resourceAncestryChanged: true); }
                        header.Bind(owner, group, group.Key?.ToString() ?? DrawingControlText.Get(this,"Grid.Null"));
                        _preparedGroups.Add((header, layout.Top(entry) - _rowAnchorOffset, layout.Entries[entry].Height));
                        continue;
                    }
                    var index = layout?.Entries[entry].Row ?? entry;
                    var cellHeight = layout?.Entries[entry].CellHeight ?? owner.RowHeight;
                    var detailsHeight = layout?.Entries[entry].DetailsHeight ?? 0;
                    var entering = !_rows.TryGetValue(index, out var row);
                    using var entryTiming = entering
                        ? RenderPerformanceDiagnostics.Begin("DataGrid.Row.Enter", nameof(DrawingDataGridPresenter)) : default;
                    if (entering)
                    {
                        row = free.Count > 0 ? free.Dequeue() : _spareRows.Count > 0 ? _spareRows.Pop() : new DrawingDataGridRow(); _rows.Add(index, row);
                    }
                    // Publish the incoming item before visibility/mount callbacks
                    // ask for the recycled row's effective input state.
                    if (entering || force) { row!.Bind(owner, index, owner.Rows[index]); row.ApplyTheme(owner.RowTheme); owner.RaiseLoadingRow(row, index); }
                    if (entering && !row!.IsDisposed && !owner.IsDisposed)
                    {
                        row.IsVisible = true;
                        if (row.VisualParent is null) { _rowContent.Children.Add(row); row.RefreshControlTheme(resourceAncestryChanged: true); }
                    }
                    if (IsDisposed || owner.IsDisposed || row!.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    if (entering || cellsNeedLayout)
                        row.PrepareCells(_visibleColumns, _visibleColumnIndexes, entering || force, entering || columnWindowChanged);
                    if (IsDisposed || owner.IsDisposed || row.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    _preparedRows.Add((row, index, (layout?.Top(entry) ?? index * owner.RowHeight) - _rowAnchorOffset, cellHeight, detailsHeight, entering || cellsNeedLayout));
                }
            }
            // The viewport's shared cascade has now settled. Do not measure or
            // arrange half-initialized rows once per individual style flush.
            using (RenderPerformanceDiagnostics.Begin("DataGrid.Realize.Layout", nameof(DrawingDataGridPresenter)))
            {
                foreach (var prepared in _preparedGroups)
                {
                    if (IsDisposed || owner.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    if (!prepared.Header.IsDisposed)
                        prepared.Header.Arrange(owner.AreRowGroupHeadersFrozen ? new Rect(0, prepared.Top, ContentWidth, prepared.Height) : new Rect(-HorizontalOffset, prepared.Top, Math.Max(ContentWidth, ExtentWidth), prepared.Height));
                }
                BeginRowHeaderPass();
                foreach (var prepared in _preparedRows)
                {
                    var row = prepared.Row;
                    if (IsDisposed || owner.IsDisposed || row.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    if (prepared.ArrangeCells)
                        row.ArrangePreparedCells(_visibleColumns, HorizontalOffset, ContentWidth, prepared.CellHeight, FrozenExtentWidth);
                    if (IsDisposed || owner.IsDisposed || row.IsDisposed || !ReferenceEquals(_owner, owner)) return;
                    row.ArrangeDetails(owner, ContentWidth, prepared.CellHeight, prepared.DetailsHeight, DetailsX(owner), DetailsWidth(owner));
                    row.Arrange(new Rect(0, prepared.Top, ContentWidth, prepared.CellHeight + prepared.DetailsHeight));
                    ArrangeRowHeader(owner, row, prepared.Top, prepared.CellHeight);
                    if (owner.AutoRowHeight) owner.AcceptMeasuredHeight(prepared.Index, row.MeasureNaturalCellHeight());
                }
            }
            CompleteRowHeaderPass();
            owner.SynchronizeBars();
            _lastViewport = (ContentWidth, LayoutRect.Height, HorizontalOffset, VerticalOffset, owner.RowHeight, owner.TotalColumnHeaderHeight, owner.Rows.Count);
            _lastColumnsVersion = _columnsVersion;
            _lastRowLayoutVersion = layoutVersion;
            _lastRowWindowStart = start; _lastRowWindowEnd = end;
        }
        finally
        {
            _preparedRows.Clear(); _preparedGroups.Clear();
            while (free.Count > 0)
            {
                var row = free.Dequeue(); if (row.IsDisposed) continue;
                if (!IsDisposed && _owner is { IsDisposed: false } current && current.Rows.Count > 0 && current.Columns.Count > 0 && _spareRows.Count < 2)
                { row.ClearForReuse(); row.IsVisible = false; _spareRows.Push(row); }
                else row.Dispose();
            }
            _refreshing = false;
            if (_pendingPageRefresh) { _pendingPageRefresh = false; RefreshPage(0, _owner?.Rows.Count ?? 0); }
        }
    }
    /// <summary>Repaints the decoration layers; outside a property change only active layers are damaged.</summary>
    internal void InvalidateDecorations(bool force = false)
    {
        if (IsDisposed) return;
        if (force || _owner?.RowBackground is not null) _rowBackgrounds.InvalidateVisual();
        if (force || _owner is { GridLinesVisibility: not DrawingDataGridGridLinesVisibility.None }) _gridLines.InvalidateVisual();
    }
    internal void DrawRowBackgrounds(IDrawingContext context)
    {
        if (_owner is not { IsDisposed: false, RowBackground: { } brush }) return;
        var top = _rowContent.LayoutRect.Y; var width = ContentWidth;
        foreach (var row in _rows.Values)
            if (!row.IsDisposed && row.IsVisible && row.LayoutRect.Height > 0)
                DrawingBrushPainter.FillRectangle(context, new Rect(0, top + row.LayoutRect.Y, width, row.LayoutRect.Height), brush);
    }
    private const double GridLineThickness = 1;
    internal void DrawGridLines(IDrawingContext context)
    {
        if (_owner is not { IsDisposed: false } owner || owner.GridLinesVisibility == DrawingDataGridGridLinesVisibility.None) return;
        var mode = owner.GridLinesVisibility;
        var horizontal = mode is DrawingDataGridGridLinesVisibility.Horizontal or DrawingDataGridGridLinesVisibility.All ? owner.HorizontalGridLinesBrush : null;
        var vertical = mode is DrawingDataGridGridLinesVisibility.Vertical or DrawingDataGridGridLinesVisibility.All ? owner.VerticalGridLinesBrush : null;
        if (horizontal is null && vertical is null) return;
        var rowsTop = _rowContent.LayoutRect.Y; var width = ContentWidth; var frozen = FrozenViewportWidth; var bodyHeight = BodyHeight;
        // Merged cells interrupt the lines crossing their interior (body coordinates, clipped to their pane).
        List<Rect>? merged = null;
        foreach (var visual in _merged.Values)
        {
            var cell = visual.Cell; if (cell.IsDisposed || !cell.IsVisible) continue;
            var scrolling = ReferenceEquals(cell.VisualParent, _mergedScrolling);
            var paneLeft = scrolling ? frozen : 0; var paneRight = scrolling ? width : frozen;
            var left = Math.Max(paneLeft, paneLeft + cell.LayoutRect.X); var right = Math.Min(paneRight, paneLeft + cell.LayoutRect.X + cell.LayoutRect.Width);
            if (right > left) (merged ??= new()).Add(new Rect(left, cell.LayoutRect.Y, right - left, cell.LayoutRect.Height));
        }
        if (horizontal is not null)
        {
            foreach (var row in _rows.Values)
                if (!row.IsDisposed && row.IsVisible) HorizontalLine(rowsTop + row.LayoutRect.Y + row.LayoutRect.Height - GridLineThickness);
            foreach (var group in _groupHeaders.Values)
                if (!group.IsDisposed && group.IsVisible) HorizontalLine(rowsTop + group.LayoutRect.Y + group.LayoutRect.Height - GridLineThickness);
        }
        if (vertical is not null)
            foreach (var row in _rows.Values)
            {
                if (row.IsDisposed || !row.IsVisible || row.CellHeight <= 0) continue;
                var top = rowsTop + row.LayoutRect.Y; var bottom = top + row.CellHeight;
                if (bottom <= 0 || top >= bodyHeight) continue;
                foreach (var slot in _visibleColumns)
                {
                    var x = slot.Frozen ? slot.Left + slot.Width - GridLineThickness
                        : frozen + slot.Position(HorizontalOffset, FrozenExtentWidth) + slot.Width - GridLineThickness;
                    if (slot.Frozen ? x >= frozen : x < frozen || x >= width) continue;
                    Segments(vertical, x, top, bottom, horizontalLine: false);
                }
            }
        void HorizontalLine(double y) { if (y + GridLineThickness > 0 && y < bodyHeight) Segments(horizontal!, y, 0, width, horizontalLine: true); }
        void Segments(Brush brush, double at, double start, double end, bool horizontalLine)
        {
            if (merged is not null)
                foreach (var rect in merged.OrderBy(rect => horizontalLine ? rect.Left : rect.Top))
                {
                    // Only lines strictly inside a merged region are interrupted; its outer edges keep their lines.
                    var crosses = horizontalLine ? rect.Top < at && at < rect.Bottom - GridLineThickness : rect.Left < at && at < rect.Right - GridLineThickness;
                    if (!crosses) continue;
                    var from = horizontalLine ? rect.Left : rect.Top; var to = horizontalLine ? rect.Right : rect.Bottom;
                    if (from > start) Fill(brush, at, start, Math.Min(from, end), horizontalLine);
                    start = Math.Max(start, to);
                    if (start >= end) return;
                }
            Fill(brush, at, start, end, horizontalLine);
        }
        void Fill(Brush brush, double at, double start, double end, bool horizontalLine)
        {
            if (end <= start) return;
            DrawingBrushPainter.FillRectangle(context, horizontalLine ? new Rect(start, at, end - start, GridLineThickness) : new Rect(at, start, GridLineThickness, end - start), brush);
        }
    }
    private Rect HeaderSlot(DrawingDataGrid owner, ColumnSlot slot) =>
        new(slot.Position(HorizontalOffset, FrozenExtentWidth), owner.GetColumnHeaderLevelTop(owner.HeaderGroupDepth), slot.Width, owner.ActualColumnHeaderHeight);

    private void RefreshHeaders(DrawingDataGrid owner)
    {
        var wanted = new HashSet<int>(_visibleColumns.Select(slot => slot.Index)); var free = new Queue<DrawingDataGridColumnHeader>();
        var frozenEdge = -1;
        foreach (var slot in _visibleColumns) if (slot.Frozen) frozenEdge = slot.Index;
        foreach (var pair in _headerCells.ToArray()) if (!wanted.Contains(pair.Key) && !ReferenceEquals(pair.Value, _dragHeader)) { _headerCells.Remove(pair.Key); free.Enqueue(pair.Value); }
        foreach (var slot in _visibleColumns)
        {
            if (IsDisposed || owner.IsDisposed) break;
            if (!_headerCells.TryGetValue(slot.Index, out var header))
            {
                header = free.Count > 0 ? free.Dequeue() : _spareHeaders.Count > 0 ? _spareHeaders.Pop() : new DrawingDataGridColumnHeader(); header.IsVisible = true; _headerCells.Add(slot.Index, header);
            }
            var parent = slot.Frozen ? _frozenHeaders : _scrollingHeaders;
            if (!ReferenceEquals(header.VisualParent, parent))
            {
                if (header.VisualParent is null) parent.Children.Add(header);
                else DrawingTree.MoveVisual(header, parent.Children, parent.Children.Count);
                header.RefreshControlTheme(resourceAncestryChanged: true);
            }
            header.Bind(owner, owner.Columns[slot.Index], slot.Index); header.SetLayoutState(slot.Frozen, slot.Frozen && slot.Index == frozenEdge); header.Arrange(HeaderSlot(owner, slot));
        }
        while (free.Count > 0)
        {
            var header = free.Dequeue(); if (header.IsDisposed) continue;
            if (!IsDisposed && _visibleColumns.Count > 0 && _spareHeaders.Count < 2) { header.ClearForReuse(); header.IsVisible = false; _spareHeaders.Push(header); }
            else header.Dispose();
        }
        // The captured header is pinned until release, but its old on-screen
        // geometry must not cover the incoming header window during edge scroll.
        if (_dragHeader is { IsDisposed: false } pinned && _dragColumn is { } dragged)
        {
            var index = owner.Columns.IndexOf(dragged);
            if (index >= 0 && !wanted.Contains(index))
                foreach (var slot in _columns)
                    if (slot.Index == index) { pinned.Arrange(HeaderSlot(owner, slot)); break; }
        }
    }
    private void Wheel(PointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled) return;
        if (!DrawingScrollWheel.TryGetDeltas(args, out var dx, out var dy)) return;
        StopTouchInertia();
        var oldX = HorizontalOffset; var oldY = VerticalOffset;
        SetScrollOffset(Math.Max(0, oldX - (DrawingFlowLayout.IsRightToLeft(this) ? -dx : dx)), Math.Max(0, oldY - dy), deferVisual: true); args.Handled = oldX != HorizontalOffset || oldY != VerticalOffset;
    }
    private void TouchPressed(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || args.Pointer.Device != PointerDeviceType.Touch || args.GetPosition(this) is not Point point) return;
        for (var node = args.OriginalSource; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            if (node is not IDrawingDataGridCellPresentation && (node is IDrawingPointerInputOwner || node is IDrawingTextEditorPart || node.Focusable)) return;
        StopTouchInertia();
        _touch = args.Pointer.PointerId ?? 0; _lastTouch = _startTouch = point; _panning = false; TrackTouchVelocity(args.Pointer, 0, 0, reset: true);
    }
    private void TouchMoved(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || _touch != (args.Pointer.PointerId ?? 0) || args.GetPosition(this) is not Point point) return;
        if (!_panning && Math.Abs(point.X - _startTouch.X) + Math.Abs(point.Y - _startTouch.Y) < 8) return;
        var x = HorizontalOffset; var y = VerticalOffset;
        SetScrollOffset(Math.Max(0, x + (DrawingFlowLayout.IsRightToLeft(this) ? point.X - _lastTouch.X : _lastTouch.X - point.X)), Math.Max(0, y + _lastTouch.Y - point.Y), deferVisual: true); _lastTouch = point;
        TrackTouchVelocity(args.Pointer, HorizontalOffset - x, VerticalOffset - y, reset: false);
        if (x != HorizontalOffset || y != VerticalOffset || _panning)
        { _panning = true; args.OriginalSource?.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Touch) { PointerId = args.Pointer.PointerId }); args.Handled = true; }
    }
    private void TouchEnded(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (_touch != (args.Pointer.PointerId ?? 0)) return;
        var fling = _panning && args.Pointer.Phase == PointerPhase.Released;
        if (_panning) { args.Handled = true; FlushPendingScroll(); }
        _touch = null; _panning = false;
        if (fling) StartTouchInertia(args.Pointer);
    }
    private void ClearRows()
    {
        using var timing = RenderPerformanceDiagnostics.Begin("DataGrid.Retire.Rows", nameof(DrawingDataGridPresenter));
        using var styles = DrawingStyles.BeginUpdate();
        ClearMergedParts();
        var cleanup = new DrawingNotificationBatch();
        var groups = _groupHeaders.Values.ToArray(); _groupHeaders.Clear();
        if (_owner is { IsDisposed: false } groupOwner) foreach (var header in groups) cleanup.Run(() => groupOwner.RaiseUnloadingRowGroup(header));
        foreach (var header in groups) cleanup.Dispose(header);
        var rows = _rows.Values.ToArray(); var headers = _headerCells.Values.ToArray(); _rows.Clear(); _headerCells.Clear();
        foreach (var row in rows) cleanup.Dispose(row);
        foreach (var header in headers) cleanup.Dispose(header);
        while (_spareRows.Count > 0) cleanup.Dispose(_spareRows.Pop());
        while (_spareHeaders.Count > 0) cleanup.Dispose(_spareHeaders.Pop());
        ClearRowHeaders(cleanup);
        _touch = null; StopTouchInertia();
        cleanup.ThrowIfAny();
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(EndSelectionDrag);
        cleanup.Run(CancelPendingScroll); cleanup.Run(CancelColumnDrop); cleanup.Run(StopTouchInertia);
        _owner = null; _headers.Owner = null; cleanup.Run(() => _dropIndicator.Attach(null));
        foreach (var handler in _input) cleanup.Dispose(handler);
        cleanup.Run(ClearRows); _autoWidths.Clear(); _autoHeaders.Clear();
        cleanup.Dispose(_dropIndicator); cleanup.Dispose(_frozenHeaders);
        cleanup.Dispose(_scrollingHeaders); cleanup.Dispose(_headers);
        cleanup.Dispose(_rowBackgrounds); cleanup.Dispose(_gridLines);
        cleanup.Dispose(_rowHeaderContent); cleanup.Dispose(_rowHeaderBody); cleanup.Dispose(_rowHeaderCorner);
        cleanup.Dispose(_rowContent); cleanup.Dispose(_mergedFrozen); cleanup.Dispose(_mergedScrolling); cleanup.Dispose(_body);
        cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny();
    }
    protected override void OnReleaseDrawingResources()
    { EndSelectionDrag(); CancelColumnDrop(); CancelPendingScroll(); StopTouchInertia(); _autoWidths.Clear(); _autoHeaders.Clear(); _columnsDirty = true; _lastViewport = null; InvalidateArrange(); base.OnReleaseDrawingResources(); }
}
