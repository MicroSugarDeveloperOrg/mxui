using System.Globalization;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Shared rich paragraph composition over retained native shaped runs.
/// No canvas, font handle or drawing session is retained by the composed layout.</summary>
public sealed class AdvancedTextLayout : TextLayout
{
    private readonly Item[] items;
    private readonly TextLayout sample;
    private TextGeometryMap? geometry;
    private IReadOnlyList<ParagraphFragment>? paragraphFragments;
    private TextGeometryMap Geometry => geometry ??= new TextGeometryMap(Request, Metrics);
    private AdvancedTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics, Item[] items, TextLayout sample)
        : base(request, metrics) { this.items = items; this.sample = sample; }

    // Every run was shaped by the same backend state as the sample.
    protected override bool IsSurfaceCurrent => sample.IsCurrent;

    // The DOM can place selectable source fragments in logical order while using
    // the same visual bounds as the composed paragraph. Markers have no source length.
    internal readonly record struct ParagraphFragment(int Line, int Start, int Length, Rect Bounds,
        bool IsRightToLeft, double LetterSpacing, double HorizontalScale, bool Uppercase,
        FontDescriptor Font, string? Marker, Color? MarkerColor);

    internal IReadOnlyList<ParagraphFragment> GetParagraphFragments()
    {
        ThrowIfDisposed();
        return paragraphFragments ??= items.OrderBy(item => item.Line).ThenBy(item => item.Start)
            .Select(item => new ParagraphFragment(item.Line, item.Start, item.Length,
                new Rect(item.X, item.Y, item.Width, item.Height), (item.Level & 1) != 0,
                item.Space ? (item.Width / item.HorizontalScale - item.Native.Metrics.Lines[0].WidthIncludingTrailingWhitespace) / item.Length : 0,
                item.HorizontalScale, item.Uppercase, item.Native.Request.Style,
                item.Length == 0 ? item.Native.Request.Text : null,
                item.Length == 0 ? item.Colors[0].Color : null))
            .ToArray();
    }

    public static bool RequiresComposition(TextLayoutRequest? request) => request is not null &&
        (request.RichText is not null || request.ParagraphOptions is not null || request.LineSpacing != 0);

    public static AdvancedTextLayout Create(IMultilineTextGeometryContext context, TextLayoutRequest request)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        return CreateFromShaper(context.CreateTextLayout, request);
    }

    /// <summary>Composes a paragraph using the active backend's native layout creator.</summary>
    public static AdvancedTextLayout CreateFromShaper(Func<TextLayoutRequest, TextLayout> create, TextLayoutRequest request)
    {
        if (create is null) throw new ArgumentNullException(nameof(create));
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (request.Text.Length > RichTextDocument.MaximumTextLength)
            throw new ArgumentException("Advanced text exceeds the document budget.", nameof(request));
        var owned = new List<Item>();
        // Track even provisional candidates: a later shaping failure must release
        // accepted-but-unpublished runs as well as committed lines.
        var created = new HashSet<TextLayout>(); var probes = 0;
        TextLayout Native(TextLayoutRequest child)
        {
            if (++probes > 16384) throw new InvalidOperationException("Rich layout exceeds its shaping budget.");
            if (created.Count >= 8192) throw new InvalidOperationException("Rich layout exceeds its native run budget.");
            using var timing = RenderPerformanceDiagnostics.Begin("Text.Layout.RichRun", nameof(AdvancedTextLayout));
            var layout = create(child); created.Add(layout); return layout;
        }
        void ReleaseCandidate(IEnumerable<Item> candidate)
        {
            var values = candidate.ToArray();
            foreach (var item in values) if (item.Inline is null) created.Remove(item.Native);
            Release(values);
        }
        var sample = create(new TextLayoutRequest("Mg", request.Style));
        try
        {
            var styles = new TextRunStyle[request.Text.Length];
            var defaultStyle = new TextRunStyle();
            for (var i = 0; i < styles.Length; i++) styles[i] = defaultStyle;
            var styleOffset = 0;
            var inlineObjects = new Dictionary<int, TextInlineObject>();
            if (request.RichText is { } doc)
                foreach (var run in doc.Runs)
                { if (run.InlineObject is { } ink) inlineObjects.Add(styleOffset, ink.FreezeMetrics()); for (var i = 0; i < run.Text.Length; i++) styles[styleOffset++] = run.Style; }
            var drafts = new List<LineDraft>();
            var metrics = new List<TextLineMetrics>(); var top = 0d; var widest = 0d; var overflow = false; var hiddenTail = false;
            var paragraphStart = 0;
            for (var end = 0; end <= request.Text.Length; end++)
            {
                if (end < request.Text.Length && request.Text[end] is not ('\r' or '\n')) continue;
                var paragraph = request.Text.Substring(paragraphStart, end - paragraphStart);
                var sourceStart = paragraphStart;
                var bidi = new TextBidiLevels(paragraph, request.Direction);
                var breaks = Breaks(paragraph, request.Language, request.ParagraphOptions?.BreakProvider);
                var start = 0;
                do
                {
                    if (request.MaxLines is int maximum && drafts.Count >= maximum || top >= request.Constraint.Height)
                    { overflow = hiddenTail = true; break; }
                    var last = paragraph.Length; var hyphen = false;
                    List<Item>? parts = null;
                    if (request.Wrapping == TextLayoutWrapping.Wrap && !double.IsPositiveInfinity(request.Constraint.Width))
                    {
                        // Probe a short paragraph once before shaping every word prefix.
                        // Bound speculative work; long paragraphs keep the existing break search.
                        if (start == 0 && paragraph.Length <= 256)
                        {
                            var whole = Shape(0, paragraph.Length, false);
                            if (whole.Sum(i => i.Width) <= request.Constraint.Width) parts = whole;
                            else ReleaseCandidate(whole);
                        }
                        if (parts is null)
                        foreach (var candidate in breaks.Where(b => b.Position > start))
                        {
                            var next = Shape(start, candidate.Position - start, candidate.Hyphen);
                            if (next.Sum(i => i.Width) > request.Constraint.Width)
                            { ReleaseCandidate(next); break; }
                            if (parts is not null) ReleaseCandidate(parts);
                            parts = next; last = candidate.Position; hyphen = candidate.Hyphen;
                        }
                        if (parts is null)
                        {
                            var boundaries = StringInfo.ParseCombiningCharacters(paragraph)
                                .Where(p => p > start).Concat(new[] { paragraph.Length }).ToArray();
                            var low = 0; var high = Math.Max(0, boundaries.Length - 1);
                            while (low < high)
                            {
                                var mid = low + (high - low + 1) / 2;
                                var probe = Shape(start, boundaries[mid] - start, false);
                                var fits = probe.Sum(i => i.Width) <= request.Constraint.Width;
                                ReleaseCandidate(probe);
                                if (fits) low = mid; else high = mid - 1;
                            }
                            last = boundaries[low]; parts = Shape(start, last - start, false);
                        }
                    }
                    parts ??= Shape(start, last - start, hyphen);
                    var box = LineBox.Of(parts, sample.Metrics.FirstBaseline, sample.Metrics.Size.Height - sample.Metrics.FirstBaseline, request.Style.FontSize);
                    var ascent = box.Ascent; var descent = box.Descent;
                    // A fixed line height may add leading, but cannot clip inline or shifted ink.
                    var natural = ascent + descent;
                    var height = parts.Any(i => i.Inline is not null || i.Alignment != BaselineAlignment.Baseline)
                        ? Math.Max(request.ResolveLineHeight(natural), natural) : request.ResolveLineHeight(natural);
                    var baseline = Math.Min(height, ascent + Math.Max(0, height - ascent - descent) / 2);
                    // Defer publication until we know whether a later line was hidden.
                    // In particular, MaxLines may hide a different paragraph/font.
                    var sliceStart = start; var sliceLength = last - start;
                    drafts.Add(new LineDraft(parts, sourceStart + start, sliceLength, top, height, baseline, box,
                        bidi.BaseLevel != 0, last < paragraph.Length, () => Ellipsize(sliceStart, sliceLength)));
                    overflow |= top + height > request.Constraint.Height;
                    top += height; start = last;

                    (List<Item> Parts, int Length) Ellipsize(int offset, int length)
                    {
                        var boundaries = StringInfo.ParseCombiningCharacters(paragraph).Concat(new[] { paragraph.Length });
                        var candidates = request.Trimming == TextLayoutTrimming.WordEllipsis
                            ? breaks.Where(b => !b.Hyphen).Select(b => b.Position)
                            : boundaries;
                        var lengths = candidates.Where(p => p > offset && p <= offset + length)
                            .Select(p => TrimSpaces(paragraph, offset, p) - offset).Append(0).Distinct().OrderBy(p => p).ToArray();
                        TextRunStyle MarkerStyle(int count) => length == 0 ? defaultStyle : styles[sourceStart + offset + Math.Max(0, count - 1)];
                        List<Item> Probe(int count)
                        {
                            var result = Shape(offset, count, false);
                            try
                            {
                                var style = MarkerStyle(count);
                                var native = Native(new TextLayoutRequest("…", style.Font ?? request.Style,
                                    direction: bidi.BaseLevel == 0 ? TextLayoutDirection.LeftToRight : TextLayoutDirection.RightToLeft,
                                    language: request.Language));
                                result.Add(new Item(native, sourceStart + offset + count, 0, 0, bidi.BaseLevel, false,
                                    new List<(int, int, Color?)> { (0, 1, style.Color) }, scale: style.HorizontalScale) { Ellipsis = true });
                                return result;
                            }
                            catch (Exception cause) { Cleanup(cause, () => ReleaseCandidate(result)); throw; }
                        }
                        // A change of marker font can reduce its width abruptly. Search
                        // same-font intervals separately instead of assuming the whole
                        // mixed-font prefix has a monotonic width.
                        for (var high = lengths.Length - 1; high >= 0;)
                        {
                            var first = high;
                            while (first > 0 && RichTextDocument.SameTypography(MarkerStyle(lengths[first - 1]), MarkerStyle(lengths[high]))) first--;
                            var full = Probe(lengths[high]);
                            if (full.Sum(i => i.Width) <= request.Constraint.Width) return (full, lengths[high]);
                            ReleaseCandidate(full);
                            List<Item>? best = null; var bestLength = 0;
                            var low = first; var upper = high - 1;
                            while (low <= upper)
                            {
                                var middle = low + (upper - low) / 2; var probe = Probe(lengths[middle]);
                                if (probe.Sum(i => i.Width) <= request.Constraint.Width)
                                {
                                    if (best is not null) ReleaseCandidate(best);
                                    best = probe; bestLength = lengths[middle]; low = middle + 1;
                                }
                                else { ReleaseCandidate(probe); upper = middle - 1; }
                            }
                            if (best is not null) return (best, bestLength);
                            high = first - 1;
                        }
                        // Even the marker cannot fit. Keep a trimmed, empty source range.
                        return (new List<Item>(), 0);
                    }

                    List<Item> Shape(int offset, int length, bool appendHyphen)
                    {
                        var result = new List<Item>();
                        try
                        {
                            var levels = bidi.LineLevels(offset, length);
                            for (var index = offset; index < offset + length;)
                            {
                                var absolute = sourceStart + index; var style = styles[absolute];
                                if (inlineObjects.TryGetValue(absolute, out var inline))
                                {
                                    result.Add(new Item(sample, absolute, 1, 0, levels[index - offset], false,
                                        new List<(int, int, Color?)> { (0, 1, style.Color) }, inline) { Alignment = style.BaselineAlignment }); index++; continue;
                                }
                                // Only justification expands whitespace independently. Splitting
                                // every ordinary word recreated a native shaper/font for each
                                // token, including syntax-coloured code with one unchanged font.
                                var separateSpaces = request.ParagraphOptions?.Justify == true;
                                var level = levels[index - offset]; var space = separateSpaces && paragraph[index] is (' ' or '\t');
                                var elements = StringInfo.ParseCombiningCharacters(paragraph.Substring(index, offset + length - index));
                                bool Reduced(int at) => style.FontVariant == TextRunFontVariant.AllSmallCaps && char.IsLetter(paragraph, at) || style.FontVariant == TextRunFontVariant.SmallCaps && char.IsLower(paragraph, at);
                                var reduce = Reduced(index);
                                var finish = elements.Length > 1 ? index + elements[1] : offset + length;
                                while (finish < offset + length && !inlineObjects.ContainsKey(sourceStart + finish) && levels[finish - offset] == level &&
                                    (!separateSpaces || (paragraph[finish] is ' ' or '\t') == space) && RichTextDocument.SameTypography(styles[sourceStart + finish], style) && Reduced(finish) == reduce)
                                {
                                    var next = Array.BinarySearch(elements, finish - index) + 1;
                                    finish = next < elements.Length ? index + elements[next] : offset + length;
                                }
                                // A style boundary is already a document grapheme boundary. A bidi
                                // level boundary can only occur between Unicode scalar values.
                                var prefix = bidi.Prefix(index);
                                var source = bidi.NativeText.Substring(index, finish - index); int[]? positions = null;
                                if (style.FontVariant != TextRunFontVariant.Normal)
                                {
                                    var culture = CultureInfo.InvariantCulture;
                                    try { if (request.Language is not null) culture = CultureInfo.GetCultureInfo(request.Language); } catch (CultureNotFoundException) { }
                                    var upper = new System.Text.StringBuilder(); positions = new int[source.Length + 1];
                                    foreach (var boundary in StringInfo.ParseCombiningCharacters(source))
                                    {
                                        var element = StringInfo.GetNextTextElement(source, boundary);
                                        for (var j = 0; j < element.Length; j++) positions[boundary + j] = upper.Length;
                                        upper.Append(culture.TextInfo.ToUpper(element)); positions[boundary + element.Length] = upper.Length;
                                    }
                                    source = upper.ToString();
                                }
                                var text = prefix + source; text += TextBidiLevels.CloseControls(text);
                                var font = style.Font ?? request.Style;
                                if (reduce) font = font.Scale(.8);
                                var native = Native(new TextLayoutRequest(text, font,
                                    direction: (level & 1) == 0 ? TextLayoutDirection.LeftToRight : TextLayoutDirection.RightToLeft, language: request.Language));
                                if (native.Metrics.LineCount != 1) { native.Dispose(); throw new NotSupportedException("A rich native run must have one visual line."); }
                                var colors = new List<(int Start, int Length, Color? Color)>();
                                for (var p = absolute; p < sourceStart + finish;)
                                {
                                    var q = p + 1; while (q < sourceStart + finish && styles[q].Color == styles[p].Color) q++;
                                    colors.Add((p - absolute, q - p, styles[p].Color)); p = q;
                                }
                                result.Add(new Item(native, absolute, finish - index, prefix.Length, level, space, colors, scale: style.HorizontalScale, positions: positions)
                                { Alignment = style.BaselineAlignment, Uppercase = style.FontVariant != TextRunFontVariant.Normal });
                                index = finish;
                            }
                            if (appendHyphen)
                            {
                                var style = length > 0 ? styles[sourceStart + offset + length - 1] : defaultStyle;
                                var native = Native(new TextLayoutRequest("-", style.Font ?? request.Style,
                                    direction: (length > 0 ? levels[length - 1] : bidi.BaseLevel) % 2 == 0 ? TextLayoutDirection.LeftToRight : TextLayoutDirection.RightToLeft));
                                result.Add(new Item(native, sourceStart + offset + length, 0, 0, length > 0 ? levels[length - 1] : bidi.BaseLevel, false,
                                    new List<(int, int, Color?)> { (0, 1, style.Color) }, scale: style.HorizontalScale) { Alignment = style.BaselineAlignment });
                            }
                            return result;
                        }
                        catch (Exception cause) { Cleanup(cause, () => ReleaseCandidate(result)); throw; }
                    }
                } while (start < paragraph.Length);
                if (hiddenTail) break;
                if (end < request.Text.Length && request.Text[end] == '\r' && end + 1 < request.Text.Length && request.Text[end + 1] == '\n') end++;
                paragraphStart = end + 1;
            }
            for (var index = 0; index < drafts.Count; index++)
            {
                var line = drafts[index]; var parts = line.Parts;
                var natural = parts.Sum(i => i.Width);
                var trimmed = request.Trimming != TextLayoutTrimming.None &&
                    (natural > request.Constraint.Width || index == drafts.Count - 1 &&
                        (hiddenTail || line.Top + line.Height > request.Constraint.Height));
                overflow |= natural > request.Constraint.Width;
                if (trimmed)
                {
                    var replacement = line.Trim(); ReleaseCandidate(parts);
                    parts = replacement.Parts; line.Length = replacement.Length; natural = parts.Sum(i => i.Width);
                }
                var width = double.IsPositiveInfinity(request.Constraint.Width) ? natural : request.Constraint.Width;
                // Reorder the retained native runs using L2. The synthetic marker is
                // outside all embeddings/isolates at the paragraph's visual end.
                var marker = parts.FirstOrDefault(i => i.Ellipsis);
                if (marker is not null) parts.Remove(marker);
                var maximumLevel = parts.Count == 0 ? 0 : parts.Max(i => (int)i.Level);
                var minimumOdd = parts.Where(i => (i.Level & 1) != 0).Select(i => (int)i.Level).DefaultIfEmpty(maximumLevel + 1).Min();
                for (var level = maximumLevel; level >= minimumOdd; level--)
                    for (var i = 0; i < parts.Count;)
                    {
                        if (parts[i].Level < level) { i++; continue; }
                        var begin = i; while (i < parts.Count && parts[i].Level >= level) i++;
                        parts.Reverse(begin, i - begin);
                    }
                if (marker is not null) parts.Insert(line.Rtl ? 0 : parts.Count, marker);
                // Only the text is aligned. The whitespace at the end of the line reaches beyond it.
                var trailing = trimmed ? 0 : TrailingWidth(parts, request.Text, line.Start, line.Length);
                var textWidth = natural - trailing;
                var spaces = parts.Where(i => i.Space && i.Start > line.Start && i.Start + i.Length < line.Start + line.Length).ToArray();
                if (!trimmed && request.ParagraphOptions?.Justify == true && line.SoftLine && width > textWidth && spaces.Length > 0)
                {
                    var extra = (width - textWidth) / spaces.Length;
                    foreach (var space in spaces) space.Width += extra;
                    textWidth = width; natural = width + trailing;
                }
                var left = request.ParagraphOptions?.PhysicalAlignment is { } physical ?
                    physical == TextLayoutAlignment.Center ? (width - textWidth) / 2 : physical == TextLayoutAlignment.End ? width - textWidth : 0 :
                    request.Alignment == TextLayoutAlignment.Center ? (width - textWidth) / 2 :
                    request.Alignment == TextLayoutAlignment.End ? (line.Rtl ? 0 : width - textWidth) : (line.Rtl ? width - textWidth : 0);
                overflow |= left < 0;
                if (line.Rtl) left -= trailing;
                var x = left;
                foreach (var item in parts)
                {
                    item.X = x; item.Y = line.Top + line.Baseline + line.Box.TopFromBaseline(item);
                    item.Line = index; x += item.Width; owned.Add(item);
                }
                metrics.Add(new TextLineMetrics(line.Start, line.Length, left, line.Top, natural, line.Height, line.Top + line.Baseline, trimmed)
                    .WithLineEnd(request.Text, line.Rtl, trailing));
                widest = Math.Max(widest, Math.Max(width, natural));
            }
            var heightResult = Math.Min(top, request.Constraint.Height);
            return new AdvancedTextLayout(request, new TextLayoutMetrics(new Size(widest, heightResult), metrics, overflow), owned.ToArray(), sample);
        }
        catch (Exception cause) { Cleanup(cause, () => Cleanup(null, created.Select(layout => (Action)layout.Dispose).ToArray()), sample.Dispose); throw; }
    }

    private static IReadOnlyList<TextBreakOpportunity> Breaks(string text, string? language, ITextLineBreakProvider? provider)
    {
        var boundaries = StringInfo.ParseCombiningCharacters(text).Concat(new[] { text.Length }).ToArray();
        var result = new Dictionary<int, bool>();
        foreach (var p in boundaries)
        {
            if (p == 0) continue;
            var previous = text[p - 1];
            if (previous is ' ' or '\t' or '-' or '\u200b') result[p] = false;
            if ((previous == '\uFFFC' || p < text.Length && text[p] == '\uFFFC') &&
                CharUnicodeInfo.GetUnicodeCategory(text, p - 1) is not (UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation) &&
                (p == text.Length || CharUnicodeInfo.GetUnicodeCategory(text, p) is not (UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation) && ",.;:!?，。；：！？".IndexOf(text[p]) < 0))
                if (previous is not ('\u00a0' or '\u2060') && (p == text.Length || text[p] is not ('\u00a0' or '\u2060'))) result[p] = false;
            if (previous == '\u00ad') result[p] = true;
            // Common CJK opportunities; applications may supply a complete tailored
            // language break provider. Do not break around NBSP or before closing punctuation.
            if (p < text.Length && (previous is >= '\u2e80' and <= '\u9fff') &&
                (text[p] is >= '\u2e80' and <= '\u9fff') && CharUnicodeInfo.GetUnicodeCategory(text, p) != UnicodeCategory.ClosePunctuation &&
                CharUnicodeInfo.GetUnicodeCategory(text, p - 1) != UnicodeCategory.OpenPunctuation) result[p] = false;
        }
        if (provider is not null)
        {
            foreach (var value in ProviderBreaks(text, language, provider, boundaries))
                result[value.Position] = value.Hyphen;
        }
        result[text.Length] = false;
        return result.OrderBy(p => p.Key).Select(p => new TextBreakOpportunity(p.Key, p.Value)).ToArray();
    }

    private static IReadOnlyList<TextBreakOpportunity> ProviderBreaks(string text, string? language, ITextLineBreakProvider provider, int[] boundaries)
    {
        var supplied = provider.GetBreaks(text, language) ?? throw new ArgumentException("The break provider returned null.", nameof(provider));
        if (supplied.Count > boundaries.Length) throw new ArgumentException("The break provider exceeded the boundary budget.", nameof(provider));
        foreach (var value in supplied)
            if (value.Position <= 0 || value.Position > text.Length || Array.BinarySearch(boundaries, value.Position) < 0)
                throw new ArgumentException("The break provider split a text element.", nameof(provider));
        return supplied;
    }

    // Native editors reflow as the browser viewport changes. Offer the same
    // dictionary opportunities without adding them to the document's text.
    internal static IReadOnlyList<TextBreakOpportunity> GetParagraphProviderBreaks(string text, ITextLineBreakProvider provider, string? language)
    {
        var breaks = new SortedDictionary<int, bool>();
        var start = 0;
        for (var end = 0; end <= text.Length; end++)
        {
            if (end < text.Length && text[end] is not ('\r' or '\n')) continue;
            var paragraph = text.Substring(start, end - start);
            var boundaries = StringInfo.ParseCombiningCharacters(paragraph).Append(paragraph.Length).ToArray();
            foreach (var opportunity in ProviderBreaks(paragraph, language, provider, boundaries))
                if (opportunity.Position < paragraph.Length) breaks[start + opportunity.Position] = opportunity.Hyphen;
            if (end + 1 < text.Length && text[end] == '\r' && text[end + 1] == '\n') end++;
            start = end + 1;
        }
        return breaks.Select(pair => new TextBreakOpportunity(pair.Key, pair.Value)).ToArray();
    }

    private static int TrimSpaces(string paragraph, int start, int end)
    {
        while (end > start && paragraph[end - 1] is ' ' or '\t' or '\u200b') end--;
        return end;
    }

    /// <summary>The width of a line's trailing whitespace: whole runs, then the end of the run before them.</summary>
    private static double TrailingWidth(IReadOnlyList<Item> parts, string text, int start, int length)
    {
        var first = start + length - TextLineEnd.Whitespace(text, start, length);
        var width = 0d;
        foreach (var item in parts)
        {
            if (item.Length == 0 || item.Start + item.Length <= first) continue;
            if (item.Start >= first) width += item.Width;
            else if (item.Inline is null && item.Native.Metrics.Lines[0] is var native)
                width += (native.WidthIncludingTrailingWhitespace - native.Width) * item.Ratio;
        }
        return width;
    }

    private sealed class LineDraft
    {
        internal readonly List<Item> Parts;
        internal readonly int Start;
        internal int Length;
        internal readonly double Top, Height, Baseline;
        internal readonly LineBox Box;
        internal readonly bool Rtl, SoftLine;
        internal readonly Func<(List<Item> Parts, int Length)> Trim;
        internal LineDraft(List<Item> parts, int start, int length, double top, double height, double baseline, LineBox box,
            bool rtl, bool softLine, Func<(List<Item> Parts, int Length)> trim)
        { Parts = parts; Start = start; Length = length; Top = top; Height = height; Baseline = baseline; Box = box;
            Rtl = rtl; SoftLine = softLine; Trim = trim; }
    }

    /// <summary>A line's extents above and below its baseline, and the text extent TextTop/TextBottom align with.
    /// Baseline-relative runs (Baseline, Superscript, Subscript) define it first; TextTop/TextBottom and then the
    /// line-box alignments (Top, Center, Bottom) only grow it when they do not fit. Without alignments it equals the
    /// tallest baseline-aligned run, as before.</summary>
    private readonly record struct LineBox(double Ascent, double Descent, double TextAscent, double TextDescent, double Em)
    {
        // Superscript raises the baseline by a third of the text block's font size; Subscript lowers it by a fifth.
        private static double Shift(BaselineAlignment alignment, double em)
            => alignment == BaselineAlignment.Superscript ? -em / 3 : alignment == BaselineAlignment.Subscript ? em / 5 : 0;
        private static bool BaselineRelative(BaselineAlignment alignment)
            => alignment is BaselineAlignment.Baseline or BaselineAlignment.Superscript or BaselineAlignment.Subscript;
        internal static LineBox Of(List<Item> parts, double sampleAscent, double sampleDescent, double em)
        {
            double ascent = sampleAscent, descent = sampleDescent, textAscent = sampleAscent, textDescent = sampleDescent;
            foreach (var item in parts)
            {
                if (!BaselineRelative(item.Alignment)) continue;
                var shift = Shift(item.Alignment, em);
                ascent = Math.Max(ascent, item.Baseline - shift); descent = Math.Max(descent, item.Height - item.Baseline + shift);
                if (item.Inline is null && item.Alignment == BaselineAlignment.Baseline)
                { textAscent = Math.Max(textAscent, item.Baseline); textDescent = Math.Max(textDescent, item.Height - item.Baseline); }
            }
            foreach (var item in parts)
                if (item.Alignment == BaselineAlignment.TextTop) descent = Math.Max(descent, item.Height - textAscent);
                else if (item.Alignment == BaselineAlignment.TextBottom) ascent = Math.Max(ascent, item.Height - textDescent);
            foreach (var item in parts)
            {
                if (item.Alignment is not (BaselineAlignment.Top or BaselineAlignment.Center or BaselineAlignment.Bottom)) continue;
                var extra = item.Height - ascent - descent;
                if (extra <= 0) continue;
                if (item.Alignment == BaselineAlignment.Top) descent += extra;
                else if (item.Alignment == BaselineAlignment.Bottom) ascent += extra;
                else { ascent += extra / 2; descent += extra / 2; }
            }
            return new(ascent, descent, textAscent, textDescent, em);
        }
        /// <summary>The item's top relative to the line baseline.</summary>
        internal double TopFromBaseline(Item item) => item.Alignment switch
        {
            BaselineAlignment.Top => -Ascent,
            BaselineAlignment.Bottom => Descent - item.Height,
            BaselineAlignment.Center => (Descent - Ascent) / 2 - item.Height / 2,
            BaselineAlignment.TextTop => -TextAscent,
            BaselineAlignment.TextBottom => TextDescent - item.Height,
            _ => -item.Baseline + Shift(item.Alignment, Em),
        };
    }

    private sealed class Item
    {
        internal TextLayout Native { get; }
        internal readonly TextInlineObject? Inline;
        internal double Baseline => Inline?.Baseline ?? Native.Metrics.FirstBaseline;
        internal double Height => Inline?.Size.Height ?? Native.Metrics.Lines[0].Height;
        internal int Start, Length, Prefix, Line;
        internal BaselineAlignment Alignment;
        internal sbyte Level;
        internal bool Space, Ellipsis, Uppercase;
        internal readonly double HorizontalScale;
        internal double X, Y, Width;
        internal IReadOnlyList<(int Start, int Length, Color? Color)> Colors;
        internal Item(TextLayout native, int start, int length, int prefix, sbyte level, bool space,
            IReadOnlyList<(int Start, int Length, Color? Color)> colors, TextInlineObject? inline = null, double scale = 1, int[]? positions = null)
        { Native = native; Start = start; Length = length; Prefix = prefix; Level = level; Space = space;
            Inline = inline; Colors = colors; Positions = positions; HorizontalScale = scale;
            Width = inline?.Size.Width ?? native.Metrics.Lines[0].WidthIncludingTrailingWhitespace * scale; }
        private readonly int[]? Positions;
        internal int NativePosition(int source) => Prefix + (Positions is null ? source : Positions[source]);
        internal int SourcePosition(int native) { native -= Prefix; if (Positions is null) return Math.Max(0, Math.Min(Length, native)); var i = Array.BinarySearch(Positions, native); if (i < 0) i = Math.Max(0, ~i - 1); while (i > 0 && Positions[i - 1] == Positions[i]) i--; return Math.Min(Length, i); }
        internal double Ratio => Native.Metrics.Lines[0].WidthIncludingTrailingWhitespace > 0 ? Width / Native.Metrics.Lines[0].WidthIncludingTrailingWhitespace : 1;
        internal double TranslateX(double x) => X + (x - Native.Metrics.Lines[0].OuterLeft) * Ratio;
    }
    private void Validate(IMultilineTextGeometryContext context)
    { ThrowIfDisposed(); context.GetCaretBounds(sample, 0); }

    /// <summary>Stroke the native shaped fragments of a rich/justified layout, retaining its actual bidi geometry.</summary>
    public void Stroke(ITextStrokeDrawingContext context, Point origin, Color color, DrawingStrokeStyle style)
    {
        if (context is not IMultilineTextGeometryContext geometry) throw new NotSupportedException("Rich text stroke requires multiline geometry.");
        Validate(geometry); _ = DrawingTextStroke.Padding(style);
        if (double.IsNaN(origin.X) || double.IsInfinity(origin.X) || double.IsNaN(origin.Y) || double.IsInfinity(origin.Y)) throw new ArgumentOutOfRangeException(nameof(origin));
        foreach (var item in items)
        {
            if (item.Inline is not null) throw new NotSupportedException("Inline objects do not expose glyph stroke geometry.");
            if (item.Space) continue;
            using var state = item.Ratio != 1 ? context.Save() : null;
            if (state is not null) context.ConcatTransform(DrawingTransform.Translation(origin.X + item.X, origin.Y + item.Y).Concat(DrawingTransform.Scaling(item.Ratio, 1)));
            context.StrokeTextLayout(item.Native, state is null ? new Point(origin.X + item.X - item.Native.Metrics.Lines[0].OuterLeft, origin.Y + item.Y) : new Point(-item.Native.Metrics.Lines[0].OuterLeft, 0), color, style);
        }
    }

    public void Draw(IMultilineTextGeometryContext context, Point origin, Color foreground)
        =>DrawInk(context,origin,foreground,0);
    internal void DrawInheritedInk(IMultilineTextGeometryContext context,Point origin) =>DrawInk(context,origin,Colors.White,1);
    public void DrawExplicitInk(IMultilineTextGeometryContext context,Point origin,Color fallback) =>DrawInk(context,origin,fallback,2);
    // Reuse the original shaping, positions and transforms. Inline objects already painted by Draw are not glyphs.
    internal void DrawSelectionInk(IMultilineTextGeometryContext context, Point origin, Color foreground)
        => DrawInk(context, origin, foreground, 3);
    // Select the ink before rasterization. Painting the same glyph twice lets its
    // original run color show through the partially covered edge pixels.
    internal void DrawWithSelection(IMultilineTextGeometryContext context, Color foreground,
        Input.TextSelection selection, Color selected)
        => DrawInk(context, Point.Zero, foreground, 0, selection: selection, selected: selected);

    internal void DrawLine(IMultilineTextGeometryContext context, Point origin, Color foreground, int index)
        => DrawInk(context, origin, foreground, 0, index);

    private void DrawInk(IMultilineTextGeometryContext context,Point origin,Color foreground,int mode, int line = -1,
        Input.TextSelection selection = default, Color selected = default)
    {
        if (line < 0) Validate(context);
        else VerifyGeometryAccess();
        if (double.IsNaN(origin.X) || double.IsInfinity(origin.X) || double.IsNaN(origin.Y) || double.IsInfinity(origin.Y))
            throw new ArgumentOutOfRangeException(nameof(origin));
        var constrained = !double.IsPositiveInfinity(Request.Constraint.Width) || !double.IsPositiveInfinity(Request.Constraint.Height);
        using var layoutState = constrained ? context.Save() : null;
        if (constrained) context.ClipRectangle(new Rect(origin.X, origin.Y,
            double.IsPositiveInfinity(Request.Constraint.Width) ? Metrics.Size.Width : Request.Constraint.Width,
            double.IsPositiveInfinity(Request.Constraint.Height) ? Metrics.Size.Height : Request.Constraint.Height));
        // Items are already in visual order within each line, including the
        // zero-length hyphen. Locate only this line, even in a long paragraph.
        int start = 0, end = items.Length;
        while (line >= 0 && start < end)
        {
            int mid = start + (end - start) / 2;
            if (items[mid].Line < line) start = mid + 1;
            else end = mid;
        }
        for (int i = start; i < items.Length; i++)
        {
            var item = items[i];
            if (line >= 0 && item.Line != line) break;
            if (item.Inline is { } ink) { if(mode is not (1 or 3))ink.Draw(context, new(origin.X + item.X, origin.Y + item.Y), item.Colors[0].Color ?? foreground); continue; }
            if (item.Space) continue;
            // Native runs belong to the measuring provider. Recreate only this
            // run in the destination session, retaining direction, level controls,
            // inserted glyphs, justification offsets and inline metrics.
            using var local = line >= 0 ? context.CreateTextLayout(item.Native.Request) : null;
            var native = local ?? item.Native;
            using var scaled = item.Ratio != 1 ? context.Save() : null;
            if (scaled is not null) context.ConcatTransform(DrawingTransform.Translation(origin.X + item.X, origin.Y + item.Y).Concat(DrawingTransform.Scaling(item.Ratio, 1)));
            var at = scaled is null ? new Point(origin.X + item.X - native.Metrics.Lines[0].OuterLeft, origin.Y + item.Y) : new Point(-native.Metrics.Lines[0].OuterLeft, 0);
            if (mode == 3) { context.DrawTextLayout(native, at, foreground); continue; }
            var first = Math.Max(0, selection.Start - item.Start);
            var last = Math.Min(item.Length, selection.End - item.Start);
            if (first < last)
            {
                if (first == 0 && last == item.Length)
                {
                    context.DrawTextLayout(native, at, selected);
                    continue;
                }
                PaintRange(first, last, selected);
                foreach (var part in item.Colors)
                {
                    var endPosition = part.Start + part.Length;
                    PaintRange(part.Start, Math.Min(first, endPosition), part.Color ?? foreground);
                    PaintRange(Math.Max(last, part.Start), endPosition, part.Color ?? foreground);
                }
                continue;
            }
            if (item.Colors.Count == 1)
            { var explicitColor=item.Colors[0].Color;if(mode!=0&&(mode==1)==explicitColor.HasValue)continue;context.DrawTextLayout(native,at,explicitColor??foreground);continue; }
            foreach (var color in item.Colors)
            {
                if(mode!=0&&(mode==1)==color.Color.HasValue)continue;
                PaintRange(color.Start, color.Start + color.Length, color.Color ?? foreground);
            }

            void PaintRange(int from, int to, Color inkColor)
            {
                if (to <= from) return;
                var offset = item.NativePosition(from);
                foreach (var rect in context.GetTextRangeBounds(native, offset, item.NativePosition(to) - offset))
                {
                    using var state = context.Save();
                    context.ClipRectangle(new Rect(at.X + rect.X, scaled is null ? origin.Y + Metrics.Lines[item.Line].Top : Metrics.Lines[item.Line].Top - item.Y, rect.Width, Metrics.Lines[item.Line].Height));
                    context.DrawTextLayout(native, at, inkColor);
                }
            }
        }
    }
    private static ITextGeometry Detached(TextLayout layout) =>
        layout.TryGetGeometry(out var result) ? result! : throw new NotSupportedException();

    protected override ITextGeometry? CreateGeometryCore()
    {
        try
        {
            _ = Geometry;
            return items.All(i => i.Inline is not null || i.Native.TryGetGeometry(out _))
                ? new RichGeometry(this) : null;
        }
        catch (NotSupportedException) { return null; }
    }

    private sealed class RichGeometry(AdvancedTextLayout layout) : ITextGeometry
    {
        public Rect HitTestTextPosition(TextCaretPosition position) => layout.GetCaretBoundsCore(null, position);
        public TextHitTestResult HitTestPoint(Point point) => layout.HitTestTextCore(null, point);
        public IReadOnlyList<Rect> HitTestTextRange(int start, int length) =>
            layout.GetTextRangeBoundsCore(null, start, length).OrderBy(r => r.Y).ThenBy(r => r.X).ToArray();
    }

    public Rect GetCaretBounds(IMultilineTextGeometryContext context, TextCaretPosition position)
    {
        Validate(context); return GetCaretBoundsCore(context, position);
    }
    private Rect GetCaretBoundsCore(IMultilineTextGeometryContext? context, TextCaretPosition position)
    {
        var index = Geometry.LineFor(position);
        if (index < 0) return new Rect(0, 0, 1, Request.ResolveLineHeight(sample.Metrics.Size.Height));
        var line = Metrics.Lines[index];
        var candidates = items.Where(i => i.Line == index && i.Length > 0 && position.TextPosition >= i.Start && position.TextPosition <= i.Start + i.Length);
        var item = position.Affinity == TextCaretAffinity.Upstream
            ? candidates.FirstOrDefault(i => position.TextPosition > i.Start) ?? candidates.FirstOrDefault()
            : candidates.FirstOrDefault(i => position.TextPosition < i.Start + i.Length) ?? candidates.FirstOrDefault();
        if (item is null) return new Rect(line.Left, line.Top, 1, line.Height);
        if (item.Inline is not null) return new(item.X + (((position.TextPosition > item.Start) != ((item.Level & 1) != 0)) ? item.Width : 0), line.Top, 1, line.Height);
        var local = new TextCaretPosition(item.NativePosition(position.TextPosition - item.Start), position.Affinity);
        var native = context is null ? Detached(item.Native).HitTestTextPosition(local) : context.GetCaretBounds(item.Native, local);
        return new Rect(item.TranslateX(native.X), line.Top, 1, line.Height);
    }
    public TextHitTestResult HitTestText(IMultilineTextGeometryContext context, Point point)
    {
        Validate(context); return HitTestTextCore(context, point);
    }
    private TextHitTestResult HitTestTextCore(IMultilineTextGeometryContext? context, Point point)
    {
        var index = Geometry.LineAt(point);
        if (index < 0) return new(new TextCaretPosition(0), -1, false);
        var line = Metrics.Lines[index];
        var item = items.Where(i => i.Line == index && i.Length > 0).OrderBy(i =>
            Math.Max(0, Math.Max(i.X - point.X, point.X - i.X - i.Width))).FirstOrDefault();
        if (item is null) return new(new TextCaretPosition(line.TextStart), index, false);
        if (item.Inline is not null)
        {
            var end = (point.X >= item.X + item.Width / 2) != ((item.Level & 1) != 0);
            return new(new(item.Start + (end ? 1 : 0), end ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream), index, Geometry.IsInside(point, index));
        }
        var local = new Point((point.X - item.X) / item.Ratio + item.Native.Metrics.Lines[0].OuterLeft,
            item.Native.Metrics.Lines[0].Height / 2);
        var hit = context is null ? Detached(item.Native).HitTestPoint(local) : context.HitTestText(item.Native, local);
        var position = Geometry.Snap(item.Start + item.SourcePosition(hit.Position.TextPosition), hit.Position.Affinity, index);
        return new(position, index, Geometry.IsInside(point, index));
    }
    public IReadOnlyList<Rect> GetTextRangeBounds(IMultilineTextGeometryContext context, int start, int length)
    {
        Validate(context); return GetTextRangeBoundsCore(context, start, length);
    }
    internal IReadOnlyList<Rect> GetDecorationRangeBounds(ITextRangeGeometryContext context, int start, int length)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        ThrowIfDisposed();
        context.GetCaretBounds(sample, 0);
        if (start < 0 || length < 0 || start > Request.Text.Length - length)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (length == 0) return Array.Empty<Rect>();
        var end = start + length;
        var result = new List<Rect>();
        for (var lineIndex = 0; lineIndex < Metrics.LineCount; lineIndex++)
        {
            var line = Metrics.Lines[lineIndex];
            if (line.Top + line.Height > Metrics.Size.Height + 0.001) continue;
            var spans = new List<(double Left, double Right)>();
            foreach (var item in items)
            {
                if (item.Line != lineIndex || item.Ellipsis || item.Length <= 0) continue;
                var first = Math.Max(start, item.Start);
                var last = Math.Min(end, item.Start + item.Length);
                if (last <= first) continue;
                if (item.Inline is not null)
                {
                    if (item.Width > 0) spans.Add((item.X, item.X + item.Width));
                    continue;
                }
                var offset = item.NativePosition(first - item.Start);
                var count = item.NativePosition(last - item.Start) - offset;
                if (count <= 0) continue;
                foreach (var rect in context.GetTextRangeBounds(item.Native, offset, count))
                {
                    var left = item.TranslateX(rect.X);
                    var width = rect.Width * item.Ratio;
                    if (width > 0) spans.Add((left, left + width));
                }
            }
            if (spans.Count == 0) continue;
            spans.Sort(static (a, b) => a.Left.CompareTo(b.Left));
            var mergedLeft = spans[0].Left;
            var mergedRight = spans[0].Right;
            for (var i = 1; i < spans.Count; i++)
            {
                if (spans[i].Left <= mergedRight + 0.001)
                    mergedRight = Math.Max(mergedRight, spans[i].Right);
                else
                {
                    result.Add(new Rect(mergedLeft, line.Top, mergedRight - mergedLeft, line.Height));
                    mergedLeft = spans[i].Left;
                    mergedRight = spans[i].Right;
                }
            }
            result.Add(new Rect(mergedLeft, line.Top, mergedRight - mergedLeft, line.Height));
        }
        return result.AsReadOnly();
    }
    private IReadOnlyList<Rect> GetTextRangeBoundsCore(IMultilineTextGeometryContext? context, int start, int length)
    {
        Geometry.ValidateRange(start, length);
        var result = new List<Rect>();
        foreach (var item in items)
        {
            var first = Math.Max(start, item.Start); var last = Math.Min(start + length, item.Start + item.Length);
            if (last <= first) continue;
            if (item.Inline is not null) { var line = Metrics.Lines[item.Line]; result.Add(new(item.X, line.Top, item.Width, line.Height)); continue; }
            var offset = item.NativePosition(first - item.Start);
            var count = item.NativePosition(last - item.Start) - offset;
            var boxes = context is null ? Detached(item.Native).HitTestTextRange(offset, count)
                : context.GetTextRangeBounds(item.Native, offset, count);
            foreach (var rect in boxes)
            {
                var line = Metrics.Lines[item.Line];
                result.Add(new Rect(item.TranslateX(rect.X), line.Top, rect.Width * item.Ratio, line.Height));
            }
        }
        return result.AsReadOnly();
    }
    private static void Release(IEnumerable<Item> items)
        => Cleanup(null, items.Where(item => item.Inline is null).Select(item => (Action)item.Native.Dispose).ToArray());
    protected override void DisposeCore() => Cleanup(null, () => Release(items), sample.Dispose);
    private static void Cleanup(Exception? cause, params Action[] steps)
    {
        var failure = cause is null ? null : System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause);
        foreach (var step in steps)
            try { step(); } catch (Exception error) { failure ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error); }
        failure?.Throw();
    }
}
