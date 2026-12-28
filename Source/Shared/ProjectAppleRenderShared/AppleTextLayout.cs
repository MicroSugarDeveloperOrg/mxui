using MicroSugar.Mxui.Typography;
using CoreGraphics;
using CoreText;
using Foundation;
using System.Globalization;
using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;

#if IOS
namespace MicroSugar.Mxui.iOS.Rendering;
#else
namespace MicroSugar.Mxui.macOS.Rendering;
#endif

internal sealed class AppleTextLayout : TextLayout
{
    internal static readonly IFontCoverage Coverage = new ProbeFontCoverage(Probe);

    // All three Apple renderers shape with this owner, including Skia's glyph rasterizer.
    // Reuse the scope for a stable surface. A command buffer ending does not retire its layouts.
    internal sealed class SurfaceOwner(Func<RenderSurfaceInfo?> current)
    {
        private TextLayoutScope? _scope;

        internal TextLayoutScope GetScope()
        {
            var info = current() ?? throw new ObjectDisposedException(nameof(SurfaceOwner));
            if (_scope is not null && _scope.Matches(info)) return _scope;
            // Existing geometry is in DIP and remains valid across scale-only changes.
            return _scope = new TextLayoutScope(info, current);
        }
    }

    private readonly IReadOnlyList<NativeLine> _lines;
    private readonly object _owner;
    private readonly long _generation;

