using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Marks a layout source usable outside the active draw callback.</summary>
public interface IDetachedLayoutSource { }

// Only a formatter lease can request this path. Public DrawTextLayout continues
// to require an exact layout owner and generation match.
/// <summary>Allows a formatter to draw one retained paragraph line on a compatible backend.</summary>
public interface IRetainedLineTarget
{
    /// <summary>Attempts to draw the requested paragraph line without taking ownership.</summary>
    bool TryDrawLine(TextLayout layout, int index, Point paragraphOrigin, Color color);
}

/// <summary>Creates layouts and formatters on the originating thread while the optional scope remains current.</summary>
internal sealed class DetachedTextProvider(Func<TextLayoutRequest, TextLayout?> create, TextLayoutScope? scope = null,
    IFontCoverage? coverage = null) : ITextLayoutProvider, IFontCoverageSource
{
    /// <summary>Gets the optional coverage service of the shaping backend.</summary>
    public IFontCoverage? FontCoverage => coverage;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId || scope?.HasCurrentGeneration() == false)
            throw new InvalidOperationException("The provider requires its original thread and surface generation.");
    }

    /// <inheritdoc/>
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        var layout = create(request ?? throw new ArgumentNullException(nameof(request))) ?? throw new NotSupportedException();
        if (scope is not null)
        {
            layout.GeometryIsCurrent = scope.HasCurrentGeneration;
            layout.Scope = scope;
        }
        return layout;
    }

    /// <inheritdoc/>
    public ITextFormatter CreateTextFormatter(TextLayoutRequest paragraph)
    {
        Check();
        return new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));
    }
}

// Shared by snapshot and surface providers. Pages retain suffix-local coordinates.
// The cache owns one reference. A line can outlive eviction or formatter disposal.
/// <summary>Formats lines with bounded page caching. Dispose the formatter and each returned line independently.</summary>
internal sealed class RetainedParagraph(ITextLayoutProvider provider, TextLayoutRequest paragraph) : ITextFormatter
{
    private sealed class Page(int offset, TextLayout layout)
    {
        private int _refs = 1;
        internal int Offset => offset;
        internal TextLayout Layout => layout;
        // Accounting estimate includes UTF-16, clusters, glyphs, runs and line metrics.
        internal long Bytes { get; } = 512L + 64L * layout.Request.Text.Length
            + 192L * layout.Metrics.Lines.Count + 256L * (layout.Request.RichText?.Runs.Count ?? 0);
        internal void Retain() => _refs++;
        internal void Release() { if (--_refs == 0) layout.Dispose(); }
    }

