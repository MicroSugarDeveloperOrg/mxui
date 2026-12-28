namespace MicroSugar.Mxui.DrawControls;

/// <summary>A retained, backend-measured geometry snapshot for one visible text value.
/// Coordinates are element-local logical pixels; offsets are UTF-16 text-element boundaries.
/// No native text layout or drawing-session resource is retained.</summary>
public sealed class DrawingSemanticTextGeometry
{
    private readonly int[] _boundaries;
    private readonly Rect[] _carets;
    private readonly Rect[][] _elements;

    public long Version { get; }
    public string Text { get; }
    public Rect ClipBounds { get; }
    public IReadOnlyList<int> Boundaries { get; }

    public DrawingSemanticTextGeometry(long version, string text, Rect clipBounds,
        IReadOnlyList<int> boundaries, IReadOnlyList<Rect> carets,
        IReadOnlyList<IReadOnlyList<Rect>> elements)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (boundaries is null) throw new ArgumentNullException(nameof(boundaries));
        if (carets is null) throw new ArgumentNullException(nameof(carets));
        if (elements is null) throw new ArgumentNullException(nameof(elements));
        _boundaries = boundaries.ToArray();
        _carets = carets.ToArray();
        _elements = elements.Select(bounds => bounds?.ToArray() ??
            throw new ArgumentException("Element bounds cannot be null.", nameof(elements))).ToArray();
        if (_boundaries.Length == 0 || _boundaries[0] != 0 ||
            _boundaries[_boundaries.Length - 1] != text.Length ||
            _carets.Length != _boundaries.Length || _elements.Length != _boundaries.Length - 1)
            throw new ArgumentException("Text geometry boundaries do not match the text.", nameof(boundaries));
        for (var i = 1; i < _boundaries.Length; i++)
            if (_boundaries[i] <= _boundaries[i - 1])
                throw new ArgumentException("Text geometry boundaries must increase.", nameof(boundaries));
        Version = version;
        Text = text;
        ClipBounds = clipBounds;
        Boundaries = Array.AsReadOnly(_boundaries);
    }

    /// <summary>Logical starts of shaped visual lines, including soft wraps.</summary>
    public IReadOnlyList<int> LineStarts
    {
        get
        {
            var starts = new List<int> { 0 };
            for (var index = 1; index < _carets.Length; index++)
                if (_carets[index].Y != _carets[index - 1].Y) starts.Add(_boundaries[index]);
            return starts.Distinct().ToArray();
        }
    }

    /// <summary>Explicit paragraph starts in UTF-16, treating CRLF as one separator.
    /// Used before a shaped geometry snapshot is available.</summary>
    public static IReadOnlyList<int> GetParagraphStarts(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        var starts = new List<int> { 0 };
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] is not ('\r' or '\n')) continue;
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
            starts.Add(index + 1);
        }
        return starts.ToArray();
    }

    public bool TryGetCaretBounds(int offset, out Rect bounds)
    {
        var index = Array.BinarySearch(_boundaries, offset);
        if (index >= 0) { bounds = _carets[index]; return true; }
        bounds = Rect.Zero;
        return false;
    }

    public int HitTest(Point point)
    {
        var nearest = 0;
        var verticalDistance = double.PositiveInfinity;
        var horizontalDistance = double.PositiveInfinity;
        for (var i = 0; i < _carets.Length; i++)
        {
            var caret = _carets[i];
            var dy = Math.Max(caret.Top - point.Y, point.Y - caret.Bottom);
            var vertical = Math.Max(0, dy);
            var horizontal = Math.Abs(caret.X - point.X);
            if (vertical > verticalDistance || vertical == verticalDistance && horizontal >= horizontalDistance) continue;
            nearest = i;
            verticalDistance = vertical;
            horizontalDistance = horizontal;
        }
        return _boundaries[nearest];
    }

    public IReadOnlyList<Rect> GetVisibleRangeBounds(int start, int length)
    {
        if (start < 0 || length < 0 || start > Text.Length - length)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (length == 0 || ClipBounds.IsEmpty) return Array.Empty<Rect>();
        var result = new List<Rect>();
        for (var i = 0; i < _elements.Length; i++)
        {
            if (_boundaries[i + 1] <= start || _boundaries[i] >= start + length) continue;
            foreach (var rect in _elements[i])
            {
                var left = Math.Max(rect.Left, ClipBounds.Left);
                var top = Math.Max(rect.Top, ClipBounds.Top);
                var right = Math.Min(rect.Right, ClipBounds.Right);
                var bottom = Math.Min(rect.Bottom, ClipBounds.Bottom);
                if (right > left && bottom > top) result.Add(new Rect(left, top, right - left, bottom - top));
            }
        }
        return result;
    }

    public bool TryGetVisibleTextRange(out int start, out int end)
    {
        start = end = 0;
        if (Text.Length == 0) return !ClipBounds.IsEmpty;
        var first = -1;
        for (var i = 0; i < _elements.Length; i++)
        {
            var visible = _elements[i].Any(rect =>
                rect.Right > ClipBounds.Left && rect.Left < ClipBounds.Right &&
                rect.Bottom > ClipBounds.Top && rect.Top < ClipBounds.Bottom);
            if (!visible) continue;
            if (first < 0) first = i;
            end = _boundaries[i + 1];
        }
        if (first < 0) return false;
        start = _boundaries[first];
        return true;
    }
}
