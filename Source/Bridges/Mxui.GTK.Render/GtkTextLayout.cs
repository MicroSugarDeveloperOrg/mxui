using MicroSugar.Mxui.Typography;
using System.Globalization;
using System.Text;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

internal sealed class GtkTextLayout : SurfaceTextLayout
{
    private static readonly double Scale = Native.PangoLayout.Scale;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly bool[] _resolvedRightToLeft;
    private Native.PangoLayout? _layout;
    private bool? _hasColorGlyphs;
    private GtkCairoTextContext? _drawingContext;
    private MicroSugar.Mxui.Media.DrawingTextOptions _textOptions; // standard TextOptions last applied to the Pango context

    private GtkTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics, Native.PangoLayout layout,
        bool[] resolvedRightToLeft, object owner, long generation) : base(request, metrics, owner, generation)
    {
        _layout = layout;
        _resolvedRightToLeft = resolvedRightToLeft;
    }

    internal static GtkTextLayout Create(Cairo.Context cairo, TextLayoutRequest request,
        object owner, long generation)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gtk.Software.TextLayout", nameof(GtkTextLayout));
        var layout = Native.PangoLayout.FromCairo(cairo.Handle);
        try
        {
            Configure(layout, request);
            var naturalLineCount = request.Text.Length == 0 ? 0 : layout.LineCount;
            layout.GetPixelSize(out var naturalWidth, out var naturalHeight);
            var lineHeight = GetNaturalLineHeight(layout, request.Style.FontSize);
            ApplyLineLimit(layout, request, lineHeight);
            layout.Update(cairo.Handle);
            var metrics = CreateMetrics(cairo, layout, request, naturalLineCount, naturalWidth, naturalHeight,
                lineHeight, out var resolvedRightToLeft);
            return new GtkTextLayout(request, metrics, layout, resolvedRightToLeft, owner, generation);
        }
        catch
        {
            layout.Dispose();
            throw;
        }
    }

    internal void Draw(Cairo.Context cairo, object owner, long generation, Point origin, Color color, DrawingStrokeStyle? stroke = null, MicroSugar.Mxui.Media.DrawingTextOptions options = default)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gtk.Software.TextDraw", nameof(GtkTextLayout));
        CheckThread();
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
        if (_layout is null || Metrics.LineCount == 0 || Metrics.Size.Width <= 0 || Metrics.Size.Height <= 0) return;

        cairo.Save();
        try
        {
            cairo.NewPath();
            var pad=stroke is null?0:DrawingTextStroke.Padding(stroke);
            cairo.Rectangle(origin.X-pad, origin.Y-pad, Metrics.Size.Width+pad*2, Metrics.Size.Height+pad*2);
            cairo.Clip();
            cairo.SetSourceRGBA(color.R / 255d, color.G / 255d, color.B / 255d, color.A / 255d);
            using (RenderPerformanceDiagnostics.Begin("Gtk.Software.TextUpdate", nameof(GtkTextLayout)))
            {
                var state = _drawingContext ??= new GtkCairoTextContext();
                if (options != _textOptions) { GtkPangoDrawing.ApplyTextOptions(_layout.Handle, options); _textOptions = options; state.Invalidate(); }
                if (state.NeedsUpdate(cairo.Handle))
                    try { _layout.Update(cairo.Handle); }
                    catch { state.Invalidate(); throw; }
            }
            using var glyphTiming = RenderPerformanceDiagnostics.Begin("Gtk.Software.TextGlyphs", nameof(GtkTextLayout));
            if(stroke is not null){cairo.LineWidth=stroke.Width;cairo.MiterLimit=stroke.MiterLimit;cairo.SetDash(stroke.CopyDashPattern(),stroke.DashOffset);
                cairo.LineJoin=stroke.Join==DrawingLineJoin.Round?Cairo.LineJoin.Round:stroke.Join==DrawingLineJoin.Bevel?Cairo.LineJoin.Bevel:Cairo.LineJoin.Miter;
                cairo.LineCap=stroke.Cap==DrawingLineCap.Round?Cairo.LineCap.Round:stroke.Cap==DrawingLineCap.Square?Cairo.LineCap.Square:Cairo.LineCap.Butt;}
            for (var index = 0; index < Metrics.LineCount; index++)
            {
                var metric = Metrics.Lines[index];
                cairo.MoveTo(origin.X + metric.OuterLeft, origin.Y + metric.Baseline);
                GtkPangoDrawing.DrawLine(cairo.Handle, _layout.Handle, index,stroke is not null);
            }
            if(stroke is not null)cairo.Stroke();
            GC.KeepAlive(_layout);
        }
        finally { cairo.Restore(); }
    }

    internal Rect GetCaretBounds(object owner, long generation, int textPosition)
        => GetCaretBounds(owner, generation, new TextCaretPosition(textPosition));
    internal override Rect GetCaretBounds(object owner, long generation, TextCaretPosition position)
    {
        ValidateContext(owner, generation);
        return Geometry.Caret(position);
    }
    internal int HitTestTextPosition(object owner, long generation, MicroSugar.Mxui.Point point)
        => HitTestText(owner, generation, point).Position.TextPosition;
    internal override TextHitTestResult HitTestText(object owner, long generation, MicroSugar.Mxui.Point point)
    {
        ValidateContext(owner, generation);
        return Geometry.Hit(point);
    }
    internal override IReadOnlyList<Rect> GetTextRangeBounds(object owner, long generation, int start, int length)
    {
        ValidateContext(owner, generation);
        return Geometry.Range(start, length);
    }
    private TextGeometry? _geometry;
    private TextGeometry Geometry => _geometry ??= new TextGeometry(Request, Metrics, ReadGeometry,
        index => Metrics.Lines[index].OuterLeft + (_resolvedRightToLeft[index] ? Metrics.Lines[index].WidthIncludingTrailingWhitespace : 0),
        Request.LineHeight ?? Request.Style.FontSize);
    private IReadOnlyList<TextGeometryCell> ReadGeometry(int index)
    {
        var metric = Metrics.Lines[index];
        var line = _layout!.GetLineReadonly(index);
        var cells = new List<TextGeometryCell>();
        var starts = StringInfo.ParseCombiningCharacters(Request.Text);
        foreach (var position in starts.Where(value => value >= metric.TextStart && value < metric.TextStart + metric.TextLength))
        {
            var n = Array.BinarySearch(starts, position);
            var end = Math.Min(metric.TextStart + metric.TextLength, n + 1 < starts.Length ? starts[n + 1] : Request.Text.Length);
            var leading = line.IndexToX(Utf8Index(Request.Text, position), false);
            // The last scalar in the text element supplies its shaped trailing edge.
            var last = end - 1;
            if (last > position && char.IsLowSurrogate(Request.Text[last])) last--;
            var trailing = line.IndexToX(Utf8Index(Request.Text, last), true);
            cells.Add(new TextGeometryCell(position, end, metric.OuterLeft + leading / Scale, metric.OuterLeft + trailing / Scale));
        }
        return cells;
    }

    private static int Utf8Index(string text, int utf16Index)
        => Encoding.UTF8.GetByteCount(text.Substring(0, utf16Index));

    internal void ValidateContext(object owner, long generation)
    {
        CheckThread();
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
    }

    internal bool HasColorGlyphs()
    {
        CheckThread();
        ThrowIfDisposed();
        return _hasColorGlyphs ??= GtkPangoDrawing.HasColorGlyphs(_layout!.Handle, Metrics.LineCount);
    }

    protected override void DisposeCore()
    {
        CheckThread();
        var layout = _layout;
        _layout = null;
        try { _drawingContext?.Dispose(); }
        finally { layout?.Dispose(); }
    }

    internal IReadOnlyList<bool> ResolvedRightToLeft => _resolvedRightToLeft;

    private static void Configure(Native.PangoLayout layout, TextLayoutRequest request)
    {
        layout.SetFont(GtkFonts.FamilyList(request.Style) ?? "Sans", request.Style.FontSize,
            request.Style.Weight.ToOpenTypeWeight(), request.Style.Style == FontStyle.Italic, (int)request.Style.Stretch - 1);
        layout.SetText(request.Text);
        GtkPangoDrawing.ApplyTypography(layout.Handle, request.Style, request.Text, request.Language);
        layout.Configure(request.Wrapping == TextLayoutWrapping.Wrap, ResolveAlignment(request.Alignment, request.Direction),
            request.Direction == TextLayoutDirection.Auto ? null : request.Direction == TextLayoutDirection.RightToLeft,
            request.Language);
        layout.Width = double.IsPositiveInfinity(request.Constraint.Width) ||
            request.Wrapping == TextLayoutWrapping.NoWrap && request.Trimming == TextLayoutTrimming.None
            ? -1 : ToUnits(request.Constraint.Width);
    }

    private static void ApplyLineLimit(Native.PangoLayout layout, TextLayoutRequest request, double lineHeight)
    {
        if (request.Trimming == TextLayoutTrimming.None) return;
        layout.EllipsizeEnd();
        var capacity = request.MaxLines ?? int.MaxValue;
        if (!double.IsPositiveInfinity(request.Constraint.Height))
        {
            var byHeight = request.Constraint.Height <= 0 ? 0
                : (int)Math.Min(int.MaxValue, Math.Ceiling(request.Constraint.Height / Math.Max(lineHeight, 0.001)));
            capacity = Math.Min(capacity, byHeight);
        }
        if (capacity != int.MaxValue)
            layout.Height = capacity <= 0 ? 0 : -capacity;
    }

    private static TextLayoutMetrics CreateMetrics(Cairo.Context cairo, Native.PangoLayout layout, TextLayoutRequest request,
        int naturalLineCount, int naturalWidth, int naturalHeight, double naturalLineHeight,
        out bool[] resolvedRightToLeft)
    {
        if (request.Text.Length == 0)
        {
            resolvedRightToLeft = Array.Empty<bool>();
            return new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>());
        }

        var capacity = request.MaxLines ?? int.MaxValue;
        var effectiveLineHeight = request.LineHeight ?? naturalLineHeight;
        if (!double.IsPositiveInfinity(request.Constraint.Height))
            capacity = Math.Min(capacity, request.Constraint.Height <= 0 ? 0
                : (int)Math.Min(int.MaxValue, Math.Ceiling(request.Constraint.Height / Math.Max(effectiveLineHeight, 0.001))));

        var lines = new List<TextLineMetrics>();
        var directions = new List<bool>();
        using (var iter = layout.Iter)
        {
            do
            {
                if (lines.Count >= capacity) break;
                var line = iter.LineReadonly;
                var logical = iter.LogicalExtents();
                var start = Utf16Index(request.Text, line.StartIndex);
                var end = Utf16Index(request.Text, line.StartIndex + line.Length);
                var (top, lineBoxHeight, baseline) = GtkPangoDrawing.GetLineBox(lines.Count,
                    logical.Y / Scale, Math.Max(0, logical.Height / Scale), iter.Baseline / Scale, request.LineHeight);
                var left = logical.X / Scale;
                var rightToLeft = line.RightToLeft;
                var trimmed = layout.IsEllipsized && lines.Count == layout.LineCount - 1;
                var widthWithSpaces = Math.Max(0, logical.Width / Scale);
                var spaces = trimmed ? 0 : TextLineEnd.Whitespace(request.Text, start, end - start);
                var advance = 0d;
                for (var i = end - spaces; i < end; i++)
                {
                    var offset = Utf8Index(request.Text, i);
                    var before = line.IndexToX(offset, false);
                    var after = line.IndexToX(offset, true);
                    advance += Math.Abs(after - before) / Scale;
                    // Pango suppresses the final advance at a soft break.
                    if (i == end - 1 && before == after && end < request.Text.Length &&
                        TextLineEnd.Newline(request.Text, end) == 0 && char.IsWhiteSpace(request.Text[i]))
                    {
                        using var probe = Native.PangoLayout.FromCairo(cairo.Handle);
                        Configure(probe, request);
                        probe.Width = -1;
                        probe.SetText(request.Text[i].ToString());
                        probe.GetPixelSize(out var missing, out _);
                        advance += missing;
                        widthWithSpaces += missing;
                    }
                }
                if (!double.IsPositiveInfinity(request.Constraint.Width) &&
                    (spaces != 0 || request.Wrapping == TextLayoutWrapping.NoWrap && request.Trimming == TextLayoutTrimming.None))
                {
                    var spare = request.Constraint.Width - (widthWithSpaces - advance);
                    left = request.Alignment switch
                    {
                        TextLayoutAlignment.Center => spare / 2,
                        TextLayoutAlignment.Start when rightToLeft => spare,
                        TextLayoutAlignment.End when !rightToLeft => spare,
                        _ => 0
                    };
                    if (rightToLeft) left -= advance;
                }
                lines.Add(new TextLineMetrics(start, end - start, left, top, widthWithSpaces, lineBoxHeight, baseline, trimmed)
                    .WithLineEnd(request.Text, rightToLeft, advance));
                directions.Add(rightToLeft);
            } while (iter.NextLine());
        }

        var width = double.IsPositiveInfinity(request.Constraint.Width)
            ? (lines.Count == 0 ? 0 : lines.Max(line => line.OuterLeft + line.WidthIncludingTrailingWhitespace)) : request.Constraint.Width;
        var contentHeight = lines.Count == 0 ? 0 : lines.Max(line => line.Top + line.Height);
        var height = double.IsPositiveInfinity(request.Constraint.Height)
            ? contentHeight : Math.Min(request.Constraint.Height, contentHeight);
        var overflow = layout.IsEllipsized || naturalLineCount > lines.Count ||
            (!double.IsPositiveInfinity(request.Constraint.Width) && naturalWidth > request.Constraint.Width) ||
            (!double.IsPositiveInfinity(request.Constraint.Height) &&
                (request.LineHeight is { } exact ? naturalLineCount * exact : naturalHeight) > request.Constraint.Height) ||
            // Pango aligns in fixed-point units; a fractional constraint can leave
            // a line beyond the requested box even when its pixel size fits.
            lines.Any(line => line.OuterLeft < 0 || line.OuterLeft + line.WidthIncludingTrailingWhitespace > width || line.Top + line.Height > height);
        resolvedRightToLeft = directions.ToArray();
        return new TextLayoutMetrics(new Size(Math.Max(0, width), Math.Max(0, height)), lines, overflow);
    }

    private static Native.PangoLayout.Alignment ResolveAlignment(TextLayoutAlignment alignment,
        TextLayoutDirection direction)
    {
        if (alignment == TextLayoutAlignment.Center) return Native.PangoLayout.Alignment.Center;
        // AutoDir reverses Pango's physical alignment for each RTL paragraph. When the
        // direction is explicit that automatic reversal is disabled, so map Start/End here.
        var rtl = direction == TextLayoutDirection.RightToLeft;
        return alignment switch
        {
            TextLayoutAlignment.Start when rtl => Native.PangoLayout.Alignment.Right,
            TextLayoutAlignment.End when !rtl => Native.PangoLayout.Alignment.Right,
            _ => Native.PangoLayout.Alignment.Left
        };
    }

    private static double GetNaturalLineHeight(Native.PangoLayout layout, double fallback)
    {
        return Math.Max(fallback, layout.FirstLineHeight() / Scale);
    }

    private static int Utf16Index(string text, int utf8Offset)
    {
        if (utf8Offset <= 0) return 0;
        var bytes = 0;
        for (var index = 0; index < text.Length;)
        {
            var count = index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;
            var next = bytes + Encoding.UTF8.GetByteCount(text.Substring(index, count));
            if (next > utf8Offset) return index;
            bytes = next;
            index += count;
            if (bytes == utf8Offset) return index;
        }
        return text.Length;
    }

    private static int ToUnits(double value)
    {
        var scaled = Math.Round(value * Scale);
        if (scaled < int.MinValue || scaled > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        return (int)scaled;
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Text layouts must be accessed on the GTK UI thread.");
    }
}
