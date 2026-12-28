using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, IDrawingDataTemplate?> RowDetailsTemplateProperty =
        BindableProperty<DrawingDataGrid, IDrawingDataTemplate?>.Create(nameof(RowDetailsTemplate), null, propertyChanged: static (grid, _, _) => grid.InvalidateRowLayout());
    public static readonly BindableProperty<DrawingDataGrid, double> RowDetailsHeightProperty =
        BindableProperty<DrawingDataGrid, double>.Create(nameof(RowDetailsHeight), 72, validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (grid, _, _) => grid.InvalidateRowLayout());
    public static readonly BindableProperty<DrawingDataGrid, bool> AutoRowHeightProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(AutoRowHeight), false, propertyChanged: static (grid, _, _) => { grid._measuredRowHeights.Clear(); grid.InvalidateRowLayout(); });
    public IDrawingDataTemplate? RowDetailsTemplate { get => GetValue(RowDetailsTemplateProperty); set => SetValue(RowDetailsTemplateProperty, value); }
    public double RowDetailsHeight { get => GetValue(RowDetailsHeightProperty); set => SetValue(RowDetailsHeightProperty, value); }
    public bool AutoRowHeight { get => GetValue(AutoRowHeightProperty); set => SetValue(AutoRowHeightProperty, value); }
    private Func<object?, double>? _rowHeightSelector;
    public Func<object?, double>? RowHeightSelector
    {
        get => _rowHeightSelector;
        set
        {
            var previous = _rowHeightSelector; _rowHeightSelector = value;
            try { InvalidateRowLayout(); }
            catch { _rowHeightSelector = previous; throw; }
        }
    }
    private readonly HashSet<int> _expandedDetails = new();
    private readonly Dictionary<int, double> _measuredRowHeights = new();
    internal DrawingDataGridRowLayout? RowLayout { get; private set; }
    internal int RowLayoutVersion { get; private set; }
    private int _rowLayoutUpdateDepth;
    private bool _rowLayoutDirty;
    private IDisposable BeginRowLayoutUpdate() { _rowLayoutUpdateDepth++; return new RowLayoutUpdate(this); }
    private sealed class RowLayoutUpdate(DrawingDataGrid grid) : IDisposable
    {
        private DrawingDataGrid? _grid = grid;
        public void Dispose() { var owner = _grid; _grid = null; if (owner is not null && --owner._rowLayoutUpdateDepth == 0 && owner._rowLayoutDirty) { owner._rowLayoutDirty = false; if (!owner.IsDisposed) owner.InvalidateRowLayout(); } }
    }
    internal double RowExtent => RowLayout?.Extent ?? Rows.Count * RowHeight;
    public bool IsRowDetailsExpanded(int row) => _expandedDetails.Contains(row);
    public void SetRowDetailsExpanded(int row, bool expanded)
    {
        if (row < 0 || row >= Rows.Count) throw new ArgumentOutOfRangeException(nameof(row));
        if (!(expanded ? _expandedDetails.Add(row) : _expandedDetails.Remove(row))) return;
        RowDetailsVisibilityChanged?.Invoke(this, new DataGridRowDetailsEventArgs(null, row, null, expanded));
        if (RowLayout is { } layout && RowDetailsTemplate is not null && _rowLayoutUpdateDepth == 0)
        {
            // Expanding one already indexed row changes one Fenwick entry, not
            // every source row/height-selector invocation in a large table.
            layout.SetRowDetailsHeight(row, expanded ? RowDetailsHeight : 0);
            RowLayoutVersion++; _part?.Refresh(); InvalidateMeasure();
        }
        else InvalidateRowLayout();
        PublishDetailsDeclarations();
    }
    public void RefreshRowHeights() { _measuredRowHeights.Clear(); InvalidateRowLayout(); }
    internal void InvalidateRowLayout()
    {
        if (_rowLayoutUpdateDepth > 0) { _rowLayoutDirty = true; return; }
        RowLayout = Groups.Count == 0 && _rowHeightSelector is null && !AutoRowHeight && (_expandedDetails.Count == 0 || RowDetailsTemplate is null)
            ? null : new DrawingDataGridRowLayout(this);
        RowLayoutVersion++; _part?.Refresh(); InvalidateMeasure();
    }
    internal double CellHeight(int row)
    {
        var height = IsRowLoaded(row) ? _rowHeightSelector?.Invoke(Rows[row]) ?? RowHeight : RowHeight;
        if (!DrawingRangeBase.Positive(height)) throw new InvalidOperationException("A row height must be finite and positive.");
        return AutoRowHeight && _measuredRowHeights.TryGetValue(row, out var measured) ? Math.Max(height, measured) : height;
    }
    private void RefreshPageRowHeights(int start, int count)
    {
        if (RowLayout is not { } layout || _rowHeightSelector is null && !AutoRowHeight) return;
        var changed = false;
        for (var row = Math.Max(0, start); row < Math.Min(Rows.Count, (long)start + count); row++)
        {
            _measuredRowHeights.Remove(row);
            var previous = layout.RowCellHeight(row);
            if (previous <= 0) continue;
            var height = CellHeight(row);
            if (IsDisposed || !ReferenceEquals(layout, RowLayout)) return;
            if (Math.Abs(previous - height) > .000001) { layout.SetRowCellHeight(row, height); changed = true; }
        }
        if (changed) { RowLayoutVersion++; InvalidateMeasure(); }
    }
    internal void AcceptMeasuredHeight(int row, double height)
    {
        if (!AutoRowHeight || !DrawingRangeBase.Positive(height) || height <= (RowLayout?.RowCellHeight(row) ?? RowHeight) + .5) return;
        _measuredRowHeights[row] = height; RowLayout?.SetRowCellHeight(row, height); RowLayoutVersion++;
        InvalidateArrange(); _part?.InvalidateArrange();
    }
}

