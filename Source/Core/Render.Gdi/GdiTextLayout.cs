using MicroSugar.Mxui.Typography;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

internal readonly record struct GdiBidiRun(int Start, int Length, string NativeText, bool RightToLeft, float Left, float Width, int FontSlot = 0);

internal readonly record struct GdiTextLine(
    string Text, int TextStart, int TextLength, float Left, float Top, float Width, float Height,
    float Baseline, bool IsTrimmed, bool RightToLeft, bool UsesDirectionalEllipsis, string NativeText, int PrefixLength, sbyte[] Levels,
    float NativeTop, GdiBidiRun[]? BidiRuns);

internal sealed class GdiTextLayout : TextLayout
{
    // Per-render-host managed data only. Each returned layout still owns its font,
    // mutable StringFormats and hit-test geometry; cache eviction cannot dispose it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, LineCache> LineCaches = new();
    private readonly record struct LineKey(TextLayoutRequest Request, float DpiX, float DpiY, GraphicsUnit Unit, float PageScale,
        System.Drawing.Text.TextRenderingHint Hint, int Contrast, string FontName, float FontSize, System.Drawing.FontStyle FontStyle,
        GraphicsUnit FontUnit, byte Charset, bool Vertical, long FontAssetIdentity, IReadOnlyList<FontFallback> Fallbacks, float M11, float M12, float M21, float M22);
    private sealed record LineData(LineKey Key, GdiTextLine[] Lines, TextLayoutMetrics Metrics, GdiFontFallback.Face[] Faces, long Bytes);
    private sealed class LineCache
    {
        private const long MaximumBytes = 2 * 1024 * 1024;
        private readonly Dictionary<LineKey, LinkedListNode<LineData>> _entries = new();
        private readonly LinkedList<LineData> _lru = new();
        private long _bytes, _generation = long.MinValue;
        // A width or font change needs fresh native metrics, but Unicode levels
        // depend only on the paragraph and its requested base direction.
        private (string Text, TextLayoutDirection Direction, TextBidiLevels Levels)? _lastParagraph;

        internal TextBidiLevels ParagraphLevels(string text, TextLayoutDirection direction)
        {
            if (text.Length is 0 or > 256) return new TextBidiLevels(text, direction);
            lock (_entries)
            {
                if (_lastParagraph is { } last && last.Direction == direction && last.Text == text)
                    return last.Levels;
                var levels = new TextBidiLevels(text, direction);
                _lastParagraph = (text, direction, levels);
                return levels;
            }
        }

        internal bool TryGet(long generation, LineKey key, out LineData? data)
        {
            lock (_entries)
            {
                if (_generation != generation) { _entries.Clear(); _lru.Clear(); _bytes = 0; _generation = generation; }
                if (!_entries.TryGetValue(key, out var node)) { data = null; return false; }
                _lru.Remove(node); _lru.AddFirst(node); data = node.Value; return true;
            }
        }
        internal void Add(long generation, LineKey key, GdiTextLine[] lines, TextLayoutMetrics metrics, GdiFontFallback.Face[] faces)
        {
            if (lines.Length > 64) return;
            var bytes = 512L + (key.Request.Text.Length + (key.Request.Language?.Length ?? 0) + key.FontName.Length) * 2L;
            foreach (var face in faces) bytes += 32L + 2L * face.Name.Length;
            foreach (var source in key.Request.Style.Family.Sources) bytes += 64L + source.Identifier.Length * 2L;
            foreach (var line in lines)
            {
                bytes += 256L + (line.Text.Length + line.NativeText.Length) * 2L + line.Levels.Length;
                if (line.BidiRuns is { } runs)
                    foreach (var run in runs) bytes += 64L + run.NativeText.Length * 2L;
            }
            if (bytes > MaximumBytes) return;
            lock (_entries)
            {
                if (_generation != generation) return;
                if (_entries.TryGetValue(key, out var previous)) { _bytes -= previous.Value.Bytes; _lru.Remove(previous); _entries.Remove(key); }
                while (_lru.Last is { } oldest && (_entries.Count >= 1024 || _bytes + bytes > MaximumBytes))
                { _lru.RemoveLast(); _entries.Remove(oldest.Value.Key); _bytes -= oldest.Value.Bytes; }
                var node = _lru.AddFirst(new LineData(key, lines, metrics, faces, bytes)); _entries.Add(key, node); _bytes += bytes;
            }
        }
    }
    internal static void ClearCachedLines(object owner) => LineCaches.Remove(owner);
    private Func<long?>? _currentGeneration;
    private float _geometryDpiX, _geometryDpiY, _geometryScaleX, _geometryScaleY;

    internal GdiTextLayout BindGeometry(TextLayoutScope scope, Graphics graphics, double scaleX, double scaleY)
    {
        _currentGeneration = scope.CurrentGeneration;
        Scope = scope;
        _geometryDpiX = graphics.DpiX;
        _geometryDpiY = graphics.DpiY;
        _geometryScaleX = (float)scaleX;
        _geometryScaleY = (float)scaleY;
        return this;
    }

    protected override ITextGeometry? CreateGeometryCore() =>
        _currentGeneration is null ? null : new GeometryView(this);

    protected override void ValidateGeometryGeneration()
    {
        if (_currentGeneration is { } current && current() != _generation)
            throw new InvalidOperationException("The layout surface is no longer current.");
    }

    private sealed class GeometryView(GdiTextLayout layout) : ITextGeometry
    {
        public TextHitTestResult HitTestPoint(MicroSugar.Mxui.Point point)
        {
            using var bitmap = new Bitmap(1, 1);
            bitmap.SetResolution(layout._geometryDpiX, layout._geometryDpiY);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.PageUnit = GraphicsUnit.Pixel;
            graphics.ScaleTransform(layout._geometryScaleX, layout._geometryScaleY);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            return layout.HitTestText(graphics, layout._owner, layout._generation, point);
        }
        public Rect HitTestTextPosition(TextCaretPosition position)
        {
            using var bitmap = new Bitmap(1, 1);
            bitmap.SetResolution(layout._geometryDpiX, layout._geometryDpiY);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.PageUnit = GraphicsUnit.Pixel;
            graphics.ScaleTransform(layout._geometryScaleX, layout._geometryScaleY);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            return layout.GetCaretBounds(graphics, layout._owner, layout._generation, position);
        }
        public IReadOnlyList<Rect> HitTestTextRange(int start, int length)
        {
            using var bitmap = new Bitmap(1, 1);
            bitmap.SetResolution(layout._geometryDpiX, layout._geometryDpiY);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.PageUnit = GraphicsUnit.Pixel;
            graphics.ScaleTransform(layout._geometryScaleX, layout._geometryScaleY);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            return layout.GetTextRangeBounds(graphics, layout._owner, layout._generation, start, length);
        }
    }

