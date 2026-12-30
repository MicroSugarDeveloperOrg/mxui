namespace MicroSugar.Mxui.DrawControls;

/// <summary>One of the four independently clipped regions of a frozen table.</summary>
public enum DrawingTablePane { Corner, FrozenRows, FrozenColumns, Body }

/// <summary>A zero-based rectangle of cell indices, including any intervening hidden items.</summary>
public readonly record struct DrawingCellRange(int Row, int Column, int RowCount, int ColumnCount)
{
    /// <summary>True if either dimension contains no cells.</summary>
    public bool IsEmpty => RowCount <= 0 || ColumnCount <= 0;
}

/// <summary>Converts between logical table coordinates and four clipped viewport panes.</summary>
public sealed class DrawingFrozenViewport
{
    private readonly DrawingAxisLayout _rows, _columns;
    private int _frozenRows, _frozenColumns;
    private Size _viewport;
    private Point _scroll;

    /// <summary>Uses the supplied live axes without copying their items.</summary>
    public DrawingFrozenViewport(DrawingAxisLayout rows, DrawingAxisLayout columns)
    {
        _rows = rows ?? throw new ArgumentNullException(nameof(rows));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
    }

    /// <summary>Number of leading rows to keep fixed, limited to the rows currently available.</summary>
    public int FrozenRows
    {
        get => Math.Min(_rows.Count, _frozenRows);
        set => _frozenRows = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Number of leading columns to keep fixed.</summary>
    public int FrozenColumns
    {
        get => Math.Min(_columns.Count, _frozenColumns);
        set => _frozenColumns = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Available size in logical units.</summary>
    public Size ViewportSize
    {
        get => _viewport;
        set
        {
            Validate(value.Width, value.Height);
            _viewport = value;
        }
    }

    /// <summary>Requested scroll position, constrained to the current content extent when read.</summary>
    public Point ScrollOffset
    {
        get => new(X.Offset, Y.Offset);
        set
        {
            Validate(value.X, value.Y);
            _scroll = value;
        }
    }

    private static void Validate(double x, double y)
    {
        if (!(x >= 0 && y >= 0) || double.IsInfinity(x) || double.IsInfinity(y))
            throw new ArgumentOutOfRangeException(nameof(x), "Coordinates must be finite and nonnegative.");
    }

    private Axis X => new(_columns, FrozenColumns, _viewport.Width, _scroll.X);
    private Axis Y => new(_rows, FrozenRows, _viewport.Height, _scroll.Y);

    /// <summary>Returns the unclipped cell rectangle, including partially scrolled cells.</summary>
    public Rect GetCellBounds(int row, int column) =>
        new(X.Position(column), Y.Position(row), _columns.GetSize(column), _rows.GetSize(row));

    /// <summary>Hits only visible cells. The right and bottom edges belong to the following cells.</summary>
    public bool TryGetCell(Point point, out int row, out int column)
    {
        row = Y.At(point.Y);
        column = X.At(point.X);
        if (row >= 0 && column >= 0) return true;
        row = column = -1;
        return false;
    }

    /// <summary>Returns a viewport-relative clip, possibly empty if frozen items fill the available space.</summary>
    public Rect GetPaneClip(DrawingTablePane pane)
    {
        var x = X.Interval(FixedX(pane));
        var y = Y.Interval(FixedY(pane));
        return new Rect(x.Start, y.Start, x.End - x.Start, y.End - y.Start);
    }

    /// <summary>Returns the smallest index rectangle covering all visible cells, including partial cells.</summary>
    public DrawingCellRange GetVisibleCells(DrawingTablePane pane)
    {
        var x = X.Visible(FixedX(pane));
        var y = Y.Visible(FixedY(pane));
        return x.Count == 0 || y.Count == 0 ? default : new DrawingCellRange(y.First, x.First, y.Count, x.Count);
    }

    /// <summary>Returns the nearest scroll position revealing the cell. Frozen axes do not move.</summary>
    public Point GetOffsetToShow(int row, int column) => new(X.Show(column), Y.Show(row));

    private static bool FixedX(DrawingTablePane pane) => pane switch
    {
        DrawingTablePane.Corner or DrawingTablePane.FrozenColumns => true,
        DrawingTablePane.FrozenRows or DrawingTablePane.Body => false,
        _ => throw new ArgumentOutOfRangeException(nameof(pane))
    };
    private static bool FixedY(DrawingTablePane pane) => pane is DrawingTablePane.Corner or DrawingTablePane.FrozenRows;

    private readonly struct Axis
    {
        private readonly DrawingAxisLayout _axis;
        private readonly int _frozen;
        private readonly double _limit, _split;
        internal readonly double Offset;

        internal Axis(DrawingAxisLayout axis, int frozen, double limit, double offset)
        {
            _axis = axis;
            _frozen = frozen;
            _limit = limit;
            _split = Math.Min(limit, axis.GetOffset(frozen));
            Offset = Math.Min(offset, Math.Max(0, axis.TotalSize - limit));
        }

        internal double Position(int index) => _axis.GetOffset(index) - (index < _frozen ? 0 : Offset);
        internal int At(double p) => p >= 0 && p < _limit ? _axis.IndexAt(p < _split ? p : p + Offset) : -1;
        internal (double Start, double End) Interval(bool frozen) => frozen ? (0, _split) : (_split, _limit);

        internal (int First, int Count) Visible(bool frozen)
        {
            var (start, end) = Interval(frozen);
            if (end <= start) return default;
            var first = At(start);
            if (first < 0) return default;
            var last = _axis.Before(end + (frozen ? 0 : Offset));
            return (first, last - first + 1);
        }

        internal double Show(int index)
        {
            var size = _axis.GetSize(index);
            if (index < _frozen || _limit <= _split || size == 0) return Offset;
            var start = _axis.GetOffset(index);
            var far = start + size - _limit;
            var near = start - _split;
            // For an oversized item reveal as much as possible without jumping to the other edge.
            return Math.Max(Math.Min(near, far), Math.Min(Offset, Math.Max(near, far)));
        }
    }
}
