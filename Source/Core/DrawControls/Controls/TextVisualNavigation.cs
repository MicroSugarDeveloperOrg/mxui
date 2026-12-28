using System.Globalization;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// A managed snapshot of the actual layout's grapheme edges. No font measurement,
// substring shaping, native layout or frame context survives in this object.
public sealed class TextVisualNavigation
{
    private const double Epsilon = 0.0001;
    private readonly TextLayoutMetrics _metrics;
    private readonly Dictionary<TextCaretPosition, Rect> _carets = new();
    private readonly List<Edge>[] _lines;
    private readonly Cell[][] _cells;
    private readonly bool[] _lineRightToLeft;
    private readonly record struct Edge(TextCaretPosition Position, Rect Bounds);
    private readonly record struct Cell(Edge Leading, Edge Trailing);

    public TextVisualNavigation(IMultilineTextGeometryContext context, TextLayout layout)
    {
        _metrics = layout.Metrics;
        _lines = new List<Edge>[_metrics.LineCount];
        _cells = new Cell[_metrics.LineCount][];
        _lineRightToLeft = new bool[_metrics.LineCount];
        var text = layout.Request.Text; var paragraphStart = 0;
        for (var end = 0; end <= text.Length; end++)
        {
            if (end < text.Length && text[end] != '\r' && text[end] != '\n') continue;
            var rtl = new TextBidiLevels(text.Substring(paragraphStart, end - paragraphStart), layout.Request.Direction).BaseLevel != 0;
            for (var line = 0; line < _metrics.LineCount; line++)
                if (_metrics.Lines[line].TextStart >= paragraphStart && _metrics.Lines[line].TextStart <= end) _lineRightToLeft[line] = rtl;
            if (end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n') end++;
            paragraphStart = end + 1;
        }
        var boundaries = StringInfo.ParseCombiningCharacters(layout.Request.Text)
            .Concat(new[] { layout.Request.Text.Length }).ToArray();
        foreach (var offset in boundaries)
            foreach (var affinity in new[] { TextCaretAffinity.Downstream, TextCaretAffinity.Upstream })
            {
                var position = new TextCaretPosition(offset, affinity);
                _carets.Add(position, context.GetCaretBounds(layout, position));
            }
        for (var index = 0; index < _lines.Length; index++)
        {
            var line = _metrics.Lines[index];
            var cells = new List<Cell>();
            var edges = new List<Edge>();
            var first = Array.BinarySearch(boundaries, line.TextStart);
            var last = Array.BinarySearch(boundaries, line.TextStart + line.TextLength);
            for (var i = first; i < last; i++)
            {
                var leading = EdgeAt(boundaries[i], TextCaretAffinity.Downstream);
                var trailing = EdgeAt(boundaries[i + 1], TextCaretAffinity.Upstream);
                cells.Add(new Cell(leading, trailing)); edges.Add(leading); edges.Add(trailing);
            }
            if (edges.Count == 0) edges.Add(EdgeAt(line.TextStart, TextCaretAffinity.Downstream));
            _cells[index] = cells.ToArray();
            _lines[index] = edges.OrderBy(edge => edge.Bounds.X).ToList();
        }
    }

    private Edge EdgeAt(int offset, TextCaretAffinity affinity)
    {
        var position = new TextCaretPosition(offset, affinity);
        return new Edge(position, _carets[position]);
    }

    private int LineAt(TextCaretPosition position)
    {
        var bounds = _carets[position];
        for (var i = 0; i < _lines.Length; i++)
            if (Math.Abs(_metrics.Lines[i].Top - bounds.Y) < Epsilon) return i;
        throw new NotSupportedException("Caret geometry does not identify a visible line.");
    }

    public TextCaretPosition Move(TextCaretPosition current, bool right)
    {
        var index = LineAt(current);
        var x = _carets[current].X;
        var edges = _lines[index];
        var candidates = edges.Where(edge => right ? edge.Bounds.X > x + Epsilon : edge.Bounds.X < x - Epsilon);
        var next = right ? candidates.FirstOrDefault() : candidates.LastOrDefault();
        if (next.Bounds.Height > 0)
        {
            var targetX = next.Bounds.X;
            // Prefer the edge belonging to the grapheme we actually traverse.
            // Distinct logical positions at the same visual coordinate are aliases,
            // not extra zero-distance arrow-key stops.
            var crossed = new List<Edge>();
            foreach (var cell in _cells[index])
            {
                if (Near(cell.Leading.Bounds.X, x) && Near(cell.Trailing.Bounds.X, targetX)) crossed.Add(cell.Trailing);
                if (Near(cell.Trailing.Bounds.X, x) && Near(cell.Leading.Bounds.X, targetX)) crossed.Add(cell.Leading);
            }
            return (crossed.Count != 0 ? crossed : edges.Where(edge => Near(edge.Bounds.X, targetX)))
                .OrderBy(edge => Math.Abs(edge.Position.TextPosition - current.TextPosition))
                .ThenBy(edge => edge.Position.Affinity).First().Position;
        }

        // Paragraph flow decides the adjacent line. Its logical start/end can
        // sit inside a reordered run; enter at the actual visual edge instead.
        var fromEnd = right != _lineRightToLeft[index];
        if (fromEnd && index + 1 < _lines.Length) return LineEdge(index + 1, leading: true);
        if (!fromEnd && index > 0) return LineEdge(index - 1, leading: false);
        return current;
    }

    private TextCaretPosition LineEdge(int index, bool leading)
    {
        var line = _metrics.Lines[index]; var edges = _lines[index];
        var right = leading == _lineRightToLeft[index];
        var x = right ? edges[edges.Count - 1].Bounds.X : edges[0].Bounds.X;
        var logical = leading ? line.TextStart : line.TextStart + line.TextLength;
        return edges.Where(edge => Near(edge.Bounds.X, x))
            .OrderBy(edge => Math.Abs(edge.Position.TextPosition - logical))
            .ThenBy(edge => edge.Position.Affinity).First().Position;
    }

    public TextCaretPosition LineBoundary(TextCaretPosition current, bool leading)
        => LineEdge(LineAt(current), leading);
    /// <summary>Paragraph flow at a displayed caret, including independently resolved Auto paragraphs.</summary>
    public bool IsRightToLeftAt(TextCaretPosition position) => _lineRightToLeft[LineAt(position)];

    public TextCaretPosition Collapse(TextCaretPosition anchor, TextCaretPosition caret, bool right)
    {
        var first = _carets[anchor]; var second = _carets[caret];
        var comparison = first.Y.CompareTo(second.Y);
        if (comparison == 0) comparison = first.X.CompareTo(second.X);
        return right == (comparison <= 0) ? caret : anchor;
    }

    private static bool Near(double first, double second) => Math.Abs(first - second) < Epsilon;
}