    private readonly object _owner;
    private readonly long _generation;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private Font? _font;
    private float _deviceFontScale;
    private Dictionary<int, Font>? _deviceFonts;
    private readonly GdiFontFallback? _fallback;
    private StringFormat? _leftToRight, _rightToLeft;
    private GdiTextLine[] _lines;
    private TextGeometry? _geometry;

    private GdiTextLayout(TextLayoutRequest request, TextLayoutMetrics metrics, Font font, GdiFontFallback? fallback,
        GdiTextLine[] lines, object owner, long generation)
        : base(request, metrics)
    {
        _font = font;
        _fallback = fallback;
        _lines = lines;
        _owner = owner;
        _generation = generation;
    }

    internal static GdiTextLayout Create(Graphics graphics, TextLayoutRequest request,
        object owner, long generation, Func<System.Drawing.FontFamily>? defaultFamily = null)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Text.Gdi.Create", nameof(GdiTextLayout));
        var style = request.Style;
        var font = GdiFontFactory.Create(style, defaultFamily: defaultFamily);
        GdiFontFallback? fallback = null;
        try
        {
            LineCache? cache = null; LineKey key = default;
            if (request.PreferSharedMeasurements && request.Text.Length is > 0 and <= 2048 && request.RichText is null && request.ParagraphOptions is null &&
                (request.Language?.Length ?? 0) <= 64 && request.Style.Family.Sources.Count <= 16 && request.Style.Family.Sources.All(source => source.Identifier.Length <= 256))
            {
                var face = GdiFontFactory.GetMeasurementFace(font);
                using var transform = graphics.Transform; var matrix = transform.Elements;
                key = new LineKey(request, graphics.DpiX, graphics.DpiY, graphics.PageUnit, graphics.PageScale,
                    graphics.TextRenderingHint, graphics.TextContrast, face.Family, font.Size, font.Style, font.Unit, font.GdiCharSet, font.GdiVerticalFont, face.AssetIdentity, FontRegistry.Current.Fallbacks,
                    matrix[0], matrix[1], matrix[2], matrix[3]);
                cache = LineCaches.GetValue(owner, static _ => new LineCache());
                if (cache.TryGet(generation, key, out var retained))
                {
                    using var reused = RenderPerformanceDiagnostics.Begin("Text.Gdi.LineCache.Hit", nameof(GdiTextLayout));
                    if (retained!.Faces.Length != 0)
                    {
                        fallback = new GdiFontFallback(font, request);
                        fallback.Restore(retained.Faces);
                    }
                    return new GdiTextLayout(request, retained.Metrics, font, fallback, retained.Lines, owner, generation);
                }
            }
            fallback = GdiFontFallback.ForText(font, request);
            var lines = BuildLines(graphics, font, fallback, request, cache, out var metrics);
            cache?.Add(generation, key, lines, metrics, fallback?.Faces ?? []);
            return new GdiTextLayout(request, metrics, font, fallback, lines, owner, generation);
        }
        catch
        {
            fallback?.Dispose();
            font.Dispose();
            throw;
        }
    }

    internal void Draw(Graphics graphics, object owner, long generation, float x, float y, System.Drawing.Color color,
        DrawingStrokeStyle? stroke = null, float surfaceScale = 1)
    {
        CheckThread();
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
        if (Metrics.Size.Width <= 0 || Metrics.Size.Height <= 0 || _lines.Length == 0) return;

        using var timing = RenderPerformanceDiagnostics.Begin("Text.Gdi.Draw", nameof(GdiTextLayout));
        var state = graphics.Save();
        try
        {
            // Grid-fitted glyphs already stand on whole pixels; the offset of shapes would blur them. An outline follows its fill.
            graphics.PixelOffsetMode = PixelOffsetMode.Default;
            var pad = stroke is null ? 0 : ToFloat(DrawingTextStroke.Padding(stroke));
            graphics.SetClip(new RectangleF(x-pad, y-pad, ToFloat(Metrics.Size.Width)+pad*2, ToFloat(Metrics.Size.Height)+pad*2),
                CombineMode.Intersect);
            using var brush = new SolidBrush(color);
            using var pen = stroke is null ? null : new Pen(color, ToFloat(stroke.Width)) {
                StartCap=stroke.Cap==DrawingLineCap.Round?LineCap.Round:stroke.Cap==DrawingLineCap.Square?LineCap.Square:LineCap.Flat,
                EndCap=stroke.Cap==DrawingLineCap.Round?LineCap.Round:stroke.Cap==DrawingLineCap.Square?LineCap.Square:LineCap.Flat,
                LineJoin=stroke.Join==DrawingLineJoin.Round?LineJoin.Round:stroke.Join==DrawingLineJoin.Bevel?LineJoin.Bevel:LineJoin.Miter,
                MiterLimit=ToFloat(stroke.MiterLimit) };
            if(pen is not null&&stroke!.DashPattern.Count>0){pen.DashPattern=stroke.DashPattern.Select(v=>ToFloat(v/stroke.Width)).ToArray();pen.DashOffset=ToFloat(stroke.DashOffset/stroke.Width);pen.DashCap=stroke.Cap==DrawingLineCap.Round?DashCap.Round:DashCap.Flat;}
            float deviceScale = 1;
            if (pen is null && surfaceScale > 0 && surfaceScale != 1
                && graphics.TextRenderingHint == System.Drawing.Text.TextRenderingHint.AntiAliasGridFit)
            {
                using var world = graphics.Transform;
                var matrix = world.Elements;
                // Only normalize the surface DPI. Element transforms (including
                // animated scale, rotation, and skew) need the full GDI+ matrix.
                if (matrix[0] == surfaceScale && matrix[3] == surfaceScale && matrix[1] == 0 && matrix[2] == 0)
                {
                    deviceScale = surfaceScale;
                    using var translation = new Matrix(1, 0, 0, 1, matrix[4], matrix[5]);
                    graphics.Transform = translation;
                }
            }
            foreach (var line in _lines)
            {
                if (line.Text.Length == 0) continue;
                if (line.BidiRuns is { } runs)
                {
                    foreach (var run in runs)
                        DrawRun(run.NativeText, line.Left + run.Left, line, run.Width, run.RightToLeft, run.FontSlot);
                }
                else DrawRun(line.NativeText, line.Left, line, line.Width, line.RightToLeft);
            }

            void DrawRun(string text, float left, GdiTextLine line, float width, bool rightToLeft, int fontSlot = 0)
            {
                var font = RunFont(fontSlot);
                // GDI+ may decline to rasterize a fallback glyph (notably CJK) when its
                // DrawString layout box is exactly the measured ink size. Give it layout
                // room, while the outer clip still enforces the requested text bounds.
                var spare = font.Size * 2;
                var bounds = new RectangleF(x + left - (rightToLeft ? spare : 0),
                    y + NativeTop(line, fontSlot), Math.Max(width + spare, 1), line.Height + spare);
                var format=rightToLeft ? _rightToLeft ??= CreateFormat(true) : _leftToRight ??= CreateFormat(false);
                if (pen is null)
                {
                    // Keep measurement in DIPs. GDI+ can rasterize a world-scaled font
                    // differently from the equivalent device-pixel font inside this layer.
                    if (deviceScale != 1)
                    {
                        font = DeviceFont(fontSlot, font, deviceScale);
                        bounds = new RectangleF(bounds.X * deviceScale, bounds.Y * deviceScale,
                            bounds.Width * deviceScale, bounds.Height * deviceScale);
                    }
                    graphics.DrawString(text, font, brush, bounds, format);
                }
                else{using var path=new GraphicsPath();var em=font.Unit==GraphicsUnit.Pixel?font.Size:font.SizeInPoints*graphics.DpiY/72;
                    path.AddString(text,font.FontFamily,(int)font.Style,em,bounds,format);graphics.SmoothingMode=SmoothingMode.AntiAlias;graphics.DrawPath(pen,path);}
            }
        }
        finally { graphics.Restore(state); }
    }

    private Font DeviceFont(int slot, Font font, float scale)
    {
        if (_deviceFontScale != scale)
        {
            ClearDeviceFonts();
            _deviceFontScale = scale;
        }
        var fonts = _deviceFonts ??= new();
        if (!fonts.TryGetValue(slot, out var deviceFont))
        {
            deviceFont = new Font(font.FontFamily, font.Size * scale, font.Style,
                GraphicsUnit.Pixel, font.GdiCharSet, font.GdiVerticalFont);
            fonts.Add(slot, deviceFont);
        }
        return deviceFont;
    }

    private void ClearDeviceFonts()
    {
        if (_deviceFonts is null) return;
        foreach (var font in _deviceFonts.Values) font.Dispose();
        _deviceFonts.Clear();
    }

    private Font RunFont(int slot) => slot == 0 ? _font! : _fallback!.FontAt(slot);

    private float NativeTop(GdiTextLine line, int slot)
        => slot == 0 ? line.NativeTop : line.Baseline - _fallback!.CellAt(slot).Ascent;

    internal Rect GetCaretBounds(Graphics graphics, object owner, long generation, int textPosition)
        => GetCaretBounds(graphics, owner, generation, new TextCaretPosition(textPosition));
    internal Rect GetCaretBounds(Graphics graphics, object owner, long generation, TextCaretPosition position)
    {
        ValidateContext(owner, generation);
        return GetGeometry(graphics).Caret(position);
    }
    internal int HitTestTextPosition(Graphics graphics, object owner, long generation, MicroSugar.Mxui.Point point)
        => HitTestText(graphics, owner, generation, point).Position.TextPosition;
    internal TextHitTestResult HitTestText(Graphics graphics, object owner, long generation, MicroSugar.Mxui.Point point)
    {
        ValidateContext(owner, generation);
        return GetGeometry(graphics).Hit(point);
    }
    internal IReadOnlyList<Rect> GetTextRangeBounds(Graphics graphics, object owner, long generation, int start, int length)
    {
        ValidateContext(owner, generation);
        return GetGeometry(graphics).Range(start, length);
    }
    private TextGeometry GetGeometry(Graphics graphics)
    {
        if (_geometry is not null) return _geometry;
        _ = new TextGeometryMap(Request, Metrics);
        // Graphics is a frame lease. Store only managed coordinates; no retained
        // layout callback may reference a disposed drawing session's Graphics.
        var cells = Enumerable.Range(0, _lines.Length).Select(index => ReadGeometry(graphics, index)).ToArray();
        return _geometry = new TextGeometry(Request, Metrics, index => cells[index],
            index => _lines[index].Left + (_lines[index].RightToLeft ? _lines[index].Width : 0),
            Request.LineHeight ?? _font!.GetHeight(graphics));
    }
    private IReadOnlyList<TextGeometryCell> ReadGeometry(Graphics graphics, int index)
    {
        var line = _lines[index];
        if (line.BidiRuns is not { } runs)
            return ReadCells(graphics, line, line.Text, 0, line.NativeText, line.PrefixLength, line.Left, line.Width, line.RightToLeft);
        var cells = new List<TextGeometryCell>();
        // The runs retain logical order for caret affinity and hit-test tie breaking.
        foreach (var run in runs)
            cells.AddRange(ReadCells(graphics, line, line.Text.Substring(run.Start, run.Length), run.Start,
                run.NativeText, 1, line.Left + run.Left, run.Width, run.RightToLeft, run.FontSlot));
        return cells;
    }

    private IReadOnlyList<TextGeometryCell> ReadCells(Graphics graphics, GdiTextLine line, string source, int sourceStart,
        string nativeText, int prefixLength, float left, float width, bool rightToLeft, int fontSlot = 0)
    {
        // The regions of characters depend on the offset too. They have to be measured the way the glyphs are drawn,
        // otherwise the edge between two characters gets two different positions.
        var offset = graphics.PixelOffsetMode;
        graphics.PixelOffsetMode = PixelOffsetMode.Default;
        try { return MeasureCells(graphics, line, source, sourceStart, nativeText, prefixLength, left, width, rightToLeft, fontSlot); }
        finally { graphics.PixelOffsetMode = offset; }
    }

    private IReadOnlyList<TextGeometryCell> MeasureCells(Graphics graphics, GdiTextLine line, string source, int sourceStart,
        string nativeText, int prefixLength, float left, float width, bool rightToLeft, int fontSlot)
    {
        var font = RunFont(fontSlot);
        var starts = StringInfo.ParseCombiningCharacters(source);
        var cells = new List<TextGeometryCell>();
        var empty = new List<int>();
        var spare = _font!.Size * 2;
        var bounds = new RectangleF(rightToLeft ? left - spare : left, NativeTop(line, fontSlot),
            Math.Max(width + spare, 1), line.Height + spare);
        using var format = CreateFormat(rightToLeft);
        for (var offset = 0; offset < starts.Length; offset += 32)
        {
            var count = Math.Min(32, starts.Length - offset);
            var ranges = new CharacterRange[count];
            for (var i = 0; i < count; i++)
            {
                var n = offset + i;
                ranges[i] = new CharacterRange(prefixLength + starts[n], (n + 1 < starts.Length ? starts[n + 1] : source.Length) - starts[n]);
            }
            format.SetMeasurableCharacterRanges(ranges);
            var regions = graphics.MeasureCharacterRanges(nativeText, font, bounds, format);
            try
            {
                for (var i = 0; i < count; i++)
                {
                    var range = ranges[i];
                    var box = regions[i].GetBounds(graphics);
                    if (box.IsEmpty) empty.Add(cells.Count);
                    var logical = sourceStart + range.First - prefixLength;
                    var rtl = (line.Levels[logical] & 1) != 0;
                    cells.Add(new TextGeometryCell(line.TextStart + logical,
                        line.TextStart + logical + range.Length,
                        rtl ? box.Right : box.Left, rtl ? box.Left : box.Right));
                }
            }
            finally { foreach (var region in regions) region.Dispose(); }
        }
        var emptySet = empty.ToHashSet();
        foreach (var i in empty)
        {
            var previous = i - 1; while (previous >= 0 && emptySet.Contains(previous)) previous--;
            var next = i + 1; while (next < cells.Count && emptySet.Contains(next)) next++;
            var x = previous >= 0 ? cells[previous].Trailing : next < cells.Count ? cells[next].Leading
                : left + (rightToLeft ? width : 0);
            cells[i] = cells[i] with { Leading = x, Trailing = x };
        }
        // Neighbors in a run share an edge, but GDI regions round it to device pixels and can give it two coordinates:
        // 7.998046875 and 8, or 6.6 and 7 after the first glyph. The next character starts where it is drawn.
        // Do not merge bidi run boundaries, zero-width controls or characters that nested levels draw apart.
        using var transform = graphics.Transform;
        var pixel = 1 / Math.Max(1e-3, Math.Sqrt(transform.Elements[0] * transform.Elements[0] + transform.Elements[1] * transform.Elements[1]));
        for (var i = 1; i < cells.Count; i++)
        {
            var previous = cells[i - 1]; var current = cells[i];
            if (!emptySet.Contains(i - 1) && !emptySet.Contains(i) && previous.End == current.Start &&
                line.Levels[previous.Start - line.TextStart] == line.Levels[current.Start - line.TextStart] &&
                Math.Abs(previous.Trailing - current.Leading) <= pixel)
                cells[i - 1] = previous with { Trailing = current.Leading };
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
    protected override void DisposeCore()
    {
        CheckThread();
        var font = _font;
        _font = null;
        _lines = Array.Empty<GdiTextLine>();
        _leftToRight?.Dispose(); _rightToLeft?.Dispose();
        ClearDeviceFonts();
        _fallback?.Dispose();
        font?.Dispose();
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Text layouts must be accessed on the thread that created them.");
    }

    internal string[] RunFontNames(int line) => _lines[line].BidiRuns?.Select(run => RunFont(run.FontSlot).Name).ToArray() ?? [];
    internal IReadOnlyList<bool> ResolvedRightToLeft
        => _lines.Select(line => line.RightToLeft).ToArray();

    internal IReadOnlyList<bool> UsesDirectionalEllipsis
        => _lines.Select(line => line.UsesDirectionalEllipsis).ToArray();

    internal IReadOnlyList<string> RenderedLines
        => _lines.Select(line => line.Text).ToArray();

    private readonly record struct RawLine(string Text, int Start, int Length, float Width,
        bool Trimmed = false, bool RightToLeft = false, bool UsesDirectionalEllipsis = false, string NativePrefix = "", string? NativeBody = null,
        GdiBidiRun[]? BidiRuns = null);

    private static GdiTextLine[] BuildLines(Graphics graphics, Font font, GdiFontFallback? fallback,
        TextLayoutRequest request, LineCache? cache, out TextLayoutMetrics metrics)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Text.Gdi.BuildLines", nameof(GdiTextLayout));
        var maxWidth = request.Constraint.Width;
        var maxHeight = request.Constraint.Height;
        var naturalHeight = Math.Max(font.Size, font.GetHeight(graphics));
        var family = font.FontFamily;
        var em = family.GetEmHeight(font.Style);
        var ascent = em == 0 ? font.Size * 0.8f : family.GetCellAscent(font.Style) * font.Size / em;
        var descent = em == 0 ? font.Size * 0.2f : family.GetCellDescent(font.Style) * font.Size / em;
        var glyphHeight = Math.Max(font.Size, ascent + descent);
        var lineHeight = request.LineHeight is null ? naturalHeight : ToFloat(request.LineHeight.Value);
        var baselineOffset = Math.Min(lineHeight, Math.Max(0, (lineHeight - glyphHeight) / 2 + ascent));
        var paragraphs = SplitParagraphs(request.Text).Select(p => (p.Text, p.Start,
            Bidi: cache?.ParagraphLevels(p.Text, request.Direction) ?? new TextBidiLevels(p.Text, request.Direction))).ToArray();
        // The starts are sorted. A line always belongs to the last paragraph
        // starting at or before it, including empty and trailing paragraphs.
        (string Text, int Start, TextBidiLevels Bidi) ParagraphAt(int start)
        {
            int low = 0, high = paragraphs.Length;
            while (low + 1 < high)
            {
                int mid = low + (high - low) / 2;
                if (paragraphs[mid].Start <= start) low = mid;
                else high = mid;
            }
            return paragraphs[low];
        }

        var all = new List<RawLine>();
        if (request.Text.Length > 0)
        {
            foreach (var paragraph in paragraphs)
            {
                var rightToLeft = (paragraph.Bidi.BaseLevel & 1) != 0;
                using var format = CreateFormat(rightToLeft);
                if (fallback is not null && (ContainsIsolates(paragraph.Text) || fallback.NeedsRuns(paragraph.Text)))
                    all.AddRange(RunLines(graphics, font, fallback, format, paragraph.Text, paragraph.Start, paragraph.Bidi,
                        request.Wrapping == TextLayoutWrapping.NoWrap ? double.PositiveInfinity : maxWidth));
                else if (request.Wrapping == TextLayoutWrapping.NoWrap)
                    all.Add(new RawLine(paragraph.Text, paragraph.Start, paragraph.Text.Length,
                        Measure(graphics, paragraph.Text, font, format), RightToLeft: rightToLeft));
                else
                    all.AddRange(WrapParagraph(graphics, font, format, paragraph.Text, paragraph.Start,
                        maxWidth, rightToLeft, paragraph.Bidi));
            }
        }

        for (var i = 0; i < all.Count; i++)
        {
            var line = all[i]; var paragraph = ParagraphAt(line.Start);
            if (line.BidiRuns is not null) continue;
            var offset = line.Start - paragraph.Start;
            var prefix = paragraph.Bidi.Prefix(offset); var body = paragraph.Bidi.NativeText.Substring(offset, line.Length);
            var width = line.Width;
            if (prefix.Length != 0 || body != line.Text)
            {
                using var format = CreateFormat(line.RightToLeft);
                width = Measure(graphics, prefix + body, font, format);
            }
            all[i] = line with { NativePrefix = prefix, NativeBody = body, Width = width };
        }

        (float Height, float Baseline) Dimensions(RawLine line)
        {
            if (line.BidiRuns is not { } runs) return (lineHeight, baselineOffset);
            float above = 0, below = 0;
            bool substituted = false;
            foreach (var run in runs)
            {
                var cell = run.FontSlot == 0 ? (ascent, descent) : fallback!.CellAt(run.FontSlot);
                above = Math.Max(above, cell.Item1);
                below = Math.Max(below, cell.Item2);
                substituted |= run.FontSlot != 0;
            }
            if (!substituted) return (lineHeight, baselineOffset);
            var height = request.LineHeight is null ? Math.Max(font.Size, above + below) : lineHeight;
            return (height, Math.Clamp(above + (height - above - below) / 2, 0, height));
        }

        float? space = null;
        double TrailingWidth(RawLine line)
        {
            var whitespace = TextLineEnd.Whitespace(request.Text, line.Start, line.Length);
            if (whitespace == 0) return 0;
            using var format = CreateFormat(false);
            var text = line.Text.Substring(line.Length - whitespace, whitespace);
            // Generic typographic measurement gives spaces their plain advance, so one of them measures a run.
            if (text.All(c => c == ' '))
                return (space ??= Measure(graphics, " ", font, format)) * whitespace;
            var visible = line.Text.Substring(0, line.Length - whitespace);
            return Measure(graphics, line.Text.Substring(0, line.Length), font, format) - Measure(graphics, visible, font, format);
        }

        var heightCapacity = double.IsPositiveInfinity(maxHeight)
            ? int.MaxValue
            : maxHeight <= 0 ? 0 : (int)Math.Min(int.MaxValue, Math.Ceiling(maxHeight / lineHeight));
        var lineCapacity = Math.Min(request.MaxLines ?? int.MaxValue, heightCapacity);
        var visibleCount = Math.Min(all.Count, lineCapacity);
        if (request.LineHeight is null && double.IsFinite(maxHeight) && fallback?.HasFaces == true)
        {
            double used = 0;
            var count = 0;
            var limit = Math.Min(request.MaxLines ?? int.MaxValue, all.Count);
            while (count < limit && used < maxHeight) used += Dimensions(all[count++]).Height;
            visibleCount = count;
        }
        var overflow = visibleCount < all.Count;
        var visible = all.Take(visibleCount).ToArray();
        for (var index = 0; index < visible.Length; index++)
        {
            var widthOverflow = !double.IsPositiveInfinity(maxWidth) && visible[index].Width > maxWidth;
            var hiddenAfter = overflow && index == visible.Length - 1;
            if (widthOverflow) overflow = true;
            if (request.Trimming != TextLayoutTrimming.None && (widthOverflow || hiddenAfter))
            {
                var line = visible[index];
                using var format = CreateFormat(line.RightToLeft);
                var paragraph = ParagraphAt(line.Start);
                visible[index] = Ellipsize(graphics, font, fallback, format, line, maxWidth,
                    request.Trimming, paragraph.Bidi, line.Start - paragraph.Start);
            }
        }

        var widest = visible.Length == 0 ? 0 : visible.Max(line => line.Width);
        var layoutWidth = double.IsPositiveInfinity(maxWidth) ? widest : ToFloat(maxWidth);
        var contentHeight = fallback?.HasFaces == true ? visible.Sum(line => (double)Dimensions(line).Height) : (double)visible.Length * lineHeight;
        var layoutHeight = double.IsPositiveInfinity(maxHeight)
            ? contentHeight : Math.Min(ToFloat(maxHeight), contentHeight);
        var nativeLines = new GdiTextLine[visible.Length];
        var metricLines = new TextLineMetrics[visible.Length];
        double top = 0;
        for (var index = 0; index < visible.Length; index++)
        {
            var line = visible[index];
            var trailing = line.Trimmed ? 0 : TrailingWidth(line);
            // Only the text is aligned. The whitespace at the end of the line reaches beyond it.
            var textWidth = line.Width - trailing;
            var left = request.Alignment switch
            {
                TextLayoutAlignment.Center => (layoutWidth - textWidth) / 2,
                TextLayoutAlignment.Start when line.RightToLeft => layoutWidth - textWidth,
                TextLayoutAlignment.End when !line.RightToLeft => layoutWidth - textWidth,
                _ => 0d
            };
            if (line.RightToLeft) left -= trailing;
            // Keep aggregate arithmetic in double precision. Rounded float line
            // origins can otherwise overlap or extend a few ulps outside the box.
            var dimensions = Dimensions(line);
            var baseline = top + dimensions.Baseline;
            var paragraph = ParagraphAt(line.Start);
            var bidi = paragraph.Bidi;
            var offset = line.Start - paragraph.Start;
            var prefix = line.NativePrefix;
            var native = prefix + (line.NativeBody ?? line.Text);
            var levels = bidi.LineLevels(offset, line.Length);
            if (line.Text.Length > line.Length)
                levels = levels.Concat(Enumerable.Repeat(bidi.BaseLevel, line.Text.Length - line.Length)).ToArray();
            nativeLines[index] = new GdiTextLine(line.Text, line.Start, line.Length, ToFloat(left), ToFloat(top),
                line.Width, dimensions.Height, ToFloat(baseline), line.Trimmed, line.RightToLeft,
                line.UsesDirectionalEllipsis, native, prefix.Length, levels,
                // DrawString positions its native font cell from the supplied top.
                // Align that cell's ascent to our published baseline, including line-height leading.
                ToFloat(baseline - ascent), line.BidiRuns);
            metricLines[index] = new TextLineMetrics(line.Start, line.Length, left, top,
                line.Width, dimensions.Height, baseline, line.Trimmed)
                .WithLineEnd(request.Text, line.RightToLeft, trailing);
            top += dimensions.Height;
        }
        metrics = new TextLayoutMetrics(new Size(layoutWidth, layoutHeight), metricLines, overflow);
        return nativeLines;
    }

    private static IEnumerable<RawLine> WrapParagraph(Graphics graphics, Font font, StringFormat format,
        string text, int start, double maxWidth, bool rightToLeft, TextBidiLevels paragraphBidi)
    {
        // GDI+ charactersFitted may stop before the last CJK glyph at the
        // exact intrinsic width. Test the full line with the drawing metrics first.
        var naturalWidth = Measure(graphics, text, font, format);
        if (naturalWidth <= maxWidth)
        {
            yield return new RawLine(text, start, text.Length, naturalWidth,
                RightToLeft: rightToLeft);
            yield break;
        }
        if (text.Length == 0)
        {
            yield return new RawLine(string.Empty, start, 0, 0, RightToLeft: rightToLeft);
            yield break;
        }

        if (maxWidth <= 0)
        {
            foreach (var split in GraphemeLines(graphics, font, format, text, start, maxWidth, rightToLeft))
                yield return split;
            yield break;
        }

        using var wrapFormat = (StringFormat)format.Clone();
        wrapFormat.FormatFlags &= ~(StringFormatFlags.NoWrap | StringFormatFlags.NoClip);
        wrapFormat.FormatFlags |= StringFormatFlags.LineLimit;
        var offset = 0;
        var lineArea = new SizeF(ToFloat(maxWidth), Math.Max(1, font.GetHeight(graphics) * 1.05f));
        while (offset < text.Length)
        {
            var remaining = text[offset..];
            var prefix = paragraphBidi.Prefix(offset);
            graphics.MeasureString(prefix + paragraphBidi.NativeText[offset..], font, lineArea, wrapFormat,
                out var charactersFitted, out var linesFilled);
            charactersFitted = Math.Max(0, charactersFitted - prefix.Length);
            var minLength = FirstTextElementLength(remaining);
            if (charactersFitted <= 0 || linesFilled <= 0)
                charactersFitted = minLength;
            else
                charactersFitted = Math.Max(minLength, PreviousTextElementBoundary(remaining, charactersFitted));

            // GDI+ MeasureString(out charactersFitted) can slightly overestimate fit for grid-fitted
            // fonts, leaving the last glyphs past maxWidth where Draw's clip cuts them off.
            // Verify the fitted line's actual measured width and back off cleanly on word/grapheme boundaries.
            var width = Measure(graphics, prefix + paragraphBidi.NativeText.Substring(offset, charactersFitted), font, format);
            while (charactersFitted > minLength &&
                ExceedsVisibleWidth(graphics, font, format, paragraphBidi, offset, prefix, remaining, charactersFitted, width, maxWidth))
            {
                var backedOff = BackOffLineBreak(remaining, charactersFitted, minLength);
                if (backedOff >= charactersFitted)
                    break;
                charactersFitted = backedOff;
                width = Measure(graphics, prefix + paragraphBidi.NativeText.Substring(offset, charactersFitted), font, format);
            }

            var value = remaining[..charactersFitted];
            yield return new RawLine(value, start + offset, charactersFitted, width, RightToLeft: rightToLeft);
            offset += charactersFitted;
        }
    }

    private static bool ExceedsVisibleWidth(Graphics graphics, Font font, StringFormat format,
        TextBidiLevels paragraphBidi, int offset, string prefix, string remaining, int charactersFitted,
        float measuredWidth, double maxWidth)
    {
        if (measuredWidth <= maxWidth)
            return false;
        var visibleLength = charactersFitted;
        while (visibleLength > 0 && char.IsWhiteSpace(remaining[visibleLength - 1]))
            visibleLength--;
        if (visibleLength == 0)
            return false;
        if (visibleLength == charactersFitted)
            return true;
        return Measure(graphics, prefix + paragraphBidi.NativeText.Substring(offset, visibleLength), font, format) > maxWidth;
    }

    private static int BackOffLineBreak(string remaining, int charactersFitted, int minLength)
    {
        var end = charactersFitted;
        while (end > minLength && char.IsWhiteSpace(remaining[end - 1]))
            end--;

        // Prefer breaking after the previous whitespace (keeping the separator on the current line
        // so the wrapped word starts flush on the next line), provided visible text remains before it.
        var lastSpace = -1;
        for (var i = end - 1; i >= minLength; i--)
        {
            if (char.IsWhiteSpace(remaining[i]))
            {
                lastSpace = i;
                break;
            }
        }
        if (lastSpace > 0)
        {
            var hasVisibleBefore = false;
            for (var i = lastSpace - 1; i >= 0; i--)
            {
                if (!char.IsWhiteSpace(remaining[i]))
                {
                    hasVisibleBefore = true;
                    break;
                }
            }
            if (hasVisibleBefore && lastSpace + 1 < charactersFitted)
                return lastSpace + 1;
        }

        // Single overflowing word or CJK run: step back by one grapheme cluster.
        var prev = PreviousTextElementBoundary(remaining, charactersFitted - 1);
        return Math.Max(minLength, prev);
    }

    private static bool ContainsIsolates(string text) => text.AsSpan().IndexOfAnyInRange('\u2066', '\u2069') >= 0;

    private static IEnumerable<RawLine> RunLines(Graphics graphics, Font font, GdiFontFallback fallback, StringFormat format, string text,
        int start, TextBidiLevels bidi, double maxWidth)
    {
        var rtl = (bidi.BaseLevel & 1) != 0;
        using var opposite = CreateFormat(!rtl);
        var ltrFormat = rtl ? opposite : format;
        var rtlFormat = rtl ? format : opposite;
        // The primary font used for native break candidates can have different
        // advances from the resolved fallback runs used for drawing.
        var fullLine = ShapeRuns(graphics, fallback, ltrFormat, rtlFormat, text, bidi.LineLevels(0, text.Length));
        var naturalWidth = fullLine.Sum(run => run.Width);
        if (naturalWidth <= maxWidth)
        {
            yield return new RawLine(text, start, text.Length, naturalWidth, RightToLeft: rtl, BidiRuns: fullLine);
            yield break;
        }

        // Use GDI's word breaking with zero-width legacy controls as a break candidate only.
        // Resolved levels and directional run advances determine final position and fit.
        static string ForNativeBreaks(string value) => value.Replace('\u2066', '\u202a')
            .Replace('\u2067', '\u202b').Replace('\u2069', '\u202c');
        var native = ForNativeBreaks(bidi.NativeText);
        using var wrap = (StringFormat)format.Clone();
        wrap.FormatFlags = (wrap.FormatFlags & ~StringFormatFlags.NoWrap) | StringFormatFlags.LineLimit;
        var area = new SizeF(ToFloat(maxWidth), Math.Max(1, font.GetHeight(graphics) * 1.05f));
        var boundaries = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToArray();
        for (var first = 0; first + 1 < boundaries.Length;)
        {
            var offset = boundaries[first];
            var prefix = ForNativeBreaks(bidi.Prefix(offset));
            var fitted = 0;
            if (maxWidth > 0)
                graphics.MeasureString(prefix + native[offset..], font, area, wrap, out fitted, out _);
            var last = Array.BinarySearch(boundaries, offset + Math.Max(0, fitted - prefix.Length));
            if (last < 0) last = ~last - 1;
            last = Math.Max(last, first + 1);
            // Consume initial controls with the first visible grapheme even at width zero.
            var minimum = first + 1;
            while (minimum + 1 < boundaries.Length && TextBidiLevels.IsExplicitControl(text[boundaries[minimum - 1]]))
                minimum++;
            last = Math.Max(last, minimum);
            while (true)
            {
                var length = boundaries[last] - offset;
                var value = text.Substring(offset, length);
                var runs = ShapeRuns(graphics, fallback, ltrFormat, rtlFormat, value, bidi.LineLevels(offset, length));
                var width = runs.Sum(run => run.Width);
                if (width <= maxWidth || last == minimum)
                {
                    yield return new RawLine(value, start + offset, length, width, RightToLeft: rtl, BidiRuns: runs);
                    first = last;
                    break;
                }
                last--;
            }
        }
    }

    private static GdiBidiRun[] ShapeRuns(Graphics graphics, GdiFontFallback fallback, StringFormat ltr, StringFormat rtl,
        string text, sbyte[] levels)
    {
        var runs = new List<GdiBidiRun>();
        var boundaries = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToArray();
        for (var first = 0; first + 1 < boundaries.Length;)
        {
            var start = boundaries[first];
            var level = levels[start];
            var slot = fallback.Slot(text, start);
            var last = first + 1;
            while (last + 1 < boundaries.Length && levels[boundaries[last]] == level &&
                   fallback.Slot(text, boundaries[last]) == slot) last++;
            var length = boundaries[last] - start;
            var rightToLeft = (level & 1) != 0;
            // GDI+ draws U+2066–2069 as ordinary glyphs. UAX #9 has already
            // resolved their paragraph levels, so give GDI only a directional
            // shaping run. U+200B keeps consumed controls at their UTF-16 indices.
            var native = string.Create(length + 2, (text, start, rightToLeft), static (target, source) =>
            {
                target[0] = source.rightToLeft ? '\u202e' : '\u202d';
                for (var i = 1; i < target.Length - 1; i++)
                {
                    var value = source.text[source.start + i - 1];
                    target[i] = TextBidiLevels.IsExplicitControl(value) ? '\u200b' : value;
                }
                target[^1] = '\u202c';
            });
            var width = Math.Max(0, Measure(graphics, native, fallback.FontAt(slot), rightToLeft ? rtl : ltr));
            runs.Add(new GdiBidiRun(start, length, native, rightToLeft, 0, width, slot));
            first = last;
        }

        // UAX #9 L2. Keep native run order separate from logical source positions.
        var order = Enumerable.Range(0, runs.Count).ToArray();
        var maximum = runs.Select(run => (int)levels[run.Start]).DefaultIfEmpty(0).Max();
        var minimumOdd = runs.Where(run => run.RightToLeft).Select(run => (int)levels[run.Start]).DefaultIfEmpty(maximum + 1).Min();
        for (var level = maximum; level >= minimumOdd; level--)
            for (var i = 0; i < order.Length;)
            {
                if (levels[runs[order[i]].Start] < level) { i++; continue; }
                var begin = i++;
                while (i < order.Length && levels[runs[order[i]].Start] >= level) i++;
                Array.Reverse(order, begin, i - begin);
            }
        var left = 0f;
        foreach (var index in order)
        {
            var run = runs[index];
            runs[index] = run with { Left = left };
            left += run.Width;
        }
        return runs.ToArray();
    }

    private static IEnumerable<RawLine> GraphemeLines(Graphics graphics, Font font, StringFormat format,
        string text, int start, double maxWidth, bool rightToLeft)
    {
        var offsets = StringInfo.ParseCombiningCharacters(text);
        var value = string.Empty;
        var valueStart = start;
        var valueLength = 0;
        foreach (var offset in offsets)
        {
            var next = NextOffset(offsets, offset, text.Length);
            var part = text.Substring(offset, next - offset);
            var candidate = value + part;
            if (value.Length > 0 && Measure(graphics, candidate, font, format) > maxWidth)
            {
                yield return new RawLine(value, valueStart, valueLength,
                    Measure(graphics, value, font, format), RightToLeft: rightToLeft);
                value = part;
                valueStart = start + offset;
                valueLength = part.Length;
            }
            else
            {
                if (value.Length == 0) valueStart = start + offset;
                value = candidate;
                valueLength += part.Length;
            }
        }
        if (value.Length > 0 || text.Length == 0)
            yield return new RawLine(value, valueStart, valueLength,
                Measure(graphics, value, font, format), RightToLeft: rightToLeft);
    }

    private static RawLine Ellipsize(Graphics graphics, Font font, GdiFontFallback? fallback, StringFormat format, RawLine line,
        double maxWidth, TextLayoutTrimming trimming, TextBidiLevels bidi, int offset)
    {
        if (double.IsPositiveInfinity(maxWidth)) return line with { Trimmed = true };
        const string ellipsis = "…";
        var markerSlot = line.BidiRuns is null ? 0 : fallback!.Slot(ellipsis, 0);
        var ellipsisWidth = Measure(graphics, ellipsis, markerSlot == 0 ? font : fallback!.FontAt(markerSlot), format);
        if (ellipsisWidth > maxWidth)
            return line with { Text = string.Empty, Length = 0, Width = 0, Trimmed = true, NativePrefix = "", NativeBody = "", BidiRuns = null };
        var directionalEllipsis = line.RightToLeft ? "\u200f…" : ellipsis;
        var candidates = trimming == TextLayoutTrimming.WordEllipsis
            ? WordSegments(line.Text, line.Start).Select(part => part.Start - line.Start).ToArray()
            : StringInfo.ParseCombiningCharacters(line.Text);
        using var opposite = line.BidiRuns is not null ? CreateFormat(!line.RightToLeft) : null;
        for (var count = candidates.Length; count > 0; count--)
        {
            var length = count == candidates.Length ? line.Text.Length : candidates[count];
            var candidate = line.Text[..length].TrimEnd();
            var rendered = candidate + directionalEllipsis;
            if (opposite is not null)
            {
                var runs = ShapeRuns(graphics, fallback!, line.RightToLeft ? opposite : format,
                    line.RightToLeft ? format : opposite, candidate, bidi.LineLevels(offset, candidate.Length));
                var candidateWidth = runs.Sum(run => run.Width);
                if (candidateWidth + ellipsisWidth > maxWidth) continue;
                if (line.RightToLeft)
                    for (var i = 0; i < runs.Length; i++)
                        runs[i] = runs[i] with { Left = runs[i].Left + ellipsisWidth };
                var marker = new GdiBidiRun(candidate.Length, directionalEllipsis.Length,
                    "\u202d" + directionalEllipsis + "\u202c", line.RightToLeft,
                    line.RightToLeft ? 0 : candidateWidth, ellipsisWidth, markerSlot);
                return line with { Text = rendered, Length = candidate.Length, Width = candidateWidth + ellipsisWidth,
                    Trimmed = true, UsesDirectionalEllipsis = line.RightToLeft, BidiRuns = runs.Append(marker).ToArray() };
            }
            var nativeCandidate = (line.NativeBody ?? line.Text)[..candidate.Length];
            var nativeBody = nativeCandidate + TextBidiLevels.CloseControls(line.NativePrefix + nativeCandidate) + directionalEllipsis;
            var width = Measure(graphics, line.NativePrefix + nativeBody, font, format);
            if (width <= maxWidth)
                return line with { Text = rendered, Length = candidate.Length, Width = width, Trimmed = true,
                    UsesDirectionalEllipsis = line.RightToLeft, NativeBody = nativeBody };
        }
        return line with { Text = directionalEllipsis, Length = 0, Width = ellipsisWidth, Trimmed = true,
            UsesDirectionalEllipsis = line.RightToLeft, NativePrefix = "", NativeBody = directionalEllipsis, BidiRuns = null };
    }

    private static IEnumerable<RawLine> WordSegments(string text, int start)
    {
        var offsets = StringInfo.ParseCombiningCharacters(text);
        if (offsets.Length == 0) yield break;
        var segmentStart = offsets[0];
        var whitespace = char.IsWhiteSpace(text, segmentStart);
        for (var i = 1; i < offsets.Length; i++)
        {
            var currentWhitespace = char.IsWhiteSpace(text, offsets[i]);
            if (currentWhitespace == whitespace) continue;
            var value = text.Substring(segmentStart, offsets[i] - segmentStart);
            yield return new RawLine(value, start + segmentStart, value.Length, 0);
            segmentStart = offsets[i];
            whitespace = currentWhitespace;
        }
        var tail = text[segmentStart..];
        yield return new RawLine(tail, start + segmentStart, tail.Length, 0);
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
        yield return new Paragraph(text[start..], start);
    }

    private static int NextOffset(int[] offsets, int offset, int length)
    {
        var index = Array.BinarySearch(offsets, offset);
        return index + 1 < offsets.Length ? offsets[index + 1] : length;
    }

    private static int FirstTextElementLength(string text)
    {
        var offsets = StringInfo.ParseCombiningCharacters(text);
        return offsets.Length > 1 ? offsets[1] : text.Length;
    }

    private static int PreviousTextElementBoundary(string text, int proposed)
    {
        if (proposed >= text.Length) return text.Length;
        var offsets = StringInfo.ParseCombiningCharacters(text);
        var boundary = 0;
        foreach (var offset in offsets)
        {
            if (offset > proposed) break;
            boundary = offset;
        }
        return boundary > 0 ? boundary : FirstTextElementLength(text);
    }

    private static float Measure(Graphics graphics, string text, Font font, StringFormat format)
        => text.Length == 0 ? 0 : graphics.MeasureString(text, font, PointF.Empty, format).Width;

    private static StringFormat CreateFormat(bool rightToLeft)
    {
        // Keep each retained direction independent of the generic native format.
        // Dispose the temporary prototype instead of waiting for finalization.
        using var prototype = StringFormat.GenericTypographic;
        var format = (StringFormat)prototype.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip |
            StringFormatFlags.NoWrap;
        if (rightToLeft) format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        format.Alignment = StringAlignment.Near;
        format.LineAlignment = StringAlignment.Near;
        return format;
    }

    private static bool ResolveRightToLeft(string text, TextLayoutDirection direction)
        => (new TextBidiLevels(text, direction).BaseLevel & 1) != 0;

    private static float ToFloat(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value > float.MaxValue || value < -float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }
}
