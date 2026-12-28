namespace MicroSugar.Mxui.DrawControls;

// Row headers: a leading strip beside the body. Its content layer is translated exactly like the row content layer,
// so vertical scrolling stays a translation; headers are arranged only when rows are (re)arranged. Columns, headers,
// hit testing and decorations keep body coordinates; ContentWidth excludes the strip.
public partial class DrawingDataGridPresenter
{
    private readonly DrawingPanel _rowHeaderBody = new() { ClipToBounds = true };
    private readonly DrawingPanel _rowHeaderContent = new() { ClipToBounds = false };
    private readonly DrawingDataGridRowHeader _rowHeaderCorner = new(corner: true);
    private readonly Dictionary<DrawingDataGridRow, DrawingDataGridRowHeader> _rowHeaderCells = new();
    private int _rowHeaderPass;

    internal double RowHeaderExtent => _owner is { IsDisposed: false, ShowsRowHeaders: true } owner ? Math.Min(LayoutRect.Width, owner.EffectiveRowHeaderWidth) : 0;
    internal double ContentWidth => Math.Max(0, LayoutRect.Width - RowHeaderExtent);
    internal IEnumerable<DrawingDataGridRowHeader> RealizedRowHeaders => _rowHeaderCells.Values.Where(header => header.IsVisible);
    internal DrawingDataGridRowHeader RowHeaderCorner => _rowHeaderCorner;

    private void InitializeRowHeaders()
    {
        _rowHeaderBody.Children.Add(_rowHeaderContent);
        Children.Add(_rowHeaderBody); Children.Add(_rowHeaderCorner);
        _rowHeaderBody.IsVisible = _rowHeaderCorner.IsVisible = false;
    }

    private void ArrangeRowHeaderFrame(Size size, double headerHeight)
    {
        var width = RowHeaderExtent;
        _rowHeaderBody.IsVisible = width > 0;
        _rowHeaderCorner.IsVisible = width > 0 && headerHeight > 0;
        _rowHeaderBody.Arrange(new Rect(0, headerHeight, width, Math.Max(0, size.Height - headerHeight)));
        _rowHeaderCorner.Arrange(new Rect(0, 0, width, headerHeight));
    }

    private void TranslateRowHeaders(double top)
    {
        if (RowHeaderExtent <= 0) return;
        _rowHeaderContent.LocalInkBounds = new Rect(0, 0, RowHeaderExtent, BodyHeight);
        _rowHeaderContent.Arrange(new Rect(0, top, RowHeaderExtent, BodyHeight));
    }

    private void BeginRowHeaderPass() => _rowHeaderPass++;

    private void ArrangeRowHeader(DrawingDataGrid owner, DrawingDataGridRow row, double top, double height)
    {
        var width = RowHeaderExtent; if (width <= 0) return;
        if (!_rowHeaderCells.TryGetValue(row, out var header))
        {
            header = new DrawingDataGridRowHeader(); _rowHeaderCells.Add(row, header);
            _rowHeaderContent.Children.Add(header);
        }
        header.Pass = _rowHeaderPass; header.Bind(owner, row); row.RowHeader = header;
        if (!header.IsVisible) header.IsVisible = true;
        header.Arrange(new Rect(0, top, width, height));
    }

    // Headers of rows that left the window are hidden (rows are pooled); those of disposed rows are released.
    private void CompleteRowHeaderPass()
    {
        if (_rowHeaderCells.Count == 0) return;
        List<DrawingDataGridRow>? released = null;
        foreach (var pair in _rowHeaderCells)
        {
            if (pair.Key.IsDisposed) { (released ??= new()).Add(pair.Key); continue; }
            if (pair.Value.Pass != _rowHeaderPass && pair.Value.IsVisible) { pair.Value.IsVisible = false; if (ReferenceEquals(pair.Key.RowHeader, pair.Value)) pair.Key.RowHeader = null; }
        }
        if (released is not null) foreach (var row in released) { var header = _rowHeaderCells[row]; _rowHeaderCells.Remove(row); header.Dispose(); }
    }

    private void ClearRowHeaders(DrawingNotificationBatch cleanup)
    {
        var headers = _rowHeaderCells.Values.ToArray(); _rowHeaderCells.Clear();
        foreach (var header in headers) { if (header.Row is { } row && ReferenceEquals(row.RowHeader, header)) row.RowHeader = null; cleanup.Dispose(header); }
    }
}

// Frozen row details / group headers stay within the viewport; unfrozen ones span the column extent and scroll horizontally.
public partial class DrawingDataGridPresenter
{
    private double DetailsX(DrawingDataGrid owner) => owner.AreRowDetailsFrozen ? 0 : -HorizontalOffset;
    private double DetailsWidth(DrawingDataGrid owner) => owner.AreRowDetailsFrozen ? ContentWidth : Math.Max(ContentWidth, ExtentWidth);
}
