using System.Globalization;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

internal sealed class OhosTextCache(bool detached = false)
{
    // Only immediate DrawText lines belong to this cache. CreateTextLayout always transfers ownership.
    private readonly Dictionary<(string, FontDescriptor), LinkedListNode<OhosSoftwareTextLayout>> _lines = new();
    private readonly LinkedList<OhosSoftwareTextLayout> _recent = new();
    private int _characters;
    private static readonly Lazy<bool> CanRecolor = new(() => Abi.OH_GetSdkApiVersion() >= 20);
    internal static bool SupportsRecolor => CanRecolor.Value;
    private nint _fonts;
    internal long Generation { get; private set; }
    // Nothing disposes a detached owner, so it borrows the thread's collection.
    internal nint Fonts => detached ? OhosTextStyle.Collection : _fonts != 0 ? _fonts : _fonts = Abi.OH_Drawing_CreateSharedFontCollection();

    internal void SetGeneration(long generation)
    {
        if (Generation == generation) return;
        Clear();
        Generation = generation;
    }

    internal TextLayout Create(TextLayoutRequest request, long generation)
    {
        SetGeneration(generation);
        if (!AdvancedTextLayout.RequiresComposition(request)) return OhosSoftwareTextLayout.Create(this, request);
        return AdvancedTextLayout.CreateFromShaper(run => OhosSoftwareTextLayout.Create(this, run), request);
    }

    internal void Paint(nint canvas, string value, FontDescriptor style, Point origin, uint ink, DrawingTextOptions options = default)
    {
        if (!_lines.TryGetValue((value, style), out var node))
        {
            var layout = OhosSoftwareTextLayout.Create(this, new TextLayoutRequest(value, style, maxLines: 1), ink);
            if (value.Length > 4096)
            {
                using (layout) layout.Paint(canvas, origin, ink, options);
                return;
            }
            while (_lines.Count >= 128 || _characters + value.Length > 32768)
            {
                var oldest = _recent.Last!.Value;
                _recent.RemoveLast();
                _lines.Remove((oldest.Request.Text, oldest.Request.Style));
                _characters -= oldest.Request.Text.Length;
                oldest.Dispose();
            }
            _characters += value.Length;
            node = _recent.AddFirst(layout);
            _lines.Add((value, style), node);
        }
        else if (node != _recent.First)
        {
            _recent.Remove(node);
            _recent.AddFirst(node);
        }
        node.Value.Paint(canvas, origin, ink, options);
    }

    internal OhosSoftwareTextLayout Validate(TextLayout layout)
    {
        if (layout is not OhosSoftwareTextLayout native) throw new ArgumentException("Foreign layout.", nameof(layout));
        native.Validate(this, Generation);
        return native;
    }

    internal void ClearLines()
    {
        foreach (var item in _recent) item.Dispose();
        _recent.Clear();
        _characters = 0;
        _lines.Clear();
    }

    internal void Clear()
    {
        ClearLines();
        if (_fonts != 0) Abi.OH_Drawing_DestroyFontCollection(_fonts);
        _fonts = 0;
        Generation = -1;
    }
}

