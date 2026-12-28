namespace MicroSugar.Mxui.Rendering;

// Horizontal edges are supplied by the renderer's native layout, never by
// measuring an unrelated font or reshaping a substring in this shared layer.
/// <summary>Describes the horizontal leading and trailing edges of a UTF-16 text range.</summary>
public readonly record struct TextGeometryCell(int Start, int End, double Leading, double Trailing);

/// <summary>Builds caret and selection geometry from renderer-supplied line cells in logical coordinates.</summary>
public sealed class TextGeometry : ITextGeometry
{
    /// <summary>Rejects trimmed, clipped or grapheme-splitting line boxes before native geometry is read.</summary>
    public static void ValidateLines(TextLayoutRequest request, TextLayoutMetrics metrics) => _ = new TextGeometryMap(request, metrics);
    Rect ITextGeometry.HitTestTextPosition(TextCaretPosition position) => Caret(position);
    TextHitTestResult ITextGeometry.HitTestPoint(Point point) => Hit(point);
    IReadOnlyList<Rect> ITextGeometry.HitTestTextRange(int start, int length) => Range(start, length);
    private readonly TextLayoutMetrics _metrics;
    private readonly TextGeometryMap _map;
    private readonly Func<int, IReadOnlyList<TextGeometryCell>> _readLine;
    private readonly Func<int, double> _emptyX;
    private readonly double _emptyHeight;
    private readonly Dictionary<int, IReadOnlyList<TextGeometryCell>> _lines = new();

    /// <summary>Builds caret and selection geometry from renderer-supplied line cells in logical coordinates.</summary>
    public TextGeometry(TextLayoutRequest request, TextLayoutMetrics metrics,
        Func<int, IReadOnlyList<TextGeometryCell>> readLine, Func<int, double> emptyX, double emptyHeight)
    {
        _metrics = metrics; _map = new TextGeometryMap(request, metrics);
        _readLine = readLine; _emptyX = emptyX; _emptyHeight = emptyHeight;
    }

    private IReadOnlyList<TextGeometryCell> Cells(int index)
    {
        if (_lines.TryGetValue(index, out var cells)) return cells;
        cells = _readLine(index);
        _lines.Add(index, cells);
        return cells;
    }

    /// <summary>Returns the caret bounds at a text-element boundary.</summary>
    public Rect Caret(TextCaretPosition position)
    {
        var index = _map.LineFor(position);
        if (index < 0) return new Rect(0, 0, 1, _emptyHeight);
        var line = _metrics.Lines[index];
        var cells = Cells(index);
        double? x = null;
        if (position.Affinity == TextCaretAffinity.Upstream)
            foreach (var cell in cells) if (cell.End == position.TextPosition) { x = cell.Trailing; break; }
        if (x is null)
            foreach (var cell in cells) if (cell.Start == position.TextPosition) { x = cell.Leading; break; }
        if (x is null)
            foreach (var cell in cells) if (cell.End == position.TextPosition) { x = cell.Trailing; break; }
        return new Rect(x ?? _emptyX(index), line.Top, 1, line.Height);
    }

    /// <summary>Returns the caret nearest a layout-local point and whether the point is inside the text.</summary>
    public TextHitTestResult Hit(Point point)
    {
        var index = _map.LineAt(point);
        if (index < 0) return new TextHitTestResult(default, -1, false);
        var line = _metrics.Lines[index];
        var best = new TextCaretPosition(line.TextStart);
        var distance = double.PositiveInfinity;
        // Native visual edges need not be monotone in logical order (bidi).
        foreach (var cell in Cells(index))
        {
            Consider(cell.Start, TextCaretAffinity.Downstream, cell.Leading);
            Consider(cell.End, TextCaretAffinity.Upstream, cell.Trailing);
        }
        return new TextHitTestResult(best, index, _map.IsInside(point, index));
        void Consider(int offset, TextCaretAffinity affinity, double x)
        {
            var next = Math.Abs(x - point.X);
            if (next >= distance) return;
            distance = next; best = new TextCaretPosition(offset, affinity);
        }
    }

    /// <summary>Returns the selection rectangles for a UTF-16 range.</summary>
    public IReadOnlyList<Rect> Range(int start, int length)
    {
        _map.ValidateRange(start, length);
        var result = new List<Rect>();
        if (length == 0) return result;
        for (var index = 0; index < _metrics.LineCount; index++)
        {
            var line = _metrics.Lines[index];
            if (line.TextStart >= start + length || line.TextStart + line.TextLength <= start) continue;
            foreach (var cell in Cells(index).Where(cell => cell.Start >= start && cell.End <= start + length)
                .OrderBy(cell => Math.Min(cell.Leading, cell.Trailing)))
            {
                var left = Math.Min(cell.Leading, cell.Trailing);
                var width = Math.Abs(cell.Trailing - cell.Leading);
                if (width == 0) continue;
                if (result.Count > 0 && result[result.Count - 1] is var previous &&
                    previous.Y == line.Top && left <= previous.Right + 0.001)
                    result[result.Count - 1] = new Rect(previous.X, previous.Y,
                        Math.Max(previous.Right, left + width) - previous.X, line.Height);
                else result.Add(new Rect(left, line.Top, width, line.Height));
            }
        }
        return result;
    }
}
