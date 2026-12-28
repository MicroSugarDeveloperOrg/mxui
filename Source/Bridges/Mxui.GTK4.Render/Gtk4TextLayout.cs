using MicroSugar.Mxui.Typography;
using System.Text;
using System.Globalization;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

internal sealed class Gtk4TextLayout : SurfaceTextLayout
{
    private static readonly double Scale = Pango.Constants.SCALE;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly bool[] _resolvedRightToLeft;
    private Pango.Layout? _layout;
    private bool? _hasColorGlyphs;
    private GtkCairoTextContext? _drawingContext;
    private MicroSugar.Mxui.Media.DrawingTextOptions _textOptions; // standard TextOptions last applied to the Pango context

    private Gtk4TextLayout(TextLayoutRequest request, TextLayoutMetrics metrics, Pango.Layout layout,
        bool[] resolvedRightToLeft, object owner, long generation) : base(request, metrics, owner, generation)
    {
        _layout = layout;
        _resolvedRightToLeft = resolvedRightToLeft;
    }

    internal static Gtk4TextLayout Create(Cairo.Context cairo, TextLayoutRequest request,
        object owner, long generation)
    {
        PangoCairo.Module.Initialize();
        var layout = PangoCairo.Functions.CreateLayout(cairo);
        try
        {
            Configure(layout, request);
            var naturalLineCount = request.Text.Length == 0 ? 0 : layout.GetLineCount();
            layout.GetPixelSize(out var naturalWidth, out var naturalHeight);
            var lineHeight = GetNaturalLineHeight(layout, request.Style.FontSize);
            ApplyLineLimit(layout, request, lineHeight);
            PangoCairo.Functions.UpdateLayout(cairo, layout);
            var metrics = CreateMetrics(cairo, layout, request, naturalLineCount, naturalWidth, naturalHeight,
                lineHeight, out var resolvedRightToLeft);
            return new Gtk4TextLayout(request, metrics, layout, resolvedRightToLeft, owner, generation);
        }
        catch
        {
            layout.Dispose();
            throw;
        }
    }

    internal void Draw(Cairo.Context cairo, object owner, long generation, Point origin, Color color, DrawingStrokeStyle? stroke = null, MicroSugar.Mxui.Media.DrawingTextOptions options = default)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gtk4.Software.TextDraw", nameof(Gtk4TextLayout));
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
            cairo.SetSourceRgba(color.R / 255d, color.G / 255d, color.B / 255d, color.A / 255d);
            using (RenderPerformanceDiagnostics.Begin("Gtk4.Software.TextUpdate", nameof(Gtk4TextLayout)))
            {
                var state = _drawingContext ??= new GtkCairoTextContext();
                if (options != _textOptions) { GtkPangoDrawing.ApplyTextOptions(_layout.Handle.DangerousGetHandle(), options); _textOptions = options; state.Invalidate(); }
                if (state.NeedsUpdate(cairo.Handle.DangerousGetHandle()))
                    try { PangoCairo.Functions.UpdateLayout(cairo, _layout); }
                    catch { state.Invalidate(); throw; }
            }
            using var glyphTiming = RenderPerformanceDiagnostics.Begin("Gtk4.Software.TextGlyphs", nameof(Gtk4TextLayout));
            if(stroke is not null){cairo.LineWidth=stroke.Width;cairo.MiterLimit=stroke.MiterLimit;cairo.SetDash(stroke.CopyDashPattern(),stroke.DashOffset);
                cairo.LineJoin=stroke.Join==DrawingLineJoin.Round?Cairo.LineJoin.Round:stroke.Join==DrawingLineJoin.Bevel?Cairo.LineJoin.Bevel:Cairo.LineJoin.Miter;
                cairo.LineCap=stroke.Cap==DrawingLineCap.Round?Cairo.LineCap.Round:stroke.Cap==DrawingLineCap.Square?Cairo.LineCap.Square:Cairo.LineCap.Butt;}
            for (var index = 0; index < Metrics.LineCount; index++)
            {
                var metric = Metrics.Lines[index];
                cairo.MoveTo(origin.X + metric.OuterLeft, origin.Y + metric.Baseline);
                GtkPangoDrawing.DrawLine(cairo.Handle.DangerousGetHandle(), _layout.Handle.DangerousGetHandle(), index,stroke is not null);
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
        using var line = _layout!.GetLineReadonly(index) ?? throw new InvalidOperationException("Pango line is unavailable.");
        var cells = new List<TextGeometryCell>();
        var starts = StringInfo.ParseCombiningCharacters(Request.Text);
        foreach (var position in starts.Where(value => value >= metric.TextStart && value < metric.TextStart + metric.TextLength))
        {
            var n = Array.BinarySearch(starts, position);
            var end = Math.Min(metric.TextStart + metric.TextLength, n + 1 < starts.Length ? starts[n + 1] : Request.Text.Length);
            line.IndexToX(Utf8Index(Request.Text, position), false, out var leading);
            // The last scalar in the text element supplies its shaped trailing edge.
            var last = end - 1;
            if (last > position && char.IsLowSurrogate(Request.Text[last])) last--;
            line.IndexToX(Utf8Index(Request.Text, last), true, out var trailing);
            cells.Add(new TextGeometryCell(position, end, metric.OuterLeft + leading / Scale, metric.OuterLeft + trailing / Scale));
        }
        return cells;
    }