    private Color DefaultForeground => paragraph.ParagraphOptions?.DefaultForeground ?? Colors.Black;
    private const long Budget = 4L * 1024 * 1024;
    private readonly LinkedList<Page> _cache = new();
    private long _bytes;
    private int[]? _boundaries;
    private bool _disposed;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var page in _cache) page.Release();
        _cache.Clear();
        _bytes = 0;
    }

    private TextLayoutRequest Slice(int start, int length, double width, TextLayoutWrapping wrapping)
    {
        var rich = paragraph.RichText?.GetFragment(start, length);
        return new TextLayoutRequest(rich?.Text ?? paragraph.Text.Substring(start, length), paragraph.Style,
            new Size(width, double.PositiveInfinity), wrapping, paragraph.Alignment, TextLayoutTrimming.None,
            paragraph.Direction, null, paragraph.LineHeight, paragraph.Language, rich, paragraph.ParagraphOptions)
            { LineSpacing = paragraph.LineSpacing };
    }

    private Page Acquire(int start, double width)
    {
        for (var node = _cache.First; node != null; node = node.Next)
        {
            var page = node.Value;
            if (page.Offset != start || page.Layout.Request.Constraint.Width != width) continue;
            _cache.Remove(node);
            _cache.AddFirst(node);
            page.Retain();
            return page;
        }
        var next = new Page(start, provider.CreateTextLayout(Slice(start, paragraph.Text.Length - start, width, TextLayoutWrapping.Wrap)));
        if (next.Bytes <= Budget)
        {
            while (_bytes + next.Bytes > Budget)
            {
                var oldest = _cache.Last!.Value;
                _cache.RemoveLast();
                _bytes -= oldest.Bytes;
                oldest.Release();
            }
            next.Retain();
            _cache.AddFirst(next);
            _bytes += next.Bytes;
        }
        return next;
    }

    /// <inheritdoc/>
    public IFormattedTextLine? FormatLine(int start, double width, IFormattedTextLine? previous = null)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(RetainedParagraph));
        if (!(width > 0) || double.IsInfinity(width)) throw new ArgumentOutOfRangeException(nameof(width));
        if ((uint)start > (uint)paragraph.Text.Length) throw new ArgumentOutOfRangeException(nameof(start));
        if (previous is not null)
        {
            if (previous is not Line prior || prior.Owner != this || prior.Start + prior.Length != start)
                throw new ArgumentException("Expected the preceding line from this paragraph.", nameof(previous));
            prior.Check();
            if (prior.Length == 0 || (start == paragraph.Text.Length && prior.NewlineLength == 0)) return null;
        }
        if (start != 0 && start != paragraph.Text.Length &&
            Array.BinarySearch(_boundaries ??= System.Globalization.StringInfo.ParseCombiningCharacters(paragraph.Text), start) < 0)
            throw new ArgumentException("Cannot split a text element.", nameof(start));

        Page page;
        int index = 0;
        if (previous is Line last && last.CanContinue(width))
        {
            page = last.Page;
            page.Retain();
            index = last.Index + 1;
        }
        else page = Acquire(start, width);
        try
        {
            var layout = page.Layout;
            if (!layout.TryGetGeometry(out var geometry)) throw new NotSupportedException();
            var lines = layout.Metrics.Lines;
            if (lines.Count == 0 && start == paragraph.Text.Length)
            {
                using var sample = provider.CreateTextLayout(new TextLayoutRequest("M", paragraph.Style, lineHeight: paragraph.LineHeight));
                var m = sample.Metrics.Lines.First();
                return new Line(this, page, geometry!, new(0, 0, 0, 0, 0, m.Height, m.Baseline), 0, 0, 0);
            }
            if (index >= lines.Count || lines[index].TextStart != start - page.Offset) throw new NotSupportedException();
            int end = index + 1 < lines.Count ? page.Offset + lines[index + 1].TextStart : paragraph.Text.Length;
            int newline = end > start && paragraph.Text[end - 1] is '\n' or '\r' ? 1 : 0;
            if (newline == 1 && end - start >= 2 && paragraph.Text[end - 2] == '\r' && paragraph.Text[end - 1] == '\n') newline++;
            return new Line(this, page, geometry!, lines[index], end - start, newline, index);
        }
        finally { page.Release(); }
    }

    private sealed class Line : IFormattedTextLine
    {
        private readonly Page _page;
        private readonly TextLineMetrics _metrics;
        private readonly ITextGeometry _geometry;
        private bool _disposed;
        internal RetainedParagraph Owner { get; }
        internal Page Page => _page;
        internal int Index { get; }
        internal bool CanContinue(double width) => _page.Layout.Request.Constraint.Width == width &&
            Index + 1 < _page.Layout.Metrics.Lines.Count;
        public int Start => _page.Offset + _metrics.TextStart;
        public int Length { get; }
        public int NewlineLength { get; }
        public int TrailingWhitespaceLength => _metrics.TrailingWhitespaceLength;
        public double Width => _metrics.Width;
        public double WidthIncludingTrailingWhitespace => _metrics.WidthIncludingTrailingWhitespace;
        public double Height => _metrics.Height;
        public double Baseline => _metrics.Baseline - _metrics.Top;
        internal Line(RetainedParagraph owner, Page page, ITextGeometry geometry, TextLineMetrics metrics, int length, int newline, int index)
        {
            Owner = owner;
            Index = index;
            _page = page;
            page.Retain();
            _metrics = metrics;
            _geometry = geometry;
            Length = length;
            NewlineLength = newline;
        }
        public void Dispose() { if (!_disposed) { _disposed = true; _page.Release(); } }
        internal void Check()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(Line));
            _page.Layout.VerifyGeometryAccess();
        }
        public TextHitTestResult HitTestPoint(Point point)
        {
            Check();
            if (double.IsNaN(point.Y) || double.IsInfinity(point.Y)) throw new ArgumentOutOfRangeException(nameof(point));
            var hit = _geometry.HitTestPoint(new(point.X + _metrics.Left, _metrics.Top + Height / 2));
            return new(new(_page.Offset + hit.Position.TextPosition, hit.Position.Affinity), hit.LineIndex, hit.IsInside && point.Y >= 0 && point.Y < Height);
        }
        public Rect HitTestTextPosition(TextCaretPosition position)
        {
            Check();
            var index = position.TextPosition;
            if (index < Start || index > Start + Length) throw new ArgumentOutOfRangeException(nameof(position));
            int end = Start + Length - NewlineLength;
            var rect = _geometry.HitTestTextPosition(new(Math.Min(end, index) - _page.Offset,
                index == Start ? TextCaretAffinity.Downstream : index >= end ? TextCaretAffinity.Upstream : position.Affinity));
            return new(rect.X - _metrics.Left, 0, rect.Width, Height);
        }
        public IReadOnlyList<Rect> HitTestTextRange(int start, int length)
        {
            Check();
            if (start < Start || length < 0 || start > Start + Length - length) throw new ArgumentOutOfRangeException(nameof(start));
            var visible = Math.Min(length, Start + Length - NewlineLength - start);
            if (visible <= 0) return Array.Empty<Rect>();
            return _geometry.HitTestTextRange(start - _page.Offset, visible)
                .Select(r => new Rect(r.X - _metrics.Left, r.Y - _metrics.Top, r.Width, r.Height)).ToArray();
        }
        public void Draw(ITextLayoutContext context, Point origin)
        {
            Check();
            if (context is null) throw new ArgumentNullException(nameof(context));
            int visible = Length - NewlineLength;
            if (visible == 0) return;
            var offset = new Point(origin.X - _metrics.Left, origin.Y - _metrics.Top);
            if (_page.Layout is AdvancedTextLayout composed && context is IMultilineTextGeometryContext geometry)
            {
                composed.DrawLine(geometry, offset, Owner.DefaultForeground, Index);
                return;
            }
            if (context is IRetainedLineTarget target &&
                target.TryDrawLine(_page.Layout, Index, offset, Owner.DefaultForeground)) return;

            // Backends without retained line drawing can only shape the visible text.
            using var ink = context.CreateTextLayout(Owner.Slice(Start, visible, double.PositiveInfinity, TextLayoutWrapping.NoWrap));
            var first = ink.Metrics.Lines.First();
            context.DrawTextLayout(ink, new Point(origin.X - first.Left, origin.Y + Baseline - first.Baseline), Owner.DefaultForeground);
        }
    }
}
