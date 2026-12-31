namespace MicroSugar.Mxui.DrawControls;
/// <summary>Sparse Fenwick corrections keep variable-height scrolling logarithmic without allocating per source row.</summary>
internal sealed class TreeGridHeights
{
    private readonly Dictionary<int, double> _tree = new();
    private readonly Dictionary<int, double> _measured = new();
    private int _count;
    private double _estimate = 32;
    public void Reset(int count, double estimate)
    {
        _count = count;
        _estimate = estimate;
        _tree.Clear();
        _measured.Clear();
    }

    public double Height(int index) => _measured.TryGetValue(index, out var value) ? value : _estimate;
    public bool Set(int index, double height)
    {
        if (index < 0 || index >= _count || height <= 0 || double.IsNaN(height) || double.IsInfinity(height))
            return false;
        var delta = height - Height(index);
        if (Math.Abs(delta) < 0.01)
            return false;
        _measured[index] = height;
        for (var i = index + 1; i > 0 && i <= _count;)
        {
            _tree[i] = (_tree.TryGetValue(i, out var old) ? old : 0) + delta;
            var step = i & -i;
            if (i > _count - step)
                break;
            i += step;
        }

        return true;
    }

    public double Top(int index)
    {
        var value = index * _estimate;
        for (var i = index; i > 0; i -= i & -i)
            if (_tree.TryGetValue(i, out var delta))
                value += delta;
        return value;
    }

    public int Find(double y)
    {
        var low = 0;
        var high = _count;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (Top(mid + 1) <= y)
                low = mid + 1;
            else
                high = mid;
        }

        return Math.Min(low, Math.Max(0, _count - 1));
    }
}

internal sealed class TreeGridColumnLayout
{
    public double[] Offsets { get; private set; } = Array.Empty<double>();
    public double[] Widths { get; private set; } = Array.Empty<double>();
    public double Extent { get; private set; }
    public double FrozenWidth { get; private set; }
    private bool _scrollFrozenColumns;
    public int ResolveFrozenCount(int configured) => _scrollFrozenColumns ? 0 : configured;

    private readonly Dictionary<DrawingTreeDataGridColumn, double> _auto = new();
    public bool Report(DrawingTreeDataGridColumn column, double width)
    {
        if (!column.Width.IsAuto || double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
            return false;
        if (_auto.TryGetValue(column, out var old) && old >= width)
            return false;
        _auto[column] = width;
        return true;
    }

    public void Update(IReadOnlyList<DrawingTreeDataGridColumn> columns, double viewport, int frozen)
    {
        // Complete geometry is published before width notifications. A user callback
        // may replace or reorder columns; it must never invalidate the active loop.
        var snapshot = columns.ToArray();
        var retained = new HashSet<DrawingTreeDataGridColumn>(snapshot);
        foreach (var key in _auto.Keys.Where(key => !retained.Contains(key)).ToArray())
            _auto.Remove(key);
        var offsets = new double[snapshot.Length];
        var widths = new double[snapshot.Length];
        double fixedWidth = 0, weight = 0;
        for (var i = 0; i < snapshot.Length; i++)
        {
            var column = snapshot[i];
            if (!column.IsVisible)
                continue;
            if (column.Width is { IsStar: true, Value: > 0 })
                weight += column.Width.Value;
            else
            {
                widths[i] = Clamp(column, column.Width.IsAuto ? (_auto.TryGetValue(column, out var measured) ? measured : column.MinWidth.Value) : column.Width.Value);
                fixedWidth += widths[i];
            }
        }

        var remaining = Math.Max(0, viewport - fixedWidth);
        double x = 0, frozenWidth = 0;
        for (var i = 0; i < snapshot.Length; i++)
        {
            var column = snapshot[i];
            if (column.IsVisible && column.Width is { IsStar: true, Value: > 0 })
                widths[i] = Clamp(column, weight > 0 ? remaining * column.Width.Value / weight : 0);
            offsets[i] = x;
            x += widths[i];
            if (i < frozen)
                frozenWidth = x;
        }

        Offsets = offsets;
        Widths = widths;
        Extent = x;
        _scrollFrozenColumns = DrawingTableViewport.NeedsScrollingFallback(viewport, frozenWidth, x);
        FrozenWidth = _scrollFrozenColumns ? 0 : frozenWidth;
        for (var i = 0; i < snapshot.Length; i++)
            snapshot[i].SetActualWidth(widths[i]);
    }

    public static double Clamp(DrawingTreeDataGridColumn column, double value)
    {
        var min = column.MinWidth.IsAuto ? 0 : column.MinWidth.Value;
        var max = column.MaxWidth is { IsAuto: false } length ? length.Value : double.PositiveInfinity;
        return Math.Max(min, Math.Min(Math.Max(min, max), Math.Max(0, value)));
    }

    public IEnumerable<int> Visible(Rect viewport, int frozen)
    {
        for (var i = 0; i < Widths.Length; i++)
            if (Widths[i] > 0 && (i < frozen || Offsets[i] + Widths[i] > viewport.X + FrozenWidth && Offsets[i] < viewport.Right))
                yield return i;
    }

    public double X(int index, Rect viewport, int frozen) => Offsets[index] - (index < frozen ? 0 : viewport.X);
}