/// <summary>Only advanced layouts allocate this index. Height updates and offset lookup are O(log N).
/// The default fixed-height grid retains multiplication/O(1) and no per-row storage.</summary>
internal sealed class DrawingDataGridRowLayout
{
    internal sealed class Entry(int row, DrawingDataGridGroup? group, double cellHeight, double detailsHeight)
    {
        internal int Row = row; internal DrawingDataGridGroup? Group = group;
        internal double CellHeight = cellHeight, DetailsHeight = detailsHeight;
        internal double Height => CellHeight + DetailsHeight;
    }
    internal Entry[] Entries { get; }
    private readonly int[] _rowEntries;
    private readonly double[] _tree;
    internal double Extent => Top(Entries.Length);
    internal DrawingDataGridRowLayout(DrawingDataGrid owner)
    {
        var entries = new List<Entry>(); _rowEntries = Enumerable.Repeat(-1, owner.Rows.Count).ToArray();
        void Row(int row)
        { _rowEntries[row] = entries.Count; entries.Add(new(row, null, owner.CellHeight(row), owner.RowDetailsTemplate is not null && owner.IsRowDetailsExpanded(row) ? owner.RowDetailsHeight : 0)); }
        void Group(DrawingDataGridGroup group)
        {
            entries.Add(new(-1, group, owner.RowHeight, 0)); if (!group.IsExpanded) return;
            if (group.Children.Count > 0) foreach (var child in group.Children) Group(child);
            else for (var row = group.StartRowIndex; row < group.StartRowIndex + group.RowCount; row++) Row(row);
        }
        if (owner.Groups.Count > 0) foreach (var group in owner.Groups) Group(group);
        else for (var row = 0; row < owner.Rows.Count; row++) Row(row);
        Entries = entries.ToArray(); _tree = new double[Entries.Length + 1];
        // Linear Fenwick construction, not N individual O(log N) updates.
        for (var i = 1; i < _tree.Length; i++) { _tree[i] += Entries[i - 1].Height; var parent = i + (i & -i); if (parent < _tree.Length) _tree[parent] += _tree[i]; }
    }
    internal double Top(int entry) { double result = 0; for (var i = entry; i > 0; i -= i & -i) result += _tree[i]; return result; }
    internal int At(double offset)
    {
        var index = 0; double sum = 0; var bit = 1; while (bit <= Entries.Length / 2) bit <<= 1;
        for (; bit > 0; bit >>= 1) { var next = index + bit; if (next < _tree.Length && sum + _tree[next] <= offset) { index = next; sum += _tree[next]; } }
        return Math.Min(index, Math.Max(0, Entries.Length - 1));
    }
    internal double RowTop(int row) => _rowEntries[row] is var entry && entry >= 0 ? Top(entry) : -1;
    internal double RowCellHeight(int row) => _rowEntries[row] is var entry && entry >= 0 ? Entries[entry].CellHeight : 0;
    internal double RowDetailsHeight(int row) => _rowEntries[row] is var entry && entry >= 0 ? Entries[entry].DetailsHeight : 0;
    internal void SetRowCellHeight(int row, double height)
    {
        var index = _rowEntries[row]; if (index < 0) return;
        var delta = height - Entries[index].CellHeight; Entries[index].CellHeight = height;
        for (var i = index + 1; i < _tree.Length; i += i & -i) _tree[i] += delta;
    }
    internal void SetRowDetailsHeight(int row, double height)
    {
        var index = _rowEntries[row]; if (index < 0) return;
        var delta = height - Entries[index].DetailsHeight; Entries[index].DetailsHeight = height;
        for (var i = index + 1; i < _tree.Length; i += i & -i) _tree[i] += delta;
    }
}
