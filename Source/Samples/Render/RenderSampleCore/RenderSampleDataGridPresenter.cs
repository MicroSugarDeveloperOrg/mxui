using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Independent bounded two-axis example with editable protocol cells.
/// Uses fixed declared widths; the default presenter remains the full auto-width/details skin.</summary>
public class RenderSampleDataGridPresenter : DrawingPanel, IDrawingDataGridPresenter
{
    private IDrawingDataGridPresentationContext? _context;
    private readonly Dictionary<(int Row, int Column), Cell> _cells = new();
    private readonly Dictionary<int, DrawingButton> _headers = new();
    private readonly Dictionary<DrawingDataGridGroup, DrawingButton> _groups = new();
    private readonly IDisposable _wheel;
    private bool _refreshing;
    public RenderSampleDataGridPresenter()
    {
        ClipToBounds = true;
        _wheel = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerWheelChanged, (_, args) =>
        {
            if (args.Handled || !IsInputEnabled) return;
            var dx = args.Pointer.DeltaX ?? 0; var dy = args.Pointer.DeltaY ?? 0;
            if ((args.Pointer.Modifiers & ModifierKeys.Ctrl) != 0 && dx == 0) { dx = dy; dy = 0; }
            var oldX = HorizontalOffset; var oldY = VerticalOffset;
            ScrollTo(Math.Max(0, oldX - dx), Math.Max(0, oldY - dy));
            args.Handled = oldX != HorizontalOffset || oldY != VerticalOffset;
        });
    }
    public bool SupportsEditing => true;
    public int RealizedRowCount => _cells.Keys.Select(key => key.Row).Distinct().Count();
    public int RealizedCellCount => _cells.Count;
    public double BodyHeight => Math.Max(0, LayoutRect.Height - (_context?.HeaderHeight ?? 0));
    public double HorizontalOffset { get; private set; }
    public double VerticalOffset { get; private set; }
    public double ScrollingViewportWidth { get; private set; }
    public double ScrollingExtentWidth { get; private set; }
    public IDisposable Attach(IDrawingDataGridPresentationContext context)
    { if (_context is not null) throw new InvalidOperationException("Already attached."); _context = context; return new Lease(this, context); }
    private sealed class Lease(RenderSampleDataGridPresenter owner, IDrawingDataGridPresentationContext context) : IDisposable
    {
        private RenderSampleDataGridPresenter? _owner = owner;
        public void Dispose() { var owner = _owner; _owner = null; if (owner is not null && ReferenceEquals(owner._context, context)) owner.Retire(); }
    }
    public IDrawingDataGridCellPresentation? FindPresentedCell(int row, int column) => _cells.TryGetValue((row, column), out var cell) ? cell : null;
    public IDrawingDataGridCellPresentation? HitCell(Point point) => _cells.Values.FirstOrDefault(cell =>
        point.X >= cell.LayoutRect.X && point.X < cell.LayoutRect.Right && point.Y >= Math.Max(_context?.HeaderHeight ?? 0, cell.LayoutRect.Y) && point.Y < cell.LayoutRect.Bottom);
    public void Refresh(bool force = true)
    {
        if (_refreshing || IsDisposed || _context is not { IsActive: true } context || LayoutRect.Width <= 0 || BodyHeight <= 0) return;
        _refreshing = true;
        try
        {
            var revision = context.Revision;
            bool Live() => !IsDisposed && ReferenceEquals(_context, context) && context.IsActive && revision == context.Revision;
            var slots = new List<(int Index, double X, double Width)>();
            var left = 0d; var frozen = 0d; var visibleOrdinal = 0;
            for (var index = 0; index < context.Columns.Count; index++)
            {
                var column = context.Columns[index]; if (!column.IsVisible) continue;
                var width = Math.Max(column.MinWidth, Math.Min(column.MaxWidth, column.Width.IsAbsolute ? column.Width.Value : 160));
                var isFrozen = visibleOrdinal++ < context.FrozenColumnCount;
                var x = left - (isFrozen ? 0 : HorizontalOffset);
                if (isFrozen) frozen = left + width;
                if (x < LayoutRect.Width && x + width > (isFrozen ? 0 : frozen)) slots.Add((index, x, width));
                left += width;
            }
            ScrollingViewportWidth = Math.Max(0, LayoutRect.Width - frozen); ScrollingExtentWidth = Math.Max(0, left - frozen);
            HorizontalOffset = Math.Min(HorizontalOffset, Math.Max(0, ScrollingExtentWidth - ScrollingViewportWidth));
            VerticalOffset = Math.Min(VerticalOffset, Math.Max(0, context.RowExtent - BodyHeight));
            var wanted = new HashSet<(int Row, int Column)>(); var wantedGroups = new HashSet<DrawingDataGridGroup>();
            var first = Math.Max(0, context.FindLayoutEntry(VerticalOffset));
            for (var entryIndex = first; entryIndex < context.LayoutEntryCount && Live(); entryIndex++)
            {
                var entry = context.GetLayoutEntry(entryIndex); var y = context.HeaderHeight + entry.Top - VerticalOffset;
                if (y >= LayoutRect.Height) break;
                if (entry.Group is { } group)
                {
                    wantedGroups.Add(group);
                    if (!_groups.TryGetValue(group, out var header))
                    { header = new DrawingButton(); header.Click += (_, _) => _context?.SetGroupExpanded(group, !group.IsExpanded); _groups.Add(group, header); Children.Add(header); }
                    header.Content = $"{(group.IsExpanded ? "−" : "+")} {group.Header}: {group.Key}";
                    if (Live()) header.Arrange(new Rect(0, y, LayoutRect.Width, entry.CellHeight));
                    continue;
                }
                context.RequestRange(entry.RowIndex, 1);
                foreach (var slot in slots)
                {
                    if (!Live()) return;
                    var key = (Row: entry.RowIndex, Column: slot.Index); wanted.Add(key);
                    if (!_cells.TryGetValue(key, out var cell))
                    { cell = new Cell(context); _cells.Add(key, cell); Children.Add(cell); }
                    if (cell.PresentationIdentity is not { } current || !context.IsCurrent(current)) cell.Bind(context.GetCellIdentity(key.Row, key.Column));
                    if (Live()) cell.Arrange(new Rect(slot.X, y, slot.Width, entry.CellHeight));
                }
            }
            foreach (var key in _cells.Keys.Where(key => !wanted.Contains(key)).ToArray())
            { var cell = _cells[key]; _cells.Remove(key); context.RetireCell(cell); if (!IsDisposed) Children.Remove(cell); }
            foreach (var group in _groups.Keys.Where(group => !wantedGroups.Contains(group)).ToArray())
            { var header = _groups[group]; _groups.Remove(group); if (!IsDisposed) Children.Remove(header); }
            var wantedHeaders = new HashSet<int>(slots.Select(slot => slot.Index));
            foreach (var index in _headers.Keys.Where(index => !wantedHeaders.Contains(index)).ToArray())
            { var header = _headers[index]; _headers.Remove(index); if (!IsDisposed) Children.Remove(header); }
            foreach (var slot in slots)
            {
                if (!Live()) return;
                if (!_headers.TryGetValue(slot.Index, out var header))
                { var index = slot.Index; header = new DrawingButton(); header.Click += (_, _) => { if (_context is { IsActive: true } current && index < current.Columns.Count) current.Sort(current.GetCellIdentity(-1, index)); }; _headers.Add(index, header); Children.Add(header); }
                header.Content = context.Columns[slot.Index].Header;
                if (Live()) header.Arrange(new Rect(slot.X, 0, slot.Width, context.HeaderHeight));
            }
            if (Live()) context.PublishScrollMetrics();
        }
        finally { _refreshing = false; }
    }
    public void ScrollTo(double x, double y)
    {
        if (_context is not { IsActive: true } context || !context.CommitEdit()) return;
        if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y) || x < 0 || y < 0) throw new ArgumentOutOfRangeException(nameof(x));
        HorizontalOffset = Math.Min(x, Math.Max(0, ScrollingExtentWidth - ScrollingViewportWidth));
        VerticalOffset = Math.Min(y, Math.Max(0, context.RowExtent - BodyHeight)); Refresh();
    }
    public void ScrollIntoView(int row, int column)
    {
        if (_context is not { IsActive: true } context) return;
        var entry = context.GetRowLayout(row);
        var y = VerticalOffset;
        if (entry.Top < y) y = entry.Top;
        else if (entry.Top + entry.CellHeight > y + BodyHeight) y = entry.Top + entry.CellHeight - BodyHeight;
        var left = 0d; var frozen = 0d; var ordinal = 0; var x = HorizontalOffset;
        for (var index = 0; index < context.Columns.Count; index++)
        {
            var declaration = context.Columns[index]; if (!declaration.IsVisible) continue;
            var width = Math.Max(declaration.MinWidth, Math.Min(declaration.MaxWidth, declaration.Width.IsAbsolute ? declaration.Width.Value : 160));
            var isFrozen = ordinal++ < context.FrozenColumnCount;
            if (isFrozen) frozen = left + width;
            if (index == column && !isFrozen)
            { var position = left - frozen; if (position < x) x = position; else if (position + width > x + ScrollingViewportWidth) x = position + width - ScrollingViewportWidth; break; }
            left += width;
        }
        ScrollTo(Math.Max(0, x), Math.Max(0, y));
    }
    public void InvalidateColumns() { Refresh(); InvalidateMeasure(); }
    public void MarkColumnsDirty() { }
    public void SynchronizeSelection() { foreach (var cell in _cells.Values) cell.RefreshSelection(); }
    public void RefreshForeground() { foreach (var cell in _cells.Values) cell.RefreshSelection(); }
    public void RefreshAlignment() => Refresh();
    public void RefreshPage(int start, int count) => Refresh();
    public void ScrollFromBar(double x, double y, bool deferVisual) => ScrollTo(x, y);
    public void FlushPendingScroll() { }
    public void SetSelectionDrag(Point point) { }
    public void EndSelectionDrag() { }
    public void CancelColumnDrop() { }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); Refresh(); }
    private void Retire()
    {
        var context = _context; _context = null;
        foreach (var cell in _cells.Values.ToArray()) { context?.RetireCell(cell); if (!IsDisposed) Children.Remove(cell); }
        _cells.Clear();
        foreach (var header in _headers.Values.Concat(_groups.Values).ToArray()) { if (!IsDisposed) Children.Remove(header); }
        _headers.Clear(); _groups.Clear();
    }
    protected override void OnDispose() { Retire(); _wheel.Dispose(); base.OnDispose(); }

    public sealed class Cell : DrawingPanel, IDrawingDataGridCellEditHost
    {
        private IDrawingDataGridPresentationContext? _context;
        private readonly DrawingTextBlock _text = new();
        private IDrawingElement? _editor;
        internal Cell(IDrawingDataGridPresentationContext context) { _context = context; ClipToBounds = true; Children.Add(_text); }
        public DrawingDataGridCellIdentity? PresentationIdentity { get; private set; }
        public int RowIndex => PresentationIdentity?.RowIndex ?? -1;
        public int ColumnIndex => PresentationIdentity?.ColumnIndex ?? -1;
        public DrawingDataGridColumn? Column => PresentationIdentity?.Column;
        public object? ValidationSource => DataContext;
        public string? ValidationProperty => Column?.Binding?.PropertyName;
        public void Bind(DrawingDataGridCellIdentity identity)
        {
            if (_editor is not null) return;
            PresentationIdentity = identity; DataContext = identity.Item;
            _text.Text = identity.Column.Binding?.Format(identity.Column.Binding.Read(identity.Item), identity.Column.StringFormat, CultureInfo.CurrentCulture) ?? "";
            RefreshSelection();
        }
        public void RefreshSelection()
        { if (_context is { IsActive: true } context) { _text.Foreground = context.Foreground; Background = context.IsSelected(RowIndex, ColumnIndex) ? new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Color.FromArgb(40, 22, 119, 255)) : null; } }
        public void ShowEditor(IDrawingElement visual) { _editor = visual; _text.IsVisible = false; Children.Add(visual); InvalidateArrange(); }
        public void HideEditor() { var editor = _editor; _editor = null; if (editor is not null) Children.Remove(editor); _text.IsVisible = true; if (PresentationIdentity is { } identity) Bind(identity); }
        public void PresentValidation(object source, string? error) { _error = error; }
        private string? _error;
        protected override void ArrangeOverride(Size size) { _text.Arrange(new Rect(8, 4, Math.Max(0, size.Width - 16), Math.Max(0, size.Height - 8))); _editor?.Arrange(new Rect(0, 0, size.Width, size.Height)); }
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Cell;
        public string? SemanticName => (Column?.Header ?? "") + ": " + SemanticValue + (_error is null ? "" : "; " + _error);
        public bool IsSemanticEnabled => IsInputEnabled;
        public IDrawingSemanticTableElement? SemanticTable => _context?.Table;
        public int SemanticRowIndex => RowIndex;
        public int SemanticColumnIndex => ColumnIndex;
        public bool SemanticIsSelected => _context?.IsSelected(RowIndex, ColumnIndex) == true;
        public bool SemanticIsCurrent => _context?.IsCurrentCell(RowIndex, ColumnIndex) == true;
        public bool SemanticIsReadOnly => _context?.IsReadOnly != false || Column?.IsReadOnly != false || Column.Binding?.CanWrite != true;
        public string SemanticValue => (_editor as IDrawingTextEditorPart)?.Text ?? _text.Text ?? "";
        public bool SelectSemantic(bool selected, bool addToSelection = false) => PresentationIdentity is { } identity && _context?.SelectSemantic(identity, selected, addToSelection) == true;
        public bool SetSemanticValue(string value) => PresentationIdentity is { } identity && _context?.SetSemanticValue(identity, value) == true;
        public bool InvokeSemantic() => SelectSemantic(true);
        protected override void OnDispose() { _context?.RetireCell(this); _context = null; PresentationIdentity = null; _editor = null; base.OnDispose(); }
    }
}
