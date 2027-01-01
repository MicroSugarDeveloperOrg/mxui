using MicroSugar.Mxui.Typography;
using TerraFX.Interop.DirectX;
using System.Globalization;

using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;
using DrawingDirection = MicroSugar.Mxui.Rendering.TextLayoutDirection;

namespace MicroSugar.Mxui.Rendering.Direct2D;

internal readonly record struct DirectWriteTextLine(DirectWriteNativeLayout Layout, int TextStart, int TextLength,
    double Top, bool RightToLeft, bool UsesDirectionalEllipsis, bool IsTrimmed = false);

internal sealed unsafe class DirectWriteTextLayout : TextLayout
{
    private DirectWriteTextLine[] _lines;
    private readonly D2DDevice _device;
    private readonly int _threadId;
    private Func<long?>? _currentGeneration;

    internal DirectWriteTextLayout BindGeometry(TextLayoutScope scope)
    {
        _currentGeneration = scope.CurrentGeneration;
        Scope = scope;
        return this;
    }

    protected override ITextGeometry? CreateGeometryCore() =>
        _currentGeneration is null ? null : new GeometryView(this);

    protected override void ValidateGeometryGeneration()
    {
        if (_currentGeneration is { } current && current() != _generation)
            throw new InvalidOperationException("The layout surface is no longer current.");
    }

    private sealed class GeometryView(DirectWriteTextLayout layout) : ITextGeometry
    {
        public TextHitTestResult HitTestPoint(MicroSugar.Mxui.Point point)
        {
            return layout.HitTestText(layout._device, layout._owner, layout._generation, point);
        }
        public Rect HitTestTextPosition(TextCaretPosition position)
        {
            return layout.GetCaretBounds(layout._device, layout._owner, layout._generation, position);
        }
        public IReadOnlyList<Rect> HitTestTextRange(int start, int length)
        {
            return layout.GetTextRangeBounds(layout._device, layout._owner, layout._generation, start, length);
        }
    }

    private readonly object _owner;
    private readonly long _generation;
    private FontAssetFile? _fontFile;