internal sealed unsafe class OhosSoftwareTextLayout : SurfaceTextLayout
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Line
    {
        public double Ascent, Descent, CapHeight, XHeight, Width, Height, X, Y;
        public nuint Start, End;
        public fixed uint FirstCharMetrics[16]; // OH_Drawing_Font_Metrics
    }

    private nint _paragraph;
    private uint _color = 0xff000000;
    private int[]? _starts;

    private OhosSoftwareTextLayout(OhosTextCache owner, TextLayoutRequest request, TextLayoutMetrics metrics, nint paragraph)
        : base(request, metrics, owner, owner.Generation) => _paragraph = paragraph;

    // Native empty runs may report a negative sentinel for the longest line.
    // Such runs have no advance, but can still have a valid caret height.
    internal static double Advance(double value) => double.IsFinite(value) && value > 0 ? value : 0;

    // OH_Drawing rounds LineMetrics.height to the nearest integer (e.g. 12.992 + 3.416 = 16.408 -> 16.0),
    // while TypographyPaint still draws descenders down to ascent + descent. Preserve the unrounded ink
    // bottom in Metrics.Size.Height without altering OH_Drawing's inter-line spacing (top += line.Height).
    internal static double LineInkBottom(double top, double lineHeight, double ascent, double descent)
        => top + Math.Max(Advance(lineHeight), Advance(ascent) + Advance(descent));

    internal static OhosSoftwareTextLayout Create(OhosTextCache owner, TextLayoutRequest request, uint ink = 0xff000000)
    {
        nint paragraph = Shape(owner, request, ink);
        try
        {
            var lines = new TextLineMetrics[checked((int)Abi.OH_Drawing_TypographyGetLineCount(paragraph))];
            bool exceeded = Abi.OH_Drawing_TypographyDidExceedMaxLines(paragraph) != 0;
            bool overflow = exceeded;
            double top = 0, width = 0, inkHeight = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                Line line = default;
                if (Abi.OH_Drawing_TypographyGetLineMetricsAt(paragraph, i, (nint)(&line)) == 0)
                {
                    // Empty/placeholder lines can be counted without a first glyph to measure.
                    // Keep the native advances and baseline even when the font metrics are absent.
                    int previous = i == 0 ? 0 : lines[i - 1].TextStart + lines[i - 1].TextLength;
                    line.Start = (nuint)previous;
                    line.End = (nuint)(i == lines.Length - 1 ? request.Text.Length : previous);
                    line.Height = Abi.OH_Drawing_TypographyGetLineHeight(paragraph, i);
                    line.Width = Abi.OH_Drawing_TypographyGetLineWidth(paragraph, i);
                    line.Ascent = Abi.OH_Drawing_TypographyGetAlphabeticBaseline(paragraph);
                    if (lines.Length == 1)
                    {
                        line.Height = Abi.OH_Drawing_TypographyGetHeight(paragraph);
                        line.Width = Abi.OH_Drawing_TypographyGetLongestLine(paragraph);
                    }
                }
                line.Width = Advance(line.Width);
                line.Height = Advance(line.Height);
                line.Ascent = Advance(line.Ascent);
                line.Descent = Advance(line.Descent);
                if (!double.IsFinite(line.X)) line.X = 0;
                int start = Math.Clamp((int)line.Start, 0, request.Text.Length);
                int end = Math.Clamp((int)line.End, start, request.Text.Length);
                while (end > start && request.Text[end - 1] is '\r' or '\n') end--;
                var trimmed = exceeded && i == lines.Length - 1;
                var count = trimmed ? 0 : TextLineEnd.Whitespace(request.Text, start, end - start);
                var trailing = count == 0 ? 0 : RangeAdvance(paragraph, end - count, end);
                lines[i] = MeasureLine(request.Text, start, end, line.X, top, line.Width, line.Height,
                    line.Ascent, trimmed, request.Direction == TextLayoutDirection.RightToLeft, trailing);
                width = Math.Max(width, lines[i].OuterLeft + lines[i].WidthIncludingTrailingWhitespace);
                inkHeight = Math.Max(inkHeight, LineInkBottom(top, line.Height, line.Ascent, line.Descent));
                top += line.Height;
                overflow |= lines[i].OuterLeft < 0;
            }
            double totalHeight = Math.Max(top, inkHeight);
            var metrics = new TextLayoutMetrics(new Size(width, totalHeight), lines, overflow ||
                width > request.Constraint.Width || totalHeight > request.Constraint.Height);
            return new OhosSoftwareTextLayout(owner, request, metrics, paragraph) { _color = ink };
        }
        catch { Abi.OH_Drawing_DestroyTypography(paragraph); throw; }
    }

    // Typography aligns the visible run. Keep the additional range for hit testing.
    internal static TextLineMetrics MeasureLine(string text, int start, int end, double left, double top,
        double width, double height, double ascent, bool trimmed, bool rtl, double trailing)
        => new TextLineMetrics(start, end - start, rtl ? left - trailing : left, top, width + trailing,
            height, top + Math.Clamp(ascent, 0, height), trimmed).WithLineEnd(text, rtl, trailing);

    private static double RangeAdvance(nint paragraph, int start, int end)
    {
        var boxes = Abi.OH_Drawing_TypographyGetRectsForRange(paragraph, start, end, 0, 0);
        if (boxes == 0) return 0;
        try
        {
            var count = checked((int)Abi.OH_Drawing_GetSizeOfTextBox(boxes));
            double total = 0;
            for (int i = 0; i < count; i++)
                total += Advance(Abi.OH_Drawing_GetRightFromTextBox(boxes, i) - Abi.OH_Drawing_GetLeftFromTextBox(boxes, i));
            return total;
        }
        finally { Abi.OH_Drawing_TypographyDestroyTextBox(boxes); }
    }

    private static nint Shape(OhosTextCache owner, TextLayoutRequest request, uint color, nint foregroundBrush = 0, nint foregroundPen = 0)
    {
        nint paragraphStyle = 0, style = 0, handler = 0, value = 0, paragraph = 0;
        var families = OhosTextStyle.Families(request.Style, OhosTextStyle.Register, out bool usesAssets);
        try
        {
            paragraphStyle = Required(Abi.OH_Drawing_CreateTypographyStyle());
            style = Required(Abi.OH_Drawing_CreateTextStyle());
            if (foregroundPen != 0)
                Abi.OH_Drawing_SetTextStyleForegroundPen(style, foregroundPen);
            else if (foregroundBrush != 0)
                Abi.OH_Drawing_SetTextStyleForegroundBrush(style, foregroundBrush);
            else
                Abi.OH_Drawing_SetTextStyleColor(style, color);
            OhosTextStyle.Apply(style, request.Style, families);
            bool bounded = double.IsFinite(request.Constraint.Width) && request.Constraint.Width < 1000000;
            bool wrap = request.Wrapping == TextLayoutWrapping.Wrap;
            bool trim = request.Trimming != TextLayoutTrimming.None;
            int alignment = !bounded ? 0 : request.Alignment switch { TextLayoutAlignment.Center => 2, TextLayoutAlignment.End => 5, _ => 4 };
            Abi.OH_Drawing_SetTypographyTextAlign(paragraphStyle, alignment);
            Abi.OH_Drawing_SetTypographyTextDirection(paragraphStyle, request.Direction == TextLayoutDirection.RightToLeft ? 0 : 1);
            if (request.MaxLines.HasValue || (trim && !wrap))
                Abi.OH_Drawing_SetTypographyTextMaxLines(paragraphStyle, request.MaxLines ?? 1);
            if (trim)
            {
                fixed (byte* ellipsis = "…\0"u8)
                    Abi.OH_Drawing_SetTypographyTextEllipsis(paragraphStyle, (nint)ellipsis);
            }
            handler = Required(Abi.OH_Drawing_CreateTypographyHandler(paragraphStyle, Required(usesAssets ? OhosTextStyle.Collection : owner.Fonts)));
            Abi.OH_Drawing_TypographyHandlerPushTextStyle(handler, style);
            value = Marshal.StringToCoTaskMemUTF8(request.Text);
            Abi.OH_Drawing_TypographyHandlerAddText(handler, value);
            Abi.OH_Drawing_TypographyHandlerPopTextStyle(handler);
            paragraph = Required(Abi.OH_Drawing_CreateTypography(handler));
            double width = bounded && (wrap || trim) ? request.Constraint.Width : 1000000;
            Abi.OH_Drawing_TypographyLayout(paragraph, width);
            if (!wrap && !trim && bounded && (alignment != 4 || request.Direction == TextLayoutDirection.RightToLeft))
                Abi.OH_Drawing_TypographyLayout(paragraph, Math.Max(request.Constraint.Width, Math.Ceiling(Advance(Abi.OH_Drawing_TypographyGetLongestLine(paragraph)))));
            return paragraph;
        }
        catch
        {
            if (paragraph != 0) Abi.OH_Drawing_DestroyTypography(paragraph);
            throw;
        }
        finally
        {
            if (handler != 0) Abi.OH_Drawing_DestroyTypographyHandler(handler);
            if (style != 0) Abi.OH_Drawing_DestroyTextStyle(style);
            if (paragraphStyle != 0) Abi.OH_Drawing_DestroyTypographyStyle(paragraphStyle);
            Marshal.FreeCoTaskMem(value);
        }

        static nint Required(nint handle) => handle != 0 ? handle : throw new InvalidOperationException("OH_Drawing typography creation failed.");
    }

    internal void Validate(object owner, long generation)
    {
        ThrowIfDisposed();
        if (_owner != owner || _generation != generation || ((OhosTextCache)_owner).Generation != generation)
            throw new InvalidOperationException("Obsolete or foreign HarmonyOS text layout.");
    }

    protected override bool IsSurfaceCurrent => ((OhosTextCache)_owner).Generation == _generation;

    protected override void ValidateGeometryGeneration() => Validate(_owner, _generation);

    internal void Paint(nint canvas, Point origin, uint color, DrawingTextOptions options = default)
    {
        if (options.Rendering == TextRenderingMode.Alias)
        {
            nint brush = Abi.OH_Drawing_BrushCreate(), aliased = 0;
            if (brush == 0) throw new InvalidOperationException("Cannot create text brush.");
            try
            {
                Abi.OH_Drawing_BrushSetAntiAlias(brush, 0);
                Abi.OH_Drawing_BrushSetColor(brush, color);
                aliased = Shape((OhosTextCache)_owner, Request, color, foregroundBrush: brush);
                Abi.OH_Drawing_TypographyPaint(aliased, canvas, origin.X, origin.Y);
            }
            finally
            {
                if (aliased != 0) Abi.OH_Drawing_DestroyTypography(aliased);
                Abi.OH_Drawing_BrushDestroy(brush);
            }
            return;
        }
        if (_color != color)
        {
            if (OhosTextCache.SupportsRecolor)
                Abi.OH_Drawing_TypographyUpdateFontColor(_paragraph, color);
            else
            {
                var next = Shape((OhosTextCache)_owner, Request, color);
                Abi.OH_Drawing_DestroyTypography(_paragraph);
                _paragraph = next;
            }
            _color = color;
        }
        Abi.OH_Drawing_TypographyPaint(_paragraph, canvas, origin.X, origin.Y);
    }

    internal void PaintStroke(nint canvas, Point origin, uint color, DrawingStrokeStyle style, DrawingTextOptions options)
    {
        nint pen = Abi.OH_Drawing_PenCreate(), effect = 0, stroked = 0;
        if (pen == 0) throw new InvalidOperationException("Cannot create text stroke pen.");
        try
        {
            Abi.OH_Drawing_PenSetAntiAlias(pen, options.Rendering == TextRenderingMode.Alias ? (byte)0 : (byte)1);
            Abi.OH_Drawing_PenSetWidth(pen, (float)style.Width);
            Abi.OH_Drawing_PenSetColor(pen, color);
            Abi.OH_Drawing_PenSetCap(pen, style.Cap switch { DrawingLineCap.Square => 1, DrawingLineCap.Round => 2, _ => 0 });
            Abi.OH_Drawing_PenSetJoin(pen, style.Join switch { DrawingLineJoin.Round => 1, DrawingLineJoin.Bevel => 2, _ => 0 });
            Abi.OH_Drawing_PenSetMiterLimit(pen, (float)style.MiterLimit);
            int count = style.DashPattern.Count;
            if (count > 0)
            {
                Span<float> pattern = count <= 64 ? stackalloc float[count] : new float[count];
                for (int i = 0; i < count; i++) pattern[i] = (float)style.DashPattern[i];
                fixed (float* values = pattern)
                {
                    effect = Abi.OH_Drawing_CreateDashPathEffect((nint)values, count, (float)style.DashOffset);
                    if (effect == 0) throw new InvalidOperationException("Cannot create text stroke dash effect.");
                }
                Abi.OH_Drawing_PenSetPathEffect(pen, effect);
            }
            stroked = Shape((OhosTextCache)_owner, Request, color, foregroundPen: pen);
            Abi.OH_Drawing_TypographyPaint(stroked, canvas, origin.X, origin.Y);
        }
        finally
        {
            if (stroked != 0) Abi.OH_Drawing_DestroyTypography(stroked);
            if (effect != 0) Abi.OH_Drawing_PathEffectDestroy(effect);
            Abi.OH_Drawing_PenDestroy(pen);
        }
    }

    private int Boundary(int index)
    {
        if (index <= 0 || index >= Request.Text.Length) return Math.Clamp(index, 0, Request.Text.Length);
        _starts ??= StringInfo.ParseCombiningCharacters(Request.Text);
        int i = Array.BinarySearch(_starts, index);
        return i >= 0 ? index : _starts[~i - 1];
    }

    internal override TextHitTestResult HitTestText(object owner, long generation, Point point)
    {
        Validate(owner, generation);
        if (Metrics.Lines.Count == 0) return new(new(0), -1, false);
        int index = 0;
        while (index + 1 < Metrics.Lines.Count && point.Y >= Metrics.Lines[index + 1].Top) index++;
        var line = Metrics.Lines[index];
        nint hit = Abi.OH_Drawing_TypographyGetGlyphPositionAtCoordinate(_paragraph, point.X, point.Y);
        if (hit == 0) return new(new(line.TextStart), index, false);
        try
        {
            int offset = Boundary((int)Abi.OH_Drawing_GetPositionFromPositionAndAffinity(hit));
            var affinity = Abi.OH_Drawing_GetAffinityFromPositionAndAffinity(hit) == 0 ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream;
            return new(NearestCaret(Request.Text, line, new(offset, affinity), point.X, ClusterBox), index, point.X >= line.OuterLeft && point.X <= line.OuterLeft + line.WidthIncludingTrailingWhitespace &&
                point.Y >= line.Top && point.Y <= line.Top + line.Height);
        }
        finally { Abi.OH_Drawing_DestroyPositionAndAffinity(hit); }
    }

    /// <summary>The caret position closest to a point on a line. The system call reports a position near the point, but
    /// not on every release the closest one: it can name the character under the point, which makes the end of the
    /// text unreachable. The character boxes decide.</summary>
    internal static TextCaretPosition NearestCaret(string text, TextLineMetrics line, TextCaretPosition reported, double x,
        Func<int, int, (double Left, double Right, bool RightToLeft)?> box)
    {
        int first = line.TextStart, end = Math.Min(text.Length, first + line.TextLength);
        while (end > first && text[end - 1] is '\n' or '\r') end--;
        if (end <= first) return reported;
        int offset = Math.Clamp(reported.TextPosition, first, end);
        (int Start, int End, double Left, double Right, bool RightToLeft)? Cluster(int start)
        {
            if (start < first || start >= end) return null;
            int next = start + StringInfo.GetNextTextElementLength(text, start);
            return box(start, next) is { } found ? (start, next, found.Left, found.Right, found.RightToLeft) : null;
        }
        int Previous(int position)
        {
            int start = first;
            for (int next = first; next < position; next += StringInfo.GetNextTextElementLength(text, next)) start = next;
            return start;
        }
        foreach (int start in (ReadOnlySpan<int>)[offset, offset > first ? Previous(offset) : -1])
            if (Cluster(start) is { } cluster && x >= cluster.Left && x <= cluster.Right)
                return x < (cluster.Left + cluster.Right) / 2 != cluster.RightToLeft
                    ? new(cluster.Start, TextCaretAffinity.Downstream) : new(cluster.End, TextCaretAffinity.Upstream);
        // Beside the text. The first or last character counts when it is the one at that edge.
        bool right = x >= line.OuterLeft + line.WidthIncludingTrailingWhitespace;
        if (!right && x > line.OuterLeft) return reported;
        double edge = right ? line.OuterLeft + line.WidthIncludingTrailingWhitespace : line.OuterLeft;
        if (Cluster(Previous(end)) is { } last && Math.Abs((right ? last.Right : last.Left) - edge) <= 1 && right != last.RightToLeft)
            return new(last.End, TextCaretAffinity.Upstream);
        if (Cluster(first) is { } start0 && Math.Abs((right ? start0.Right : start0.Left) - edge) <= 1 && right == start0.RightToLeft)
            return new(start0.Start, TextCaretAffinity.Downstream);
        return reported;
    }

    private (double Left, double Right, bool RightToLeft)? ClusterBox(int start, int end)
    {
        nint boxes = Abi.OH_Drawing_TypographyGetRectsForRange(_paragraph, start, end, 0, 0);
        if (boxes == 0) return null;
        try
        {
            return Abi.OH_Drawing_GetSizeOfTextBox(boxes) == 0 ? null : (Abi.OH_Drawing_GetLeftFromTextBox(boxes, 0),
                Abi.OH_Drawing_GetRightFromTextBox(boxes, 0), Abi.OH_Drawing_GetTextDirectionFromTextBox(boxes, 0) == 0);
        }
        finally { Abi.OH_Drawing_TypographyDestroyTextBox(boxes); }
    }

    internal override Rect GetCaretBounds(object owner, long generation, TextCaretPosition position)
    {
        Validate(owner, generation);
        int offset = Boundary(position.TextPosition);
        bool after = offset > 0 && (offset == Request.Text.Length || position.Affinity == TextCaretAffinity.Upstream);
        int start = after ? Boundary(offset - 1) : offset;
        if (start < Request.Text.Length)
        {
            int end = start + StringInfo.GetNextTextElementLength(Request.Text, start);
            nint boxes = Abi.OH_Drawing_TypographyGetRectsForRange(_paragraph, start, end, 0, 0);
            if (boxes != 0)
            {
                try
                {
                    if (Abi.OH_Drawing_GetSizeOfTextBox(boxes) > 0)
                    {
                        bool right = after != (Abi.OH_Drawing_GetTextDirectionFromTextBox(boxes, 0) == 0);
                        double x = right ? Abi.OH_Drawing_GetRightFromTextBox(boxes, 0) : Abi.OH_Drawing_GetLeftFromTextBox(boxes, 0);
                        double y = Abi.OH_Drawing_GetTopFromTextBox(boxes, 0);
                        return new Rect(x, y, 1, Abi.OH_Drawing_GetBottomFromTextBox(boxes, 0) - y);
                    }
                }
                finally { Abi.OH_Drawing_TypographyDestroyTextBox(boxes); }
            }
        }
        foreach (var line in Metrics.Lines)
            if (offset <= line.TextStart + line.TextLength)
                return new Rect(line.OuterLeft + (offset > line.TextStart ? line.WidthIncludingTrailingWhitespace : 0), line.Top, 1, line.Height);
        return new Rect(0, 0, 1, Request.Style.FontSize);
    }

    internal override IReadOnlyList<Rect> GetTextRangeBounds(object owner, long generation, int start, int length)
    {
        Validate(owner, generation);
        if (start < 0 || length < 0 || start > Request.Text.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
        if (length == 0) return [];
        nint boxes = Abi.OH_Drawing_TypographyGetRectsForRange(_paragraph, start, start + length, 0, 0);
        if (boxes == 0) return [];
        try
        {
            var rects = new Rect[checked((int)Abi.OH_Drawing_GetSizeOfTextBox(boxes))];
            for (int i = 0; i < rects.Length; i++)
            {
                double left = Abi.OH_Drawing_GetLeftFromTextBox(boxes, i), top = Abi.OH_Drawing_GetTopFromTextBox(boxes, i);
                rects[i] = new Rect(left, top, Abi.OH_Drawing_GetRightFromTextBox(boxes, i) - left,
                    Abi.OH_Drawing_GetBottomFromTextBox(boxes, i) - top);
            }
            return rects;
        }
        finally { Abi.OH_Drawing_TypographyDestroyTextBox(boxes); }
    }

    protected override void DisposeCore()
    {
        Abi.OH_Drawing_DestroyTypography(_paragraph);
        _paragraph = 0;
    }
}