    private static int Utf8Index(string text, int utf16Index)
        => Encoding.UTF8.GetByteCount(text.AsSpan(0, utf16Index));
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
        return _hasColorGlyphs ??= GtkPangoDrawing.HasColorGlyphs(_layout!.Handle.DangerousGetHandle(), Metrics.LineCount);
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

    private static void Configure(Pango.Layout layout, TextLayoutRequest request)
    {
        using var font = Pango.FontDescription.New();
        font.SetFamily(GtkFonts.FamilyList(request.Style) ?? "Sans");
        font.SetWeight((Pango.Weight)request.Style.Weight.ToOpenTypeWeight());
        font.SetStyle(request.Style.Style == FontStyle.Italic ? Pango.Style.Italic : Pango.Style.Normal);
        font.SetStretch((Pango.Stretch)((int)request.Style.Stretch - 1));
        font.SetAbsoluteSize(request.Style.FontSize * Scale);
        layout.SetFontDescription(font);
        layout.SetText(request.Text, -1);
        GtkPangoDrawing.ApplyTypography(layout.Handle.DangerousGetHandle(), request.Style, request.Text, request.Language);
        layout.SetWrap(request.Wrapping == TextLayoutWrapping.Wrap ? Pango.WrapMode.WordChar : Pango.WrapMode.Char);
        layout.SetAlignment(ResolveAlignment(request.Alignment, request.Direction));
        layout.SetAutoDir(request.Direction == TextLayoutDirection.Auto);
        var context = layout.GetContext();
        if (request.Direction != TextLayoutDirection.Auto)
            context.SetBaseDir(request.Direction == TextLayoutDirection.RightToLeft
                ? Pango.Direction.Rtl : Pango.Direction.Ltr);
        if (request.Language is not null)
            context.SetLanguage(Pango.Language.FromString(request.Language));
        layout.ContextChanged();
        layout.SetWidth(double.IsPositiveInfinity(request.Constraint.Width) ||
            request.Wrapping == TextLayoutWrapping.NoWrap && request.Trimming == TextLayoutTrimming.None
            ? -1 : ToUnits(request.Constraint.Width));
    }

    private static void ApplyLineLimit(Pango.Layout layout, TextLayoutRequest request, double lineHeight)
    {
        layout.SetEllipsize(request.Trimming == TextLayoutTrimming.None
            ? Pango.EllipsizeMode.None : Pango.EllipsizeMode.End);
        if (request.Trimming == TextLayoutTrimming.None) return;
        var capacity = request.MaxLines ?? int.MaxValue;
        if (!double.IsPositiveInfinity(request.Constraint.Height))
        {
            var byHeight = request.Constraint.Height <= 0 ? 0
                : (int)Math.Min(int.MaxValue, Math.Ceiling(request.Constraint.Height / Math.Max(lineHeight, 0.001)));
            capacity = Math.Min(capacity, byHeight);
        }
        if (capacity != int.MaxValue)
            layout.SetHeight(capacity <= 0 ? 0 : -capacity);
    }