    private DirectWriteTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics, DirectWriteTextLine[] lines,
        D2DDevice device, int threadId, object owner, long generation, FontAssetFile? fontFile = null) : base(request, metrics)
    {
        _lines = lines;
        _device = device;
        _threadId = threadId;
        _owner = owner;
        _generation = generation;
        _fontFile = fontFile;
    }

    internal static DirectWriteTextLayout Create(D2DDevice device, TextLayoutRequest request,
        object owner, long generation, FormatPool? formats = null)
    {
        var threadId = Environment.CurrentManagedThreadId;
        if (request.Text.Length == 0)
            return new DirectWriteTextLayout(request,
                new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>()), Array.Empty<DirectWriteTextLine>(),
                device, threadId, owner, generation);
        var lines = new List<DirectWriteTextLine>();
        try
        {
            var selection = DirectWriteFonts.Select(device,request.Style);
            var metrics = TryBuildSingleLine(device, request, lines, formats) ?? BuildLines(device, request, lines, formats);
            return new DirectWriteTextLayout(request, metrics, lines.ToArray(), device, threadId, owner, generation, selection.File);
        }
        catch
        {
            foreach (var line in lines) line.Layout.Dispose();
            throw;
        }
    }

    internal void DrawTo(D2DDrawing drawing, D2DDevice device, object owner,
        long generation, Point origin, DrawingColor color, DrawingStrokeStyle? stroke = null)
    {
        ValidateContext(device, owner, generation);
        foreach (var line in _lines)
        {
            var point = new D2D_POINT_2F { x=ToFloat(origin.X), y=ToFloat(origin.Y + line.Top) };
            if(stroke is null) drawing.Native->DrawTextLayout(point,line.Layout.Native,drawing.Solid(color),D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT);
            else
            {
                using var geometry = DirectWriteOutline.Create(device,line.Layout.Native);
                var old = drawing.Transform;
                try { drawing.Transform = System.Numerics.Matrix3x2.CreateTranslation(point.x,point.y)*old; drawing.DrawGeometry(geometry,color,ToFloat(stroke.Width),stroke); }
                finally { drawing.Transform=old; }
            }
        }
    }

    private TextGeometryMap? _geometry;
    private TextGeometryMap Geometry => _geometry ??= new TextGeometryMap(Request, Metrics);

    internal Rect GetCaretBounds(D2DDevice device, object owner, long generation, int textPosition)
        => GetCaretBounds(device, owner, generation, new TextCaretPosition(textPosition));

    internal Rect GetCaretBounds(D2DDevice device, object owner, long generation, TextCaretPosition position)
    {
        ValidateContext(device, owner, generation);
        var index = Geometry.LineFor(position);
        if (index < 0) return new Rect(0, 0, 1, Request.LineHeight ?? Request.Style.FontSize);
        var line = _lines[index];
        var metrics = Metrics.Lines[index];
        if (line.TextLength == 0) return new Rect(metrics.Left, metrics.Top, 1, metrics.Height);
        var local = position.TextPosition - line.TextStart;
        var trailing = local == line.TextLength || position.Affinity == TextCaretAffinity.Upstream && local > 0;
        var location = line.Layout.GetCaretPosition(trailing ? local - 1 : local, trailing);
        return new Rect(location.X, metrics.Top, 1, metrics.Height);
    }

    internal int HitTestTextPosition(D2DDevice device, object owner, long generation, Point point)
        => HitTestText(device, owner, generation, point).Position.TextPosition;

    internal TextHitTestResult HitTestText(D2DDevice device, object owner, long generation, Point point)
    {
        ValidateContext(device, owner, generation);
        var index = Geometry.LineAt(point);
        if (index < 0) return new TextHitTestResult(new TextCaretPosition(0), -1, false);
        var line = _lines[index];
        var metrics = Metrics.Lines[index];
        if (line.TextLength == 0)
            return new TextHitTestResult(new TextCaretPosition(line.TextStart), index, false);
        // Choose the visual line before querying its own native text runs. An
        // outside point still yields the nearest caret; do not scan logical
        // positions as though their X coordinates were monotonic in bidi text.
        var x = Math.Clamp(point.X, metrics.OuterLeft - 1,
            metrics.OuterLeft + metrics.WidthIncludingTrailingWhitespace + 1);
        line.Layout.HitTest((float)Math.Clamp(x, -float.MaxValue, float.MaxValue),
            (float)(metrics.Height / 2), out var region, out var trailing);
        var affinity = trailing ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream;
        var position = Geometry.Snap(line.TextStart + region.CharacterIndex +
            (trailing ? region.CharacterCount : 0), affinity, index);
        return new TextHitTestResult(position, index, Geometry.IsInside(point, index));
    }

    internal IReadOnlyList<Rect> GetTextRangeBounds(D2DDevice device, object owner,
        long generation, int start, int length)
    {
        ValidateContext(device, owner, generation);
        Geometry.ValidateRange(start, length);
        if (length == 0) return Array.Empty<Rect>();
        var result = new List<Rect>();
        foreach (var line in _lines)
        {
            var first = Math.Max(start, line.TextStart);
            var end = Math.Min(start + length, line.TextStart + line.TextLength);
            if (first >= end) continue; // Paragraph separators have no glyph rectangle.
            foreach (var region in line.Layout.GetCharacterRegions(first - line.TextStart, end - first))
            {
                var bounds = region.LayoutBounds;
                var rect = new Rect(bounds.X, line.Top + bounds.Y, bounds.Width, bounds.Height);
                if (!rect.IsEmpty) result.Add(rect);
            }
        }
        return result.ToArray();
    }

    internal void ValidateContext(D2DDevice device, object owner, long generation)
    {
        CheckThread(_threadId);
        ThrowIfDisposed();
        if (!ReferenceEquals(device, _device) || !ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
    }

    protected override void DisposeCore()
    {
        CheckThread(_threadId);
        foreach (var line in _lines) line.Layout.Dispose();
        _lines = Array.Empty<DirectWriteTextLine>();
        GC.KeepAlive(_fontFile);
        _fontFile = null;
        _geometry = null;
    }

    internal IReadOnlyList<bool> ResolvedRightToLeft => _lines.Select(x => x.RightToLeft).ToArray();
    internal IReadOnlyList<bool> UsesDirectionalEllipsis => _lines.Select(x => x.UsesDirectionalEllipsis).ToArray();

    private readonly record struct RawLine(string Text, int Start, int Length, bool RightToLeft,
        float NaturalHeight, float NaturalBaseline);
    private readonly record struct Paragraph(string Text, int Start, bool RightToLeft);

    // The common label/button case already has its final native line. Retain it
    // instead of creating separate baseline, wrapping, width and visible probes.
    // Keep complex wrapping, explicit line spacing and ellipsis on the full path.
    private static TextLayoutMetrics? TryBuildSingleLine(D2DDevice device, TextLayoutRequest request,
        List<DirectWriteTextLine> nativeResult, FormatPool? formats)
    {
        if (request.Wrapping != TextLayoutWrapping.NoWrap || request.LineHeight is not null ||
            !double.IsFinite(request.Constraint.Width) || request.Text.IndexOfAny(['\r', '\n']) >= 0)
            return null;
        var rtl = ResolveRightToLeft(request.Text, request.Direction);
        using var formatLease = CreateFormat(device,request, rtl, TextLayoutWrapping.NoWrap, formats);
        var format = formatLease.Format;
        DirectWriteNativeLayout? layout = new(device, request.Text, format,
            Constraint(request.Constraint.Width), float.MaxValue);
        try
        {
            var nativeLines = layout.LineMetrics;
            if (nativeLines.Length != 1) return null;
            var line = nativeLines[0];
            var (left, width, exceedsWidth) = LineBounds(layout, request.Constraint.Width, request.Alignment, rtl);
            if (line.Height <= 0 || line.Height > request.Constraint.Height ||
                exceedsWidth || line.IsTrimmed)
                return null;
            var metrics = new TextLayoutMetrics(new Size(request.Constraint.Width, line.Height),
                new[] { new TextLineMetrics(0, request.Text.Length, left, 0, width,
                    line.Height, line.Baseline, false).WithLineEnd(request.Text, rtl,
                        TrailingWidth(layout, request.Text, 0, request.Text.Length)) }, false);
            nativeResult.Add(new DirectWriteTextLine(layout, 0, request.Text.Length, 0, rtl, false));
            layout = null;
            return metrics;
        }
        finally { layout?.Dispose(); }
    }

    private static TextLayoutMetrics BuildLines(D2DDevice device, TextLayoutRequest request,
        List<DirectWriteTextLine> nativeResult, FormatPool? formats)
    {
        var raw = new List<RawLine>();
        foreach (var paragraph in SplitParagraphs(request.Text, request.Direction))
        {
            using var formatLease = CreateFormat(device,request, paragraph.RightToLeft, request.Wrapping, formats);
            var format = formatLease.Format;
            float naturalHeight;
            float naturalBaseline;
            using (var probe = new DirectWriteNativeLayout(device, paragraph.Text, format,
                Constraint(request.Constraint.Width), float.MaxValue))
            {
                var first = probe.LineMetrics.FirstOrDefault();
                naturalHeight = first.Height > 0 ? first.Height : ToFloat(request.Style.FontSize);
                naturalBaseline = first.Baseline > 0 ? first.Baseline : naturalHeight * 0.8f;
            }
            ApplyLineHeight(format, request.LineHeight, naturalHeight, naturalBaseline);
            using var layout = new DirectWriteNativeLayout(device, paragraph.Text, format,
                Constraint(request.Constraint.Width), float.MaxValue);
            var nativeLines = layout.LineMetrics;
            if (nativeLines.Length == 0)
            {
                raw.Add(new RawLine(string.Empty, paragraph.Start, 0, paragraph.RightToLeft,
                    naturalHeight, naturalBaseline));
                continue;
            }
            var offset = 0;
            foreach (var line in nativeLines)
            {
                var length = Math.Clamp(line.CharacterCount, 0, paragraph.Text.Length - offset);
                var height = line.Height > 0 ? line.Height : ToFloat(request.Style.FontSize);
                var baseline = line.Baseline > 0 ? line.Baseline : height * 0.8f;
                raw.Add(new RawLine(paragraph.Text.Substring(offset, length), paragraph.Start + offset,
                    length, paragraph.RightToLeft, height, baseline));
                offset += length;
            }
        }

        var visibleCount = Math.Min(raw.Count, request.MaxLines ?? int.MaxValue);
        // Accumulate native FLOAT heights in the same precision as the public line bounds.
        double usedHeight = 0;
        for (var i = 0; i < visibleCount; i++)
        {
            var height = request.LineHeight is null ? raw[i].NaturalHeight : ToFloat(request.LineHeight.Value);
            if (usedHeight + height > request.Constraint.Height) { visibleCount = i; break; }
            usedHeight += height;
        }

        var overflow = visibleCount < raw.Count;
        double top = 0;
        var metricsResult = new List<TextLineMetrics>(visibleCount);
        for (var i = 0; i < visibleCount; i++)
        {
            var source = raw[i];
            var height = request.LineHeight is null ? source.NaturalHeight : ToFloat(request.LineHeight.Value);
            var baseline = request.LineHeight is null ? source.NaturalBaseline :
                Math.Clamp(source.NaturalBaseline + (height - source.NaturalHeight) / 2f, 0, height);
            var nativeLine = CreateVisibleLine(device, request, source, i == visibleCount - 1 && overflow, height, formats);
            nativeResult.Add(nativeLine with { Top = top });
            var nativeMetrics = nativeLine.Layout.LineMetrics.FirstOrDefault();
            var trimmed = nativeLine.IsTrimmed || nativeLine.UsesDirectionalEllipsis || nativeMetrics.IsTrimmed;
            var (left, width, exceedsWidth) = LineBounds(nativeLine.Layout, request.Constraint.Width,
                request.Alignment, source.RightToLeft);
            overflow |= exceedsWidth;
            metricsResult.Add(new TextLineMetrics(source.Start, nativeLine.TextLength, left, top, width,
                height, top + baseline, trimmed).WithLineEnd(request.Text, source.RightToLeft, trimmed ? 0 :
                    TrailingWidth(nativeLine.Layout, request.Text, source.Start, nativeLine.TextLength)));
            overflow |= trimmed;
            top += height;
        }

        var resultWidth = double.IsPositiveInfinity(request.Constraint.Width)
            ? metricsResult.Select(x => x.OuterLeft + x.WidthIncludingTrailingWhitespace).DefaultIfEmpty().Max() : request.Constraint.Width;
        var resultHeight = double.IsPositiveInfinity(request.Constraint.Height)
            ? top : Math.Min(request.Constraint.Height, top);
        return new TextLayoutMetrics(new Size(Math.Max(0, resultWidth), Math.Max(0, resultHeight)),
            metricsResult, overflow);
    }

    private static DirectWriteTextLine CreateVisibleLine(D2DDevice device, TextLayoutRequest request,
        RawLine source, bool hiddenAfter, float lineHeight, FormatPool? formats)
    {
        var text = source.Text;
        var visibleLength = source.Length;
        var directionalEllipsis = false;
        var isTrimmed = false;
        if (request.Trimming != TextLayoutTrimming.None)
        {
            using var measureLease = CreateFormat(device,request, source.RightToLeft, TextLayoutWrapping.NoWrap, formats);
            var measureFormat = measureLease.Format;
            var widthOverflow = !double.IsPositiveInfinity(request.Constraint.Width) &&
                MeasureWidth(device, text, measureFormat) > request.Constraint.Width;
            if (widthOverflow || hiddenAfter)
            {
                (text, visibleLength) = Ellipsize(device, source.Text, request.Constraint.Width,
                    request.Trimming, source.RightToLeft, measureFormat);
                isTrimmed = !double.IsPositiveInfinity(request.Constraint.Width);
                directionalEllipsis = source.RightToLeft && text.Contains("\u200f…", StringComparison.Ordinal);
            }
        }
        var formatLease = CreateFormat(device,request, source.RightToLeft, TextLayoutWrapping.NoWrap, formats);
        var format = formatLease.Format;
        try
        {
            ApplyLineHeight(format, request.LineHeight, source.NaturalHeight, source.NaturalBaseline);
            // An unconstrained paragraph still needs a finite native alignment
            // box. RTL/Center/End at float.MaxValue loses individual glyph edges
            // to floating-point precision and collapses caret coordinates.
            var width = double.IsPositiveInfinity(request.Constraint.Width)
                ? ToFloat(Math.Max(0.001, MeasureWidth(device, text, format))) : Constraint(request.Constraint.Width);
            var layout = new DirectWriteNativeLayout(device, text, format, width, lineHeight);
            return new DirectWriteTextLine(layout, source.Start, visibleLength, 0,
                source.RightToLeft, directionalEllipsis, isTrimmed);
        }
        finally { formatLease.Dispose(); }
    }

    private static (string Text, int VisibleLength) Ellipsize(D2DDevice device, string text,
        double maxWidth, TextLayoutTrimming trimming, bool rtl, DirectWriteFormat format)
    {
        if (double.IsPositiveInfinity(maxWidth)) return (text, text.Length);
        var suffix = rtl ? "\u200f…" : "\u200e…";
        if (MeasureWidth(device, suffix, format) > maxWidth) return (string.Empty, 0);
        var boundaries = trimming == TextLayoutTrimming.WordEllipsis
            ? WordBoundaries(text) : StringInfo.ParseCombiningCharacters(text);
        for (var i = boundaries.Length; i >= 0; i--)
        {
            var length = i == boundaries.Length ? text.Length : boundaries[i];
            var candidate = text[..length].TrimEnd();
            if (MeasureWidth(device, candidate + suffix, format) <= maxWidth)
                return (candidate + suffix, candidate.Length);
        }
        return (suffix, 0);
    }

    private static int[] WordBoundaries(string text)
    {
        var result = new List<int> { 0 };
        var whitespace = true;
        for (var i = 0; i < text.Length; i++)
        {
            var current = char.IsWhiteSpace(text, i);
            if (whitespace && !current) result.Add(i);
            whitespace = current;
        }
        return result.Distinct().Order().ToArray();
    }

    private static double MeasureWidth(D2DDevice device, string text, DirectWriteFormat format)
    {
        if (text.Length == 0) return 0;
        using var layout = new DirectWriteNativeLayout(device, text, format, float.MaxValue, float.MaxValue);
        // Cluster advances are native shaping results and retain whitespace;
        // unlike rectangle subtraction they do not lose precision at huge X.
        return layout.ClusterMetrics.Sum(cluster => (double)cluster.Width);
    }

    // A format realizes and retains DirectWrite's custom font collection. Creating
    // one for every label repeats synchronous file-URI resolution inside Win2D.
    // Share immutable formats within this drawing session only; the session owns
    // their bounded lifetime. Explicit line-height formats remain private because
    // their baseline is derived from the paragraph's native metrics.
    internal sealed class FormatPool(D2DDevice device) : IDisposable
    {
        private readonly Dictionary<(FontDescriptor, bool, TextLayoutWrapping, TextLayoutAlignment, string?), DirectWriteFormat> _formats = new();
        internal FormatLease Acquire(TextLayoutRequest request, bool rtl, TextLayoutWrapping wrapping)
        {
            if (request.LineHeight is not null) return new(CreateFormatCore(device,request, rtl, wrapping), true);
            var key = (request.Style, rtl, wrapping, request.Alignment, request.Language);
            if (_formats.TryGetValue(key, out var existing)) return new(existing, false);
            var format = CreateFormatCore(device,request, rtl, wrapping);
            if (_formats.Count >= 64) return new(format, true);
            _formats.Add(key, format);
            return new(format, false);
        }
        public void Dispose()
        {
            DrawingSessionCleanup.Run(() => DrawingSessionCleanup.DisposeAll(_formats.Values), _formats.Clear);
        }
    }
    internal readonly record struct FormatLease(DirectWriteFormat Format, bool Owned) : IDisposable
    { public void Dispose() { if (Owned) Format.Dispose(); } }
    private static FormatLease CreateFormat(D2DDevice device,TextLayoutRequest request, bool rtl, TextLayoutWrapping wrapping, FormatPool? formats)
        => formats?.Acquire(request, rtl, wrapping) ?? new(CreateFormatCore(device,request, rtl, wrapping), true);

    private static DirectWriteFormat CreateFormatCore(D2DDevice device,TextLayoutRequest request, bool rtl, TextLayoutWrapping wrapping)
        => new(device,request,rtl,wrapping);

    private static void ApplyLineHeight(DirectWriteFormat format, double? requestedHeight,
        float naturalHeight, float naturalBaseline)
    {
        if (requestedHeight is null) return;
        var requested = ToFloat(requestedHeight.Value);
        format.SetLineHeight(requested,Math.Clamp(naturalBaseline + (requested-naturalHeight)/2f,0,requested));
    }

    private static double TrailingWidth(DirectWriteNativeLayout layout, string text, int start, int length)
    {
        var whitespace = TextLineEnd.Whitespace(text, start, length);
        if (whitespace == 0) return 0;
        var regions = layout.GetCharacterRegions(length - whitespace, whitespace);
        return regions.Length == 0 ? 0 : regions.Max(x => x.LayoutBounds.Right) - regions.Min(x => x.LayoutBounds.Left);
    }

    private static (double Left, double Width, bool ExceedsWidth) LineBounds(DirectWriteNativeLayout layout, double constraintWidth,
        TextLayoutAlignment alignment, bool rtl)
    {
        var length = layout.LineMetrics.FirstOrDefault().CharacterCount;
        if (length > 0)
        {
            var regions = layout.GetCharacterRegions(0, length);
            if (regions.Length > 0)
            {
                var left = regions.Min(x => x.LayoutBounds.Left);
                var right = NormalizeNativeRightEdge(regions.Max(x => x.LayoutBounds.Right), constraintWidth);
                return (left, Math.Max(0, right - left), left < 0 || right > constraintWidth);
            }
        }
        var width = double.IsPositiveInfinity(constraintWidth) ? 0 : constraintWidth;
        return alignment switch
        {
            TextLayoutAlignment.Center => (width / 2, 0, false),
            TextLayoutAlignment.Start when rtl => (width, 0, false),
            TextLayoutAlignment.End when !rtl => (width, 0, false),
            _ => (0, 0, false)
        };
    }

    // Hit testing returns separate FLOAT left and width values. Their sum in
    // managed double precision can slightly exceed the native alignment box.
    internal static double NormalizeNativeRightEdge(double right, double constraintWidth) =>
        right > constraintWidth && (float)right == Constraint(constraintWidth) ? constraintWidth : right;

    private static IEnumerable<Paragraph> SplitParagraphs(string text, DrawingDirection direction)
    {
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\r' && text[i] != '\n') continue;
            var value = text.Substring(start, i - start);
            yield return new Paragraph(value, start, ResolveRightToLeft(value, direction));
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        var tail = text[start..];
        yield return new Paragraph(tail, start, ResolveRightToLeft(tail, direction));
    }

    private static bool ResolveRightToLeft(string text, DrawingDirection direction)
    {
        if (direction == DrawingDirection.RightToLeft) return true;
        if (direction == DrawingDirection.LeftToRight) return false;
        for (var i = 0; i < text.Length; i++)
        {
            var pair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            var scalar = pair ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
            if (IsRightToLeftScalar(scalar)) return true;
            var category = pair ? CharUnicodeInfo.GetUnicodeCategory(text, i) : char.GetUnicodeCategory(text[i]);
            if (category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or
                UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter)
                return false;
            if (pair) i++;
        }
        return false;
    }

    private static bool IsRightToLeftScalar(int value) => value is >= 0x0590 and <= 0x08ff or
        >= 0xfb1d and <= 0xfdff or >= 0xfe70 and <= 0xfeff or
        >= 0x10800 and <= 0x10fff or >= 0x1e800 and <= 0x1eeff;

    private static float Constraint(double value) => double.IsPositiveInfinity(value) ? float.MaxValue : ToFloat(value);
    private static float ToFloat(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value > float.MaxValue || value < -float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }
    private static void CheckThread(int threadId)
    {
        if (Environment.CurrentManagedThreadId != threadId)
            throw new InvalidOperationException("Text layouts must be accessed on the drawing thread.");
    }
}