    private AppleTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics,
        IReadOnlyList<NativeLine> lines, object owner, long generation) : base(request, metrics)
    {
        _lines = lines;
        _owner = owner;
        _generation = generation;
        if (owner is SurfaceOwner surface)
        {
            Scope = surface.GetScope();
            GeometryIsCurrent = Scope.HasCurrentGeneration;
        }
    }

    internal static AppleTextLayout Create(TextLayoutRequest request, object owner, long generation)
    {
        if (request.Text.Length == 0 || request.Constraint.Width == 0 || request.Constraint.Height == 0)
            return new(request, new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>(), request.Text.Length != 0),
                Array.Empty<NativeLine>(), owner, generation);

        using var font = CreateFont(request.Style);
        using var paragraph = new CTParagraphStyle(new CTParagraphStyleSettings
        {
            BaseWritingDirection = request.Direction switch
            {
                TextLayoutDirection.LeftToRight => CTWritingDirection.LeftToRight,
                TextLayoutDirection.RightToLeft => CTWritingDirection.RightToLeft,
                _ => CTWritingDirection.Natural
            }
        });
        var attributes = new CTStringAttributes { Font = font, ParagraphStyle = paragraph, ForegroundColorFromContext = true };
        if (request.Style.LetterSpacing != 0) attributes.KerningAdjustment = (float)request.Style.LetterSpacing;
        using var text = new NSAttributedString(request.Text, attributes);
        using var typesetter = new CTTypesetter(text);
        var nativeLines = new List<NativeLine>();
        try
        {
            var metrics = BuildLines(typesetter, attributes, font, request, nativeLines);
            return new AppleTextLayout(request, metrics, nativeLines, owner, generation);
        }
        catch
        {
            foreach (var line in nativeLines) line.Line.Dispose();
            throw;
        }
    }

    private bool? _hasColorGlyphs;

    internal bool HasColorGlyphs => _hasColorGlyphs ??= ReadColorGlyphs();

    private bool ReadColorGlyphs()
    {
        foreach (var line in _lines)
        {
            var runs = line.Line.GetGlyphRuns();
            try
            {
                foreach (var run in runs)
                {
                    var font = run.GetAttributes()?.Font;
                    if (font is not null && (font.SymbolicTraits & CTFontSymbolicTraits.ColorGlyphs) != 0)
                        return true;
                }
            }
            finally { foreach (var run in runs) run.Dispose(); }
        }
        return false;
    }

    internal void DrawLine(CGContext context, int index, Point origin, DrawingColor color)
    {
        VerifyGeometryAccess();
        DrawCore(context, origin, color, null, index);
    }

    internal void Draw(CGContext context, object owner, long generation, Point origin, DrawingColor color, DrawingStrokeStyle? stroke = null)
    {
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner)) throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation) throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
        DrawCore(context, origin, color, stroke, -1);
    }

    private void DrawCore(CGContext context, Point origin, DrawingColor color,
        DrawingStrokeStyle? stroke, int lineIndex)
    {
        context.SaveState();
        try
        {
            var pad=stroke is null?0:DrawingTextStroke.Padding(stroke);
            context.ClipToRect(new CGRect(origin.X-pad, origin.Y-pad, Metrics.Size.Width+pad*2, Metrics.Size.Height+pad*2));
            // Explicit sRGB: the component constructor is Generic RGB on macOS, which shifts every channel.
            using var nativeColor = CGColor.CreateSrgb((nfloat)(color.R / 255d), (nfloat)(color.G / 255d),
                (nfloat)(color.B / 255d), (nfloat)(color.A / 255d))
                ?? throw new InvalidOperationException("CoreGraphics could not create an sRGB color.");
            context.SetFillColor(nativeColor);
            context.SetTextDrawingMode(stroke is null?CGTextDrawingMode.Fill:CGTextDrawingMode.Stroke);
            if(stroke is not null){context.SetStrokeColor(nativeColor);context.SetLineWidth((nfloat)stroke.Width);context.SetMiterLimit((nfloat)stroke.MiterLimit);
                context.SetLineCap(stroke.Cap==DrawingLineCap.Round?CGLineCap.Round:stroke.Cap==DrawingLineCap.Square?CGLineCap.Square:CGLineCap.Butt);
                context.SetLineJoin(stroke.Join==DrawingLineJoin.Round?CGLineJoin.Round:stroke.Join==DrawingLineJoin.Bevel?CGLineJoin.Bevel:CGLineJoin.Miter);
                context.SetLineDash((nfloat)stroke.DashOffset,stroke.DashPattern.Select(v=>(nfloat)v).ToArray());}
            int end = lineIndex < 0 ? _lines.Count : lineIndex + 1;
            for (int i = Math.Max(0, lineIndex); i < end; i++)
            {
                var item = _lines[i];
                context.SaveState();
                try
                {
                    context.TranslateCTM((nfloat)(origin.X + item.Metrics.OuterLeft), (nfloat)(origin.Y + item.Metrics.Baseline));
                    context.ScaleCTM(1, -1);
                    context.TextPosition = CGPoint.Empty;
                    item.Line.Draw(context);
                }
                finally { context.RestoreState(); }
            }
        }
        finally { context.RestoreState(); }
    }

    internal Rect GetCaretBounds(object owner, long generation, int textPosition)
        => GetCaretBounds(owner, generation, new TextCaretPosition(textPosition));
    internal Rect GetCaretBounds(object owner, long generation, TextCaretPosition position)
    {
        ValidateContext(owner, generation);
        return Geometry.Caret(position);
    }
    internal int HitTestTextPosition(object owner, long generation, MicroSugar.Mxui.Point point)
        => HitTestText(owner, generation, point).Position.TextPosition;
    internal TextHitTestResult HitTestText(object owner, long generation, MicroSugar.Mxui.Point point)
    {
        ValidateContext(owner, generation);
        return Geometry.Hit(point);
    }
    internal IReadOnlyList<Rect> GetTextRangeBounds(object owner, long generation, int start, int length)
    {
        ValidateContext(owner, generation);
        return Geometry.Range(start, length);
    }
    protected override ITextGeometry? CreateGeometryCore()
    {
        try { return Geometry; }
        catch (NotSupportedException) { return null; }
    }

    private TextGeometry? _geometry;
    private TextGeometry Geometry => _geometry ??= new TextGeometry(Request, Metrics, ReadGeometry,
        index => Metrics.Lines[index].OuterLeft + (_lines[index].RightToLeft ? Metrics.Lines[index].WidthIncludingTrailingWhitespace : 0),
        Request.LineHeight ?? Request.Style.FontSize);
    private IReadOnlyList<TextGeometryCell> ReadGeometry(int index)
    {
        var native = _lines[index];
        var metric = native.Metrics;
        var starts = StringInfo.ParseCombiningCharacters(Request.Text);
        var cells = new List<TextGeometryCell>();
        var runs = native.Line.GetGlyphRuns();
        try
        {
            foreach (var position in starts.Where(value => value >= metric.TextStart && value < metric.TextStart + metric.TextLength))
            {
                var n = Array.BinarySearch(starts, position);
                var end = Math.Min(metric.TextStart + metric.TextLength, n + 1 < starts.Length ? starts[n + 1] : Request.Text.Length);
                var run = runs.FirstOrDefault(value => position >= (int)value.StringRange.Location &&
                    position < (int)(value.StringRange.Location + value.StringRange.Length));
                var rtl = run is not null && (run.Status & CTRunStatus.RightToLeft) != 0;
                var positions = run?.GetPositions();
                var advances = run?.GetAdvances();
                var left = positions is { Length: > 0 } ? positions.Min(value => (double)value.X) : 0;
                var right = positions is { Length: > 0 } ? positions.Select((value, i) => (double)(value.X + advances![i].Width)).Max() : metric.WidthIncludingTrailingWhitespace;
                var leading = Offset(position, rtl ? right : left);
                var trailing = Offset(end, rtl ? left : right);
                cells.Add(new TextGeometryCell(position, end, metric.OuterLeft + leading, metric.OuterLeft + trailing));
                double Offset(int offset, double desired)
                {
                    var primary = (double)NativeCaretOffset(native.Line.Handle, offset, out var secondary);
                    // At a bidi boundary both native offsets are valid, but only one
                    // belongs to this run. Interior offsets agree.
                    return Math.Abs(primary - desired) <= Math.Abs((double)secondary - desired) ? primary : (double)secondary;
                }
            }
        }
        finally { foreach (var run in runs) run.Dispose(); }
        return cells;
    }
    [System.Runtime.InteropServices.DllImport("/System/Library/Frameworks/CoreText.framework/CoreText", EntryPoint = "CTLineGetOffsetForStringIndex")]
    private static extern nfloat NativeCaretOffset(IntPtr line, nint index, out nfloat secondary);

    internal void ValidateContext(object owner, long generation)
    {
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
    }

    protected override void DisposeCore()
    {
        foreach (var line in _lines) line.Line.Dispose();
    }

    internal IReadOnlyList<bool> ResolvedRightToLeft
        => _lines.Select(line => line.RightToLeft).ToArray();

    internal IReadOnlyList<bool> UsesDirectionalEllipsis
        => _lines.Select(line => line.UsesDirectionalEllipsis).ToArray();

    private static TextLayoutMetrics BuildLines(CTTypesetter typesetter, CTStringAttributes attributes,
        CTFont font, TextLayoutRequest request, List<NativeLine> result)
    {
        var availableWidth = double.IsPositiveInfinity(request.Constraint.Width) ? double.MaxValue / 4 : request.Constraint.Width;
        var availableHeight = request.Constraint.Height;
        var top = 0d;
        var overflow = false;
        var stopped = false;
        foreach (var paragraph in SplitParagraphs(request.Text, request.Direction))
        {
            var paragraphOffset = 0;
            do
            {
                if (result.Count >= (request.MaxLines ?? int.MaxValue) || top >= availableHeight)
                {
                    overflow = stopped = true;
                    break;
                }
                var remaining = paragraph.Length - paragraphOffset;
                var count = remaining == 0 ? 0 : request.Wrapping == TextLayoutWrapping.Wrap
                    ? Math.Min(remaining, (int)typesetter.SuggestLineBreak(paragraph.Start + paragraphOffset, availableWidth))
                    : remaining;
                if (remaining > 0 && count <= 0) { overflow = stopped = true; break; }
                var line = CreateLine(typesetter, attributes, paragraph.Start + paragraphOffset, count);
                var fullWidth = line.GetTypographicBounds(out var ascent, out var descent, out var leading);
                var naturalHeight = Math.Max(0, (double)(ascent + descent + leading));
                if (naturalHeight == 0)
                {
                    ascent = font.AscentMetric;
                    descent = font.DescentMetric;
                    leading = font.LeadingMetric;
                    naturalHeight = Math.Max(0, (double)(ascent + descent + leading));
                }
                var height = request.LineHeight ?? naturalHeight;
                if (top + height > availableHeight)
                {
                    line.Dispose();
                    overflow = stopped = true;
                    break;
                }
                var start = paragraph.Start + paragraphOffset;
                // CoreText positions glyphs in the full line. Align only visible text,
                // and keep non-breaking spaces in the text even when CoreText trims them.
                var whitespace = TextLineEnd.Whitespace(request.Text, start, count);
                var trailing = whitespace == 0 ? 0 : Math.Clamp((double)line.TrailingWhitespaceWidth, 0, fullWidth);
                var width = Math.Max(0, fullWidth - trailing);
                // Padding can leave an intrinsically sized line a few floating-point
                // units below its measured width. That difference does not need ellipsis.
                var lineOverflows = width - availableWidth > 0.000001;
                if (!lineOverflows) width = Math.Min(width, availableWidth);
                overflow |= lineOverflows;
                var left = Align(request.Alignment, paragraph.RightToLeft, request.Constraint.Width, width);
                var baseline = top + Math.Clamp(((double)ascent + (height - naturalHeight) / 2), 0, height);
                var metrics = new TextLineMetrics(start, count,
                    paragraph.RightToLeft ? left - trailing : left, top, width + trailing, height, baseline)
                    .WithLineEnd(request.Text, paragraph.RightToLeft, trailing);
                var nativeLine = new NativeLine(line, metrics, paragraph.RightToLeft, false);
                if (lineOverflows && request.Trimming != TextLayoutTrimming.None &&
                    !double.IsPositiveInfinity(request.Constraint.Width))
                    nativeLine = TrimLine(request, font, nativeLine);
                result.Add(nativeLine);
                top += height;
                paragraphOffset += count;
            }
            while (paragraphOffset < paragraph.Length);
            if (stopped) break;
        }

        if (stopped && request.Trimming != TextLayoutTrimming.None && result.Count > 0 &&
            !double.IsPositiveInfinity(request.Constraint.Width))
        {
            var lastIndex = result.Count - 1;
            result[lastIndex] = TrimLine(request, font, result[lastIndex]);
        }
        var lines = result.Select(item => item.Metrics).ToArray();
        var widthResult = double.IsPositiveInfinity(request.Constraint.Width)
            ? lines.Select(line => line.Left + line.Width).DefaultIfEmpty().Max() : request.Constraint.Width;
        var heightResult = lines.Select(line => line.Top + line.Height).DefaultIfEmpty().Max();
        return new TextLayoutMetrics(new Size(Math.Max(0, widthResult), Math.Max(0, heightResult)), lines, overflow);
    }

    private static CTLine CreateLine(CTTypesetter typesetter, CTStringAttributes attributes, int start, int length)
    {
        if (length > 0)
            return typesetter.GetLine(new NSRange(start, length))
                ?? throw new InvalidOperationException("CoreText failed to create a text line.");
        using var empty = new NSAttributedString(string.Empty, attributes);
        return new CTLine(empty);
    }

    private static IEnumerable<Paragraph> SplitParagraphs(string text, TextLayoutDirection direction)
    {
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] != '\r' && text[index] != '\n') continue;
            yield return CreateParagraph(text, start, index - start, direction);
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
            start = index + 1;
        }
        yield return CreateParagraph(text, start, text.Length - start, direction);
    }

    private static Paragraph CreateParagraph(string text, int start, int length, TextLayoutDirection direction)
        => new(start, length, ResolveRightToLeft(text, direction, start, length));

    private static NativeLine TrimLine(TextLayoutRequest request, CTFont font, NativeLine source)
    {
        using var paragraph = new CTParagraphStyle(new CTParagraphStyleSettings
        {
            BaseWritingDirection = source.RightToLeft
                ? CTWritingDirection.RightToLeft : CTWritingDirection.LeftToRight
        });
        var attributes = new CTStringAttributes
        {
            Font = font,
            ParagraphStyle = paragraph,
            ForegroundColorFromContext = true
        };
        if (request.Style.LetterSpacing != 0) attributes.KerningAdjustment = (float)request.Style.LetterSpacing;
        using var ellipsisText = new NSAttributedString("…", attributes);
        using var ellipsisLine = new CTLine(ellipsisText);
        var available = Math.Max(0, request.Constraint.Width - ellipsisLine.GetTypographicBounds());
        var value = request.Text.Substring(source.Metrics.TextStart, source.Metrics.TextLength);
        var visibleLength = value.Length;
        using (var valueText = new NSAttributedString(value, attributes))
        using (var valueLine = new CTLine(valueText))
        {
            if (valueLine.GetTypographicBounds() > available)
            {
                using var valueTypesetter = new CTTypesetter(valueText);
                var trimByWord = request.Trimming == TextLayoutTrimming.WordEllipsis;
                visibleLength = trimByWord
                    ? (int)valueTypesetter.SuggestLineBreak(0, available)
                    : (int)valueTypesetter.SuggestClusterBreak(0, available);
                visibleLength = Math.Clamp(visibleLength, 0, value.Length);
                // CoreText can consume trailing whitespace at a line break without
                // reserving its width. It would become visible before an ellipsis.
                if (trimByWord)
                    while (visibleLength > 0 && char.IsWhiteSpace(value[visibleLength - 1]))
                        visibleLength--;
            }
        }
        // Ellipsis is bidi-neutral. Pin it to the resolved paragraph direction so a truncated
        // continuation line cannot move the token to the wrong visual edge.
        var directionalMark = source.RightToLeft ? "\u200f" : "\u200e";
        using var displayText = new NSAttributedString(
            value[..visibleLength] + directionalMark + "…", attributes);
        var line = new CTLine(displayText);
        try
        {
            var width = Math.Min(request.Constraint.Width, line.GetTypographicBounds());
            var metrics = source.Metrics;
            var left = Align(request.Alignment, source.RightToLeft, request.Constraint.Width, width);
            var trimmedMetrics = new TextLineMetrics(metrics.TextStart, visibleLength, left, metrics.Top,
                width, metrics.Height, metrics.Baseline, true);
            source.Line.Dispose();
            return new NativeLine(line, trimmedMetrics, source.RightToLeft, true);
        }
        catch
        {
            line.Dispose();
            throw;
        }
    }

    private readonly record struct Paragraph(int Start, int Length, bool RightToLeft);

    private static double Align(TextLayoutAlignment alignment, bool rtl, double constraint, double width)
    {
        if (double.IsPositiveInfinity(constraint)) return 0;
        return alignment switch
        {
            TextLayoutAlignment.Center => (constraint - width) / 2,
            TextLayoutAlignment.Start when rtl => constraint - width,
            TextLayoutAlignment.End when !rtl => constraint - width,
            _ => 0
        };
    }

    private static bool ResolveRightToLeft(string text, TextLayoutDirection direction, int start, int length)
    {
        if (direction == TextLayoutDirection.RightToLeft) return true;
        if (direction == TextLayoutDirection.LeftToRight) return false;
        var end = start + length;
        for (var index = start; index < end; index++)
        {
            var hasPair = char.IsHighSurrogate(text[index]) && index + 1 < end &&
                char.IsLowSurrogate(text[index + 1]);
            var scalar = hasPair ? char.ConvertToUtf32(text[index], text[index + 1]) : text[index];
            if (IsRightToLeftScalar(scalar)) return true;
            var category = hasPair
                ? CharUnicodeInfo.GetUnicodeCategory(text, index)
                : char.GetUnicodeCategory(text[index]);
            if (category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or
                UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter)
                return false;
            if (hasPair) index++;
        }
        return false;
    }

    private static bool IsRightToLeftScalar(int value) =>
        value is >= 0x0590 and <= 0x08ff or
            >= 0xfb1d and <= 0xfdff or
            >= 0xfe70 and <= 0xfeff or
            >= 0x10800 and <= 0x10fff or
            >= 0x1e800 and <= 0x1eeff;

    internal static CTFont CreateFont(FontDescriptor style) => AppleFonts.WithFallbacks(CreateBaseFont(style), style); // standard FontFallbacks
    internal static FontLookupStatus GetGlyph(FontDescriptor face, int scalar, out ushort glyph) =>
        FontCoverageSearch.GetGlyph(face, scalar, out glyph, Probe);

    internal static FontLookupStatus Match(FontDescriptor face, int scalar, out FontMatch? match, CultureInfo? culture) =>
        FontCoverageSearch.Match(face, scalar, out match, culture, Probe);

    private static FontLookupStatus Probe(FontDescriptor face, int scalar, CultureInfo? culture,
        out ushort index, out FontDescriptor actual)
    {
        actual = face;
        index = 0;
        if (culture is null && !face.Family.IsSystem && AppleFonts.Resolve(face) is null)
            return FontLookupStatus.Missing;
        using var primary = CreateBaseFont(face);
        var text = char.ConvertFromUtf32(scalar);
        using var fallback = culture is null ? null : primary.ForString(text, new NSRange(0, text.Length));
        var resolved = fallback ?? primary;
        var glyphs = new ushort[text.Length];
        // Core Text returns one real glyph and a zero slot for a surrogate pair.
        resolved.GetGlyphsForCharacters(text.ToCharArray(), glyphs);
        index = glyphs[0];
        if (index == 0) return FontLookupStatus.Missing;
        if (!string.IsNullOrEmpty(resolved.FamilyName))
            actual = face.WithFamily(FontFamily.Installed(resolved.FamilyName));
        return FontLookupStatus.Found;
    }

    private static CTFont CreateBaseFont(FontDescriptor style)
    {
        var name = AppleFonts.Resolve(style);
        var weight = style.Weight.ToOpenTypeWeight();
        // Preserve the existing CoreText regular and bold faces, including their optical sizing.
        var font = name is not null ? new CTFont(name, (nfloat)style.FontSize)
            : weight is 400 or 700 ? new CTFont(CTFontUIFontType.System, (nfloat)style.FontSize, string.Empty)
            : AppleFonts.WeightedSystemFont(style);
        var traits = CTFontSymbolicTraits.None;
        if (name is null && weight == 700) traits |= CTFontSymbolicTraits.Bold;
        if (style.Style == FontStyle.Italic) traits |= CTFontSymbolicTraits.Italic;
        if (traits == CTFontSymbolicTraits.None) return ApplyTypography(font, style);
        var derived = font.WithSymbolicTraits((nfloat)style.FontSize, traits, traits);
        if (derived is null) return ApplyTypography(font, style);
        font.Dispose();
        return ApplyTypography(derived, style);
    }

    // OpenType features (CTFeatureOpenTypeTag/Value) and the width trait are copied onto the resolved face.
    internal static CTFont ApplyTypography(CTFont font, FontDescriptor style)
    {
        if (style.Stretch == FontStretch.Normal && style.Features.Count == 0) return font;
        var attributes = new CTFontDescriptorAttributes();
        if (style.Features.Count > 0)
            attributes.Dictionary[CTFontDescriptorAttributeKey.FeatureSettings] = NSArray.FromNSObjects(style.Features.Select(feature =>
                (NSObject)NSDictionary.FromObjectsAndKeys(new NSObject[] { new NSString(feature.Tag), NSNumber.FromInt32(feature.Value) },
                    new NSObject[] { new NSString("CTFeatureOpenTypeTag"), new NSString("CTFeatureOpenTypeValue") })).ToArray());
        if (style.Stretch != FontStretch.Normal)
            attributes.Dictionary[CTFontDescriptorAttributeKey.Traits] = NSDictionary.FromObjectAndKey(
                NSNumber.FromDouble(((int)style.Stretch - (int)FontStretch.Normal) * .1), CTFontTraitKey.Width);
        using var descriptor = new CTFontDescriptor(attributes);
        var derived = font.WithAttributes((nfloat)style.FontSize, descriptor);
        if (derived is null) return font;
        font.Dispose();
        return derived;
    }

    private readonly record struct NativeLine(CTLine Line, TextLineMetrics Metrics,
        bool RightToLeft, bool UsesDirectionalEllipsis);
}
