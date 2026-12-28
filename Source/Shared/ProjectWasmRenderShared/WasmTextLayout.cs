using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using MicroSugar.Mxui.Rendering;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

/// <summary>
/// Canvas2D text layout lease. Cache eviction cannot invalidate a retained control layout.
/// </summary>
internal sealed class WasmTextLayout : TextLayout
{
    private readonly RenderSurfaceInfo? _shapedFor;
    protected override bool IsSurfaceCurrent => _owner is not SurfaceLayoutLifetime lifetime ||
        lifetime.Info is { } live && live.Generation == _generation &&
        _shapedFor is { } shaped && live.ScaleX == shaped.ScaleX && live.ScaleY == shaped.ScaleY;

    protected override void ValidateGeometryGeneration()
    {
        if (_owner is SurfaceLayoutLifetime lifetime) lifetime.Validate(_generation);
    }

    private readonly object _owner;
    private readonly long _generation;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private WasmTextLayoutCache.Entry? _entry;

    private WasmTextLayout(TextLayoutRequest request, WasmTextLayoutCache.Entry entry,
        object owner, long generation) : base(request, entry.Metrics)
    {
        entry.Retain();
        _entry = entry;
        _shapedFor = (owner as SurfaceLayoutLifetime)?.Info;
        _owner = owner;
        _generation = generation;
    }

    /// <summary>
    /// Acquire a reference independent of the cache's reference.
    /// </summary>
    internal static WasmTextLayout Borrow(TextLayoutRequest request, WasmTextLayoutCache.Entry entry,
        object owner, long generation)
        => new(request, entry, owner, generation);

    private static IEnumerable<(int Start, string Text)> Paragraphs(string text)
    {
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\r' && text[i] != '\n') continue;
            yield return (start, text.Substring(start, i - start));
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        yield return (start, text.Substring(start));
    }
    private static bool RequiresParagraphBidiMetadata(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if ((uint)(ch - 0x0590) <= (0x08FF - 0x0590) || (uint)(ch - 0x200E) <= (0x2069 - 0x200E) || ch >= 0xD800)
                return true;
        }
        return false;
    }
    internal static string ParagraphBidiJson(TextLayoutRequest request)
        => request.Direction != TextLayoutDirection.RightToLeft && !RequiresParagraphBidiMetadata(request.Text)
            ? ""
            : ParagraphBidiJsonSlow(request);
    private static string ParagraphBidiJsonSlow(TextLayoutRequest request)
        => "[" + string.Join(",", Paragraphs(request.Text).Select(p =>
        {
            var bidi = new TextBidiLevels(p.Text, request.Direction);
            var normalized = bidi.NativeText;
            var nativeJson = normalized == p.Text ? "" : ",\"" + JsonEncodedText.Encode(normalized).ToString() + "\"";
            return "[" + p.Start.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                (bidi.BaseLevel + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + nativeJson + "]";
        })) + "]";
    private static string LineBidiJson(TextLayoutRequest request, TextLayoutMetrics metrics)
    {
        var paragraphs = Paragraphs(request.Text).Select(p => (p.Start,
            Bidi: new TextBidiLevels(p.Text, request.Direction))).ToArray();
        return "[" + string.Join(",", metrics.Lines.Select(line =>
        {
            var paragraph = paragraphs.Last(p => p.Start <= line.TextStart);
            return "[" + paragraph.Bidi.BaseLevel.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",[" +
                string.Join(",", paragraph.Bidi.LineLevels(line.TextStart - paragraph.Start, line.TextLength)
                    .Select(level => level.ToString(System.Globalization.CultureInfo.InvariantCulture))) + "]]";
        })) + "]";
    }

    internal JSObject GetNative(object owner, long generation)
        => GetEntry(owner, generation).Native;

    internal WasmTextLayoutCache.Entry GetEntry(object owner, long generation)
    {
        CheckThread();
        ThrowIfDisposed();
        if (!ReferenceEquals(owner, _owner))
            throw new ArgumentException("The text layout belongs to a different render host.");
        if (generation != _generation)
            throw new InvalidOperationException("The text layout belongs to an obsolete surface generation.");
        return _entry!;
    }

    protected override ITextGeometry? CreateGeometryCore()
    {
        try { return Geometry(_owner, _generation); }
        catch (NotSupportedException) { return null; }
    }

    private TextGeometry? _geometry;
    private TextGeometry Geometry(object owner, long generation)
    {
        var native = GetNative(owner, generation);
        if (_geometry is not null) return _geometry;
        // Validate visibility before requesting native geometry.
        TextGeometry.ValidateLines(Request, Metrics);
        using var document = JsonDocument.Parse(WasmDrawingInterop.GetTextGeometryJson(native, LineBidiJson(Request, Metrics)));
        var cells = document.RootElement.EnumerateArray().Select(line =>
            (IReadOnlyList<TextGeometryCell>)line.EnumerateArray().Select(cell => new TextGeometryCell(
                cell.GetProperty("start").GetInt32(), cell.GetProperty("end").GetInt32(),
                cell.GetProperty("leading").GetDouble(), cell.GetProperty("trailing").GetDouble())).ToArray()).ToArray();
        return _geometry = new TextGeometry(Request, Metrics, index => cells[index],
            index => Metrics.Lines[index].Left,
            Request.LineHeight ?? Request.Style.FontSize);
    }
    internal Rect GetCaretBounds(object owner, long generation, TextCaretPosition position)
        => Geometry(owner, generation).Caret(position);
    internal TextHitTestResult HitTestText(object owner, long generation, Point point)
        => Geometry(owner, generation).Hit(point);
    internal IReadOnlyList<Rect> GetTextRangeBounds(object owner, long generation, int start, int length)
        => Geometry(owner, generation).Range(start, length);

    protected override void DisposeCore()
    {
        CheckThread();
        var entry = _entry;
        _entry = null;
        entry?.Release();
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Text layouts must be accessed on the browser UI thread.");
    }
}
