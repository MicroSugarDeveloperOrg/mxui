using System.Globalization;

namespace MicroSugar.Mxui.Rendering;

// Shared indexing/visibility rules only. Native backends supply all horizontal
// caret and selection geometry; this map never estimates glyph widths.
internal sealed class TextGeometryMap
{
    private readonly TextLayoutRequest _request;
    private readonly TextLayoutMetrics _metrics;
    private readonly int[] _boundaries;
    internal TextGeometryMap(TextLayoutRequest request, TextLayoutMetrics metrics)
    {
        _request = request;
        _metrics = metrics;
        _boundaries = StringInfo.ParseCombiningCharacters(request.Text).Concat(new[] { request.Text.Length }).ToArray();
        if (request.Trimming != TextLayoutTrimming.None || metrics.Lines.Any(line => line.IsTrimmed ||
                line.Top + line.Height > metrics.Size.Height + 0.001))
            throw new NotSupportedException("Text geometry requires untrimmed, fully visible line boxes.");
        foreach (var line in metrics.Lines)
            if (Array.BinarySearch(_boundaries, line.TextStart) < 0 ||
                Array.BinarySearch(_boundaries, line.TextStart + line.TextLength) < 0)
                throw new NotSupportedException("The native line splits a text element.");
    }

    internal void ValidateBoundary(int position)
    {
        if (position < 0 || position > _request.Text.Length || Array.BinarySearch(_boundaries, position) < 0)
            throw new ArgumentOutOfRangeException(nameof(position), "Caret positions must be UTF-16 text-element boundaries.");
    }

    internal int LineFor(TextCaretPosition position)
    {
        ValidateBoundary(position.TextPosition);
        if (_request.Text.Length == 0) return -1;
        var selected = -1;
        for (var index = 0; index < _metrics.LineCount; index++)
        {
            var line = _metrics.Lines[index];
            if (position.TextPosition < line.TextStart || position.TextPosition > line.TextStart + line.TextLength) continue;
            selected = index;
            if (position.Affinity == TextCaretAffinity.Upstream) break;
        }
        if (selected < 0) throw new NotSupportedException("The text position is not in a visible line.");
        return selected;
    }

    internal int LineAt(Point point)
    {
        if (double.IsNaN(point.X) || double.IsInfinity(point.X) || double.IsNaN(point.Y) || double.IsInfinity(point.Y))
            throw new ArgumentOutOfRangeException(nameof(point));
        if (_request.Text.Length == 0) return -1;
        var best = -1;
        var distance = double.PositiveInfinity;
        for (var index = 0; index < _metrics.LineCount; index++)
        {
            var line = _metrics.Lines[index];
            if (point.Y >= line.Top && point.Y < line.Top + line.Height) return index;
            var next = Math.Max(line.Top - point.Y, point.Y - line.Top - line.Height);
            if (next < distance) { best = index; distance = next; }
        }
        if (best < 0) throw new NotSupportedException("The layout has no visible text lines.");
        return best;
    }

    internal TextCaretPosition Snap(int position, TextCaretAffinity affinity, int lineIndex)
    {
        var line = _metrics.Lines[lineIndex];
        position = Math.Max(line.TextStart, Math.Min(line.TextStart + line.TextLength, position));
        var boundary = Array.BinarySearch(_boundaries, position);
        if (boundary < 0) position = _boundaries[affinity == TextCaretAffinity.Upstream ? ~boundary : ~boundary - 1];
        return new TextCaretPosition(position, affinity);
    }

    internal bool IsInside(Point point, int lineIndex)
    {
        if (lineIndex < 0) return false;
        var line = _metrics.Lines[lineIndex];
        return line.WidthIncludingTrailingWhitespace > 0 && point.X >= line.OuterLeft &&
            point.X < line.OuterLeft + line.WidthIncludingTrailingWhitespace &&
            point.Y >= line.Top && point.Y < line.Top + line.Height;
    }

    internal void ValidateRange(int start, int length)
    {
        if (start < 0 || length < 0 || start > _request.Text.Length - length)
            throw new ArgumentOutOfRangeException(nameof(start));
        LineFor(new TextCaretPosition(start));
        LineFor(new TextCaretPosition(start + length, TextCaretAffinity.Upstream));
    }
}