    private static TextLayoutMetrics CreateMetrics(Cairo.Context cairo, Pango.Layout layout, TextLayoutRequest request,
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
        using (var iter = layout.GetIter())
        {
            do
            {
                if (lines.Count >= capacity) break;
                using var line = iter.GetLineReadonly()
                    ?? throw new InvalidOperationException("Pango returned no line for an active layout iterator.");
                iter.GetLineExtents(out var ink, out var logical);
                try
                {
                    var startByte = line.GetStartIndex();
                    var start = Utf16Index(request.Text, startByte);
                    var end = Utf16Index(request.Text, startByte + line.GetLength());
                    var (top, lineBoxHeight, baseline) = GtkPangoDrawing.GetLineBox(lines.Count,
                        logical.Y / Scale, Math.Max(0, logical.Height / Scale), iter.GetBaseline() / Scale, request.LineHeight);
                    var left = logical.X / Scale;
                    var rightToLeft = line.GetResolvedDirection() == Pango.Direction.Rtl;
                    var trimmed = layout.IsEllipsized() && lines.Count == layout.GetLineCount() - 1;
                    var widthWithSpaces = Math.Max(0, logical.Width / Scale);
                    var spaces = trimmed ? 0 : TextLineEnd.Whitespace(request.Text, start, end - start);
                    var advance = 0d;
                    for (var i = end - spaces; i < end; i++)
                    {
                        var offset = Utf8Index(request.Text, i);
                        line.IndexToX(offset, false, out var before);
                        line.IndexToX(offset, true, out var after);
                        advance += Math.Abs(after - before) / Scale;
                        // Pango suppresses the final advance at a soft break.
                        if (i == end - 1 && before == after && end < request.Text.Length &&
                            TextLineEnd.Newline(request.Text, end) == 0 && char.IsWhiteSpace(request.Text[i]))
                        {
                            using var probe = PangoCairo.Functions.CreateLayout(cairo);
                            Configure(probe, request);
                            probe.SetWidth(-1);
                            probe.SetText(request.Text[i].ToString(), -1);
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
                }
                finally
                {
                    ink.Handle.Dispose();
                    logical.Handle.Dispose();
                }
            } while (iter.NextLine());
        }

        var width = double.IsPositiveInfinity(request.Constraint.Width)
            ? (lines.Count == 0 ? 0 : lines.Max(line => line.OuterLeft + line.WidthIncludingTrailingWhitespace)) : request.Constraint.Width;
        var contentHeight = lines.Count == 0 ? 0 : lines.Max(line => line.Top + line.Height);
        var height = double.IsPositiveInfinity(request.Constraint.Height)
            ? contentHeight : Math.Min(request.Constraint.Height, contentHeight);
        var overflow = layout.IsEllipsized() || naturalLineCount > lines.Count ||
            (!double.IsPositiveInfinity(request.Constraint.Width) && naturalWidth > request.Constraint.Width) ||
            (!double.IsPositiveInfinity(request.Constraint.Height) &&
                (request.LineHeight is { } exact ? naturalLineCount * exact : naturalHeight) > request.Constraint.Height) ||
            // Pango aligns in fixed-point units; a fractional constraint can leave
            // a line beyond the requested box even when its pixel size fits.
            lines.Any(line => line.OuterLeft < 0 || line.OuterLeft + line.WidthIncludingTrailingWhitespace > width || line.Top + line.Height > height);
        resolvedRightToLeft = directions.ToArray();
        return new TextLayoutMetrics(new Size(Math.Max(0, width), Math.Max(0, height)), lines, overflow);
    }

    private static Pango.Alignment ResolveAlignment(TextLayoutAlignment alignment,
        TextLayoutDirection direction)
    {
        if (alignment == TextLayoutAlignment.Center) return Pango.Alignment.Center;
        var rtl = direction == TextLayoutDirection.RightToLeft;
        return alignment switch
        {
            TextLayoutAlignment.Start when rtl => Pango.Alignment.Right,
            TextLayoutAlignment.End when !rtl => Pango.Alignment.Right,
            _ => Pango.Alignment.Left
        };
    }

    private static double GetNaturalLineHeight(Pango.Layout layout, double fallback)
    {
        if (layout.GetLineCount() == 0) return fallback;
        using var iter = layout.GetIter();
        iter.GetLineExtents(out var ink, out var logical);
        try { return Math.Max(fallback, logical.Height / Scale); }
        finally
        {
            ink.Handle.Dispose();
            logical.Handle.Dispose();
        }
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
            throw new InvalidOperationException("Text layouts must be accessed on the GTK4 UI thread.");
    }
}
