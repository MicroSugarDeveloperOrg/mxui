using MicroSugar.Mxui.Typography;
using System.Globalization;
using global::Android.Graphics;
using global::Android.OS;
using global::Android.Text;
using global::Java.Util;
using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;
using DrawingTextLayoutDirection = MicroSugar.Mxui.Rendering.TextLayoutDirection;

namespace MicroSugar.Mxui.Android.Rendering;

internal readonly record struct AndroidTextLine(
    string Text, int TextStart, int TextLength, float Left, float Top, float Width,
    float Height, float Baseline, bool IsTrimmed, bool RightToLeft,
    bool UsesDirectionalEllipsis);

internal sealed class AndroidTextLayout : SurfaceTextLayout
{
    private readonly TextPaint _paint;
    private MicroSugar.Mxui.Media.DrawingTextOptions _drawOptions;
    private readonly StaticLayout? _layout;
    private readonly StaticLayout[]? _paragraphLayouts;
    private readonly float _layoutOffsetX, _layoutOffsetY;
    private AndroidTextLine[] _lines;
    private DrawingColor? _drawColor;

    private AndroidTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics, TextPaint paint,
        StaticLayout? layout, AndroidTextLine[] lines, object owner, long generation,
        float layoutOffsetX = 0, float layoutOffsetY = 0, StaticLayout[]? paragraphLayouts = null)
        : base(request, metrics, owner, generation)
    {
        _paint = paint;
        _layout = layout;
        _paragraphLayouts = paragraphLayouts;
        _layoutOffsetX = layoutOffsetX;
        _layoutOffsetY = layoutOffsetY;
        _lines = lines;
    }

    // Letter spacing is in ems on Android; width uses the variable-font wdth axis where present.
    private static void ApplyTypography(TextPaint paint, FontDescriptor style)
    {
        if (style.LetterSpacing != 0) paint.LetterSpacing = ToFloat(style.LetterSpacing / style.FontSize);
        if (style.Features.Count > 0) paint.FontFeatureSettings = style.Features.ToCss();
        if (style.Stretch != FontStretch.Normal && OperatingSystem.IsAndroidVersionAtLeast(26))
            paint.SetFontVariationSettings("'wdth' " + WidthPercent(style.Stretch).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    internal static double WidthPercent(FontStretch stretch) => stretch switch
    {
        FontStretch.UltraCondensed => 50, FontStretch.ExtraCondensed => 62.5, FontStretch.Condensed => 75,
        FontStretch.SemiCondensed => 87.5, FontStretch.SemiExpanded => 112.5, FontStretch.Expanded => 125,
        FontStretch.ExtraExpanded => 150, FontStretch.UltraExpanded => 200, _ => 100
    };

    internal static AndroidTextLayout Create(TextLayoutRequest request, object owner, long generation)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Text.Create", nameof(AndroidTextLayout));
        CheckThread();
        var paint = new TextPaint(PaintFlags.AntiAlias) { TextSize = ToFloat(request.Style.FontSize) };
        try
        {
            paint.SetTypeface(AndroidFonts.Create(request.Style));
            ApplyTypography(paint, request.Style);
            if (request.Language is not null)
            {
                using var locale = Locale.ForLanguageTag(request.Language);
                paint.TextLocale = locale;
            }

            if (request.Wrapping == TextLayoutWrapping.NoWrap &&
                request.Trimming == TextLayoutTrimming.None && request.Text.Length != 0 &&
                request.Constraint.Height > 0 &&
                request.Text.IndexOfAny(new[] { '\r', '\n' }) < 0)
            {
                var singleLineLayout = BuildSingleLineLayout(paint, request);
                try
                {
                    var lines = BuildSingleLineMetrics(singleLineLayout, request, out var metrics,
                        out var offsetX, out var offsetY);
                    return new AndroidTextLayout(request, metrics, paint, singleLineLayout, lines,
                        owner, generation, offsetX, offsetY);
                }
                catch { singleLineLayout.Dispose(); throw; }
            }
            if (request.Wrapping == TextLayoutWrapping.NoWrap)
            {
                var lines = BuildUnwrappedLines(paint, request, out var metrics);
                var paragraphs = new List<StaticLayout>();
                try
                {
                    foreach (var line in lines)
                        paragraphs.Add(BuildSingleLineLayout(paint, new TextLayoutRequest(line.Text, request.Style,
                            direction: line.RightToLeft ? DrawingTextLayoutDirection.RightToLeft : DrawingTextLayoutDirection.LeftToRight)));
                    return new AndroidTextLayout(request, metrics, paint, null, lines, owner, generation,
                        paragraphLayouts: paragraphs.ToArray());
                }
                catch { foreach (var paragraph in paragraphs) paragraph.Dispose(); throw; }
            }

            var layout = BuildWrappedLayout(paint, request);
            try
            {
                var lines = BuildWrappedMetrics(layout, request, out var metrics);
                return new AndroidTextLayout(request, metrics, paint, layout, lines, owner, generation);
            }
            catch
            {
                layout.Dispose();
                throw;
            }
        }
        catch
        {
            paint.Dispose();
            throw;
        }
    }

    internal void Draw(global::Android.Graphics.Canvas canvas, object owner, long generation,
        Point origin, DrawingColor color, DrawingStrokeStyle? stroke = null, MicroSugar.Mxui.Media.DrawingTextOptions options = default)
    {
        CheckThread();
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
        if (Metrics.LineCount == 0 || Metrics.Size.Width <= 0 || Metrics.Size.Height <= 0) return;

        // Standard TextOptions: paint flags change only when the options do (no JNI on the common path).
        if (_drawOptions != options)
        {
            _paint.AntiAlias = options.Rendering != MicroSugar.Mxui.Media.TextRenderingMode.Alias;
            _paint.SubpixelText = options.Baseline == MicroSugar.Mxui.Media.BaselinePixelAlignment.Unaligned;
            _paint.Hinting = options.Hinting == MicroSugar.Mxui.Media.TextHintingMode.None ? global::Android.Graphics.PaintHinting.Off : global::Android.Graphics.PaintHinting.On;
            _drawOptions = options;
        }
        // StaticLayout owns this private paint; unchanged ink needs no JNI setter.
        if (_drawColor != color)
        {
            _paint.Color = new global::Android.Graphics.Color(color.R, color.G, color.B, color.A);
            _drawColor = color;
        }
        var save = canvas.Save();
        using var dash=stroke is {DashPattern.Count:>0}?new global::Android.Graphics.DashPathEffect(stroke.DashPattern.Select(v=>(float)v).ToArray(),(float)stroke.DashOffset):null;
        _paint.SetStyle(stroke is null?global::Android.Graphics.Paint.Style.Fill:global::Android.Graphics.Paint.Style.Stroke);
        if(stroke is not null){_paint.StrokeWidth=(float)stroke.Width;_paint.StrokeMiter=(float)stroke.MiterLimit;
            _paint.StrokeCap=stroke.Cap==DrawingLineCap.Round?global::Android.Graphics.Paint.Cap.Round:stroke.Cap==DrawingLineCap.Square?global::Android.Graphics.Paint.Cap.Square:global::Android.Graphics.Paint.Cap.Butt;
            _paint.StrokeJoin=stroke.Join==DrawingLineJoin.Round?global::Android.Graphics.Paint.Join.Round:stroke.Join==DrawingLineJoin.Bevel?global::Android.Graphics.Paint.Join.Bevel:global::Android.Graphics.Paint.Join.Miter;_paint.SetPathEffect(dash);}
        try
        {
            var pad=stroke is null?0:DrawingTextStroke.Padding(stroke);
            canvas.ClipRect(ToFloat(origin.X-pad), ToFloat(origin.Y-pad),
                ToFloat(origin.X + Metrics.Size.Width+pad), ToFloat(origin.Y + Metrics.Size.Height+pad));
            canvas.Translate(ToFloat(origin.X), ToFloat(origin.Y));
            if (_layout is not null)
            {
                canvas.Translate(_layoutOffsetX, _layoutOffsetY);
                _layout.Draw(canvas);
                return;
            }

            for (var index = 0; index < _lines.Length; index++)
            {
                var line = _lines[index];
                var paragraph = _paragraphLayouts![index];
                var saved = canvas.Save();
                try
                {
                    canvas.Translate(line.Left - paragraph.GetLineLeft(0), line.Baseline - paragraph.GetLineBaseline(0));
                    paragraph.Draw(canvas);
                }
                finally { canvas.RestoreToCount(saved); }
            }
        }
        finally { canvas.RestoreToCount(save);_paint.SetPathEffect(null);_paint.SetStyle(global::Android.Graphics.Paint.Style.Fill); }
    }

    protected override void DisposeCore()
    {
        CheckThread();
        _lines = Array.Empty<AndroidTextLine>();
        _layout?.Dispose();
        if (_paragraphLayouts is not null) foreach (var paragraph in _paragraphLayouts) paragraph.Dispose();
        _paint.Dispose();
    }

    internal IReadOnlyList<bool> ResolvedRightToLeft
        => _lines.Select(line => line.RightToLeft).ToArray();

    internal IReadOnlyList<bool> UsesDirectionalEllipsis
        => _lines.Select(line => line.UsesDirectionalEllipsis).ToArray();

    internal IReadOnlyList<string> RenderedLines
        => _lines.Select(line => line.Text).ToArray();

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
        index => _lines[index].Left + (_lines[index].RightToLeft ? _lines[index].Width : 0),
        Request.LineHeight ?? Request.Style.FontSize);
    private IReadOnlyList<TextGeometryCell> ReadGeometry(int index)
    {
        var metric = Metrics.Lines[index];
        var native = _layout ?? _paragraphLayouts![index];
        var local = _layout is null;
        var offset = local ? metric.TextStart : 0;
        var offsetX = local ? metric.OuterLeft - native.GetLineLeft(0) : _layoutOffsetX;
        var starts = StringInfo.ParseCombiningCharacters(Request.Text);
        var cells = new List<TextGeometryCell>();
        using var path = new global::Android.Graphics.Path();
        using var box = new RectF();
        foreach (var position in starts.Where(value => value >= metric.TextStart && value < metric.TextStart + metric.TextLength))
        {
            var n = Array.BinarySearch(starts, position);
            var end = Math.Min(metric.TextStart + metric.TextLength, n + 1 < starts.Length ? starts[n + 1] : Request.Text.Length);
            path.Reset();
            native.GetSelectionPath(position - offset, end - offset, path);
            path.ComputeBounds(box, true);
            var rtl = native.IsRtlCharAt(position - offset);
            cells.Add(new TextGeometryCell(position, end,
                offsetX + (rtl ? box.Right : box.Left), offsetX + (rtl ? box.Left : box.Right)));
        }
        return cells;
    }

    internal void ValidateContext(object owner, long generation)
    {
        CheckThread();
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
    }

    private static StaticLayout BuildSingleLineLayout(TextPaint paint, TextLayoutRequest request)
    {
        var desired = Layout.GetDesiredWidth(request.Text, paint);
        if (!float.IsFinite(desired) || desired > int.MaxValue - 8)
            throw new ArgumentOutOfRangeException(nameof(request));
        var width = Math.Max(1, (int)Math.Ceiling(desired) + 4);
        using var builder = StaticLayout.Builder.Obtain(NativeParagraphText(request.Text), 0, request.Text.Length, paint, width)
            ?? throw new InvalidOperationException("Android could not create a single-line layout builder.");
        builder.SetIncludePad(false);
        builder.SetAlignment(Layout.Alignment.AlignNormal!);
        builder.SetTextDirection(Direction(request.Direction));
        builder.SetMaxLines(1);
        return builder.Build()
            ?? throw new InvalidOperationException("Android could not create a single-line layout.");
    }

    private static AndroidTextLine[] BuildSingleLineMetrics(StaticLayout layout, TextLayoutRequest request,
        out TextLayoutMetrics metrics, out float offsetX, out float offsetY)
    {
        if (layout.LineCount != 1 || layout.GetLineEnd(0) != request.Text.Length)
            throw new InvalidOperationException("Android could not fit the unwrapped text into one native line.");
        var naturalHeight = layout.GetLineBottom(0) - layout.GetLineTop(0);
        var height = ToFloat(request.LineHeight ?? naturalHeight);
        var rtl = layout.GetParagraphDirection(0) < 0;
        var nativeLeft = layout.GetLineLeft(0);
        var width = Math.Max(0, layout.GetLineRight(0) - nativeLeft);
        var layoutWidth = double.IsPositiveInfinity(request.Constraint.Width)
            ? width : request.Constraint.Width;
        var trailing = TrailingAdvance(layout.Paint!, request.Text, 0, request.Text.Length);
        var left = OuterLeft(request.Alignment, rtl, layoutWidth, width, trailing);
        offsetX = ToFloat(left - nativeLeft);
        offsetY = (height - naturalHeight) / 2 - layout.GetLineTop(0);
        var baseline = offsetY + layout.GetLineBaseline(0);
        var line = new AndroidTextLine(request.Text, 0, request.Text.Length,
            ToFloat(left), 0, width, height, baseline, false, rtl, false);
        var overflow = width > request.Constraint.Width || height > request.Constraint.Height;
        metrics = new TextLayoutMetrics(new Size(Math.Max(0, layoutWidth),
            double.IsPositiveInfinity(request.Constraint.Height)
                ? height : Math.Min(height, request.Constraint.Height)),
            new[] { new TextLineMetrics(0, request.Text.Length, left, 0,
                width, height, baseline).WithLineEnd(request.Text, rtl, trailing) }, overflow);
        return new[] { line };
    }

    private static string NativeParagraphText(string text)
    {
        if (text.IndexOf('\r') < 0) return text;
        var characters = text.ToCharArray();
        for (var index = 0; index < characters.Length; index++)
            if (characters[index] == '\r') characters[index] = index + 1 < characters.Length && characters[index + 1] == '\n' ? '\u2060' : '\n';
        return new string(characters);
    }

    private static StaticLayout BuildWrappedLayout(TextPaint paint, TextLayoutRequest request)
    {
        var width = LayoutWidth(paint, request);
        using var fontMetrics = paint.GetFontMetrics()
            ?? throw new InvalidOperationException("Android could not retrieve font metrics.");
        var naturalLineHeight = Math.Max(1f, fontMetrics.Descent - fontMetrics.Ascent + fontMetrics.Leading);
        var lineHeight = request.LineHeight ?? naturalLineHeight;
        var capacity = LineCapacity(request, lineHeight);
        using var builder = StaticLayout.Builder.Obtain(NativeParagraphText(request.Text), 0, request.Text.Length, paint, width)
            ?? throw new InvalidOperationException("Android could not create a StaticLayout builder.");
        builder.SetIncludePad(false);
        builder.SetAlignment(request.Alignment switch
        {
            TextLayoutAlignment.Center => Layout.Alignment.AlignCenter!,
            TextLayoutAlignment.End => Layout.Alignment.AlignOpposite!,
            _ => Layout.Alignment.AlignNormal!
        });
        builder.SetTextDirection(Direction(request.Direction));
        builder.SetLineSpacing(ToFloat(lineHeight - naturalLineHeight), 1f);
        if (capacity != int.MaxValue) builder.SetMaxLines(Math.Max(1, capacity));
        if (request.Trimming != TextLayoutTrimming.None)
        {
            builder.SetEllipsize(TextUtils.TruncateAt.End!);
            builder.SetEllipsizedWidth(width);
        }
        return builder.Build()
            ?? throw new InvalidOperationException("Android could not create a StaticLayout.");
    }

    private static float TrailingAdvance(TextPaint paint, string text, int start, int length)
    {
        var count = TextLineEnd.Whitespace(text, start, length);
        return count == 0 ? 0 : paint.MeasureText(text, start + length - count, start + length);
    }

    private static double OuterLeft(TextLayoutAlignment alignment, bool rtl, double available, double width, double trailing)
    {
        var spare = available - (width - trailing);
        var left = alignment switch
        {
            TextLayoutAlignment.Center => spare / 2,
            TextLayoutAlignment.Start when rtl => spare,
            TextLayoutAlignment.End when !rtl => spare,
            _ => 0
        };
        return rtl ? left - trailing : left;
    }

    private static AndroidTextLine[] BuildWrappedMetrics(StaticLayout layout, TextLayoutRequest request,
        out TextLayoutMetrics metrics)
    {
        if (request.Text.Length == 0)
        {
            metrics = new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>());
            return Array.Empty<AndroidTextLine>();
        }

        var capacity = LineCapacity(request, request.LineHeight ?? Math.Max(1, layout.Height / Math.Max(1, layout.LineCount)));
        var visibleCount = Math.Min(layout.LineCount, capacity);
        var nativeLines = new AndroidTextLine[visibleCount];
        var metricLines = new TextLineMetrics[visibleCount];
        var overflow = visibleCount < layout.LineCount;
        for (var index = 0; index < visibleCount; index++)
        {
            var start = layout.GetLineStart(index);
            var end = layout.GetLineEnd(index);
            var left = layout.GetLineLeft(index);

            var top = layout.GetLineTop(index);
            var bottom = layout.GetLineBottom(index);
            var baseline = layout.GetLineBaseline(index);
            var trimmed = layout.GetEllipsisCount(index) > 0;
            var rightToLeft = layout.GetParagraphDirection(index) < 0;
            var contentEnd = end;
            while (contentEnd > start && request.Text[contentEnd - 1] is '\r' or '\n') contentEnd--;
            var textLength = Math.Max(0, contentEnd - start);
            if (trimmed)
                textLength = Math.Clamp(layout.GetEllipsisStart(index), 0, textLength);
            overflow |= trimmed || index == visibleCount - 1 && end < request.Text.Length;
            // StaticLayout aligns using the visible extent, but GetLineWidth includes the soft break.
            var width = Math.Max(0, layout.GetLineWidth(index));
            var trailing = trimmed ? 0 : TrailingAdvance(layout.Paint!, request.Text, start, textLength);
            if (rightToLeft) left -= Math.Max(0, width - layout.GetLineMax(index));
            var height = Math.Max(0, bottom - top);
            nativeLines[index] = new AndroidTextLine(string.Empty, start, textLength, left,
                top, width, height, baseline, trimmed, rightToLeft, false);
            metricLines[index] = new TextLineMetrics(start, textLength, left,
                top, width, height, baseline, trimmed).WithLineEnd(request.Text, rightToLeft, trailing);
        }

        var layoutWidth = double.IsPositiveInfinity(request.Constraint.Width)
            ? (metricLines.Length == 0 ? 0 : metricLines.Max(line => line.OuterLeft + line.WidthIncludingTrailingWhitespace))
            : request.Constraint.Width;
        var contentHeight = metricLines.Length == 0 ? 0 : metricLines.Max(line => line.Top + line.Height);
        var layoutHeight = double.IsPositiveInfinity(request.Constraint.Height)
            ? contentHeight : Math.Min(request.Constraint.Height, contentHeight);
        overflow |= !double.IsPositiveInfinity(request.Constraint.Height) && contentHeight > request.Constraint.Height;
        overflow |= !double.IsPositiveInfinity(request.Constraint.Width) &&
            metricLines.Any(line => line.OuterLeft < 0 || line.OuterLeft + line.WidthIncludingTrailingWhitespace > request.Constraint.Width);
        metrics = new TextLayoutMetrics(new Size(Math.Max(0, layoutWidth), Math.Max(0, layoutHeight)),
            metricLines, overflow);
        return nativeLines;
    }

    private static AndroidTextLine[] BuildUnwrappedLines(TextPaint paint, TextLayoutRequest request,
        out TextLayoutMetrics metrics)
    {
        if (request.Text.Length == 0)
        {
            metrics = new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>());
            return Array.Empty<AndroidTextLine>();
        }

        using var fontMetrics = paint.GetFontMetrics()
            ?? throw new InvalidOperationException("Android could not retrieve font metrics.");
        var naturalHeight = Math.Max(1f, fontMetrics.Descent - fontMetrics.Ascent + fontMetrics.Leading);
        var lineHeight = ToFloat(request.LineHeight ?? naturalHeight);
        var baselineOffset = Math.Max(0, Math.Min(lineHeight,
            (lineHeight - (fontMetrics.Descent - fontMetrics.Ascent)) / 2f - fontMetrics.Ascent));
        var paragraphs = SplitParagraphs(request.Text).ToArray();
        var capacity = LineCapacity(request, lineHeight);
        var visibleCount = Math.Min(paragraphs.Length, capacity);
        var overflow = visibleCount < paragraphs.Length;
        var nativeLines = new AndroidTextLine[visibleCount];
        var metricLines = new TextLineMetrics[visibleCount];
        var layoutWidth = double.IsPositiveInfinity(request.Constraint.Width)
            ? paragraphs.Select(line => (double)Layout.GetDesiredWidth(line.Text, paint)).DefaultIfEmpty().Max()
            : request.Constraint.Width;
        var maxWidth = double.IsPositiveInfinity(request.Constraint.Width)
            ? float.PositiveInfinity : ToFloat(request.Constraint.Width);
        for (var index = 0; index < visibleCount; index++)
        {
            var paragraph = paragraphs[index];
            var rtl = ResolveRightToLeft(paragraph.Text, request.Direction);
            var fullWidth = Layout.GetDesiredWidth(paragraph.Text, paint);
            var hiddenAfter = overflow && index == visibleCount - 1;
            var trimmed = !float.IsPositiveInfinity(maxWidth) && fullWidth > maxWidth || hiddenAfter;
            var rendered = paragraph.Text;
            var visibleLength = paragraph.Text.Length;
            var directionalEllipsis = false;
            if (request.Trimming != TextLayoutTrimming.None && trimmed)
            {
                if (hiddenAfter && float.IsPositiveInfinity(maxWidth))
                {
                    rendered = paragraph.Text + (rtl ? "\u200f…" : "\u200e…");
                    directionalEllipsis = true;
                }
                else
                {
                    var candidate = hiddenAfter && fullWidth <= maxWidth ? paragraph.Text + "…" : paragraph.Text;
                    rendered = TextUtils.Ellipsize(candidate, paint, Math.Max(0, maxWidth), TextUtils.TruncateAt.End!)?.ToString()
                        ?? string.Empty;
                }
                var ellipsis = rendered.IndexOf('…');
                if (ellipsis >= 0)
                {
                    visibleLength = Math.Min(paragraph.Text.Length, ellipsis);
                    if (!directionalEllipsis)
                        rendered = rendered.Insert(ellipsis, rtl ? "\u200f" : "\u200e");
                    directionalEllipsis = true;
                }
                else
                {
                    visibleLength = Math.Min(paragraph.Text.Length, rendered.Length);
                }
            }
            else if (request.Trimming == TextLayoutTrimming.None)
            {
                trimmed = false;
            }

            var width = Layout.GetDesiredWidth(rendered, paint);
            var trailing = trimmed ? 0 : TrailingAdvance(paint, request.Text, paragraph.Start, visibleLength);
            var left = OuterLeft(request.Alignment, rtl, layoutWidth, width, trailing);
            var top = (double)index * lineHeight;
            var baseline = top + baselineOffset;
            overflow |= !float.IsPositiveInfinity(maxWidth) && fullWidth > maxWidth;
            nativeLines[index] = new AndroidTextLine(rendered, paragraph.Start, visibleLength,
                ToFloat(left), ToFloat(top), width, lineHeight, ToFloat(baseline), trimmed, rtl, directionalEllipsis);
            metricLines[index] = new TextLineMetrics(paragraph.Start, visibleLength,
                left, top, width, lineHeight, baseline, trimmed).WithLineEnd(request.Text, rtl, trailing);
        }

        var contentHeight = (double)visibleCount * lineHeight;
        var height = double.IsPositiveInfinity(request.Constraint.Height)
            ? contentHeight : Math.Min(request.Constraint.Height, contentHeight);
        overflow |= !double.IsPositiveInfinity(request.Constraint.Height) && contentHeight > request.Constraint.Height;
        metrics = new TextLayoutMetrics(new Size(Math.Max(0, layoutWidth), Math.Max(0, height)),
            metricLines, overflow);
        return nativeLines;
    }

    private readonly record struct Paragraph(string Text, int Start);

    private static IEnumerable<Paragraph> SplitParagraphs(string text)
    {
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] != '\r' && text[index] != '\n') continue;
            yield return new Paragraph(text.Substring(start, index - start), start);
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
            start = index + 1;
        }
        yield return new Paragraph(text.Substring(start), start);
    }

    private static ITextDirectionHeuristic Direction(DrawingTextLayoutDirection direction) => direction switch
    {
        DrawingTextLayoutDirection.LeftToRight => TextDirectionHeuristics.Ltr!,
        DrawingTextLayoutDirection.RightToLeft => TextDirectionHeuristics.Rtl!,
        _ => TextDirectionHeuristics.FirststrongLtr!
    };

    private static bool ResolveRightToLeft(string text, DrawingTextLayoutDirection direction)
    {
        if (direction == DrawingTextLayoutDirection.RightToLeft) return true;
        if (direction == DrawingTextLayoutDirection.LeftToRight) return false;
        for (var index = 0; index < text.Length; index++)
        {
            var pair = char.IsHighSurrogate(text[index]) && index + 1 < text.Length &&
                char.IsLowSurrogate(text[index + 1]);
            var scalar = pair ? char.ConvertToUtf32(text[index], text[index + 1]) : text[index];
            if (IsRightToLeftScalar(scalar)) return true;
            var category = pair
                ? CharUnicodeInfo.GetUnicodeCategory(text, index)
                : char.GetUnicodeCategory(text[index]);
            if (category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or
                UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter)
                return false;
            if (pair) index++;
        }
        return false;
    }

    private static bool IsRightToLeftScalar(int value) =>
        value is >= 0x0590 and <= 0x08ff or
            >= 0xfb1d and <= 0xfdff or
            >= 0xfe70 and <= 0xfeff or
            >= 0x10800 and <= 0x10fff or
            >= 0x1e800 and <= 0x1eeff;

    private static int LayoutWidth(TextPaint paint, TextLayoutRequest request)
    {
        var width = double.IsPositiveInfinity(request.Constraint.Width)
            ? Math.Ceiling(Layout.GetDesiredWidth(request.Text, paint)) : Math.Ceiling(request.Constraint.Width);
        if (width > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(request));
        return Math.Max(1, (int)width);
    }

    private static int LineCapacity(TextLayoutRequest request, double lineHeight)
    {
        var capacity = request.MaxLines ?? int.MaxValue;
        if (!double.IsPositiveInfinity(request.Constraint.Height))
        {
            var byHeight = request.Constraint.Height <= 0 ? 0
                : (int)Math.Min(int.MaxValue, Math.Ceiling(request.Constraint.Height / Math.Max(lineHeight, 0.001)));
            capacity = Math.Min(capacity, byHeight);
        }
        return capacity;
    }

    private static float ToFloat(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value > float.MaxValue || value < -float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }

    private static void CheckThread()
    {
        if (Looper.MyLooper() != Looper.MainLooper)
            throw new InvalidOperationException("Text layouts must be accessed on the Android main thread.");
    }
}
