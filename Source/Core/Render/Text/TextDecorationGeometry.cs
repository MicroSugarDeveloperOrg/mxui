using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Font/object boxes for decorations. Selection boxes deliberately keep the complete line height.</summary>
public static class TextDecorationGeometry
{
    // Keyed by this backend's layout, never shared between software/GPU contexts.
    // Values retain metrics only; no native font or layout is owned by the cache.
    private static readonly ConditionalWeakTable<TextLayout, LayoutCache> Cache = new();
    private sealed class LayoutCache
    {
        internal readonly Dictionary<FontDescriptor, (double Baseline, double Height)> FontMetrics = new();
        internal IReadOnlyList<Rect>? TrimmedPlainBounds;
    }

    public static IReadOnlyList<Rect> GetBounds(ITextLayoutContext context, TextLayout layout, int start, int length)
        => GetBoundsWithBaseline(context, layout, start, length).Select(item => item.Bounds).ToList().AsReadOnly();

    /// <summary>Font boxes with the line baseline each sits on (for a decoration drawn at the baseline).</summary>
    public static IReadOnlyList<(Rect Bounds, double Baseline)> GetBoundsWithBaseline(ITextLayoutContext context, TextLayout layout, int start, int length)
    {
        if (context is not ITextRangeGeometryContext geometry) throw new NotSupportedException("Text decorations require range geometry.");
        if (start < 0 || length < 0 || start > layout.Request.Text.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
        var result = new List<(Rect Bounds, double Baseline)>(); if (length == 0) return result;
        var hasTrimmedLine = HasTrimmedLine(layout.Metrics);
        void Add(int first, int count, FontDescriptor font, TextInlineObject? ink)
        {
            IReadOnlyList<Rect> rangeBounds;
            if (hasTrimmedLine)
            {
                if (layout is AdvancedTextLayout advanced)
                    rangeBounds = advanced.GetDecorationRangeBounds(geometry, first, count);
                else if (layout.Request.RichText is null && first == 0 && count == layout.Request.Text.Length)
                {
                    layout.VerifyGeometryAccess();
                    rangeBounds = GetTrimmedPlainTextLineBounds(context, layout);
                }
                else
                    rangeBounds = geometry.GetTextRangeBounds(layout, first, count);
            }
            else
                rangeBounds = geometry.GetTextRangeBounds(layout, first, count);
            if (rangeBounds.Count == 0) return;

            double baseline, height;
            if (ink is not null) { baseline = ink.Baseline; height = ink.Size.Height; }
            else
            {
                var cache = Cache.GetOrCreateValue(layout);
                lock (cache)
                {
                    if (!cache.FontMetrics.TryGetValue(font, out var metrics))
                    {
                        using var sample = context.CreateTextLayout(new TextLayoutRequest("Mg", font));
                        metrics = (sample.Metrics.FirstBaseline, sample.Metrics.Size.Height);
                        if (cache.FontMetrics.Count >= 64) cache.FontMetrics.Clear();
                        cache.FontMetrics.Add(font, metrics);
                    }
                    (baseline, height) = metrics;
                }
            }
            foreach (var rect in rangeBounds)
            {
                var line = layout.Metrics.Lines.FirstOrDefault(item => rect.Top < item.Top + item.Height && rect.Bottom > item.Top);
                result.Add((new Rect(rect.X, line.Baseline - baseline, rect.Width, height), line.Baseline));
            }
        }
        if (layout.Request.RichText is { } rich)
        {
            var offset = 0;
            foreach (var run in rich.Runs)
            {
                var left = Math.Max(start, offset); var right = Math.Min(start + length, offset + run.Text.Length);
                if (right > left) Add(left, right - left, run.Style.Font ?? layout.Request.Style, run.InlineObject);
                offset += run.Text.Length; if (offset >= start + length) break;
            }
        }
        else Add(start, length, layout.Request.Style, null);
        return result.AsReadOnly();
    }

    private static bool HasTrimmedLine(TextLayoutMetrics metrics)
    {
        foreach (var line in metrics.Lines)
            if (line.IsTrimmed) return true;
        return false;
    }

    private static IReadOnlyList<Rect> GetTrimmedPlainTextLineBounds(ITextLayoutContext context, TextLayout layout)
    {
        var cache = Cache.GetOrCreateValue(layout);
        lock (cache)
        {
            if (cache.TrimmedPlainBounds is { } cached) return cached;
        }
        var metrics = layout.Metrics;
        var request = layout.Request;
        var boxes = new List<Rect>(metrics.LineCount);
        foreach (var line in metrics.Lines)
        {
            if (line.Top + line.Height > metrics.Size.Height + 0.001 || line.Width <= 0) continue;
            if (!line.IsTrimmed)
            {
                boxes.Add(new Rect(line.Left, line.Top, line.Width, line.Height));
                continue;
            }
            if (line.TextLength <= 0) continue;
            var rtl = IsRightToLeftLine(request, line);
            var visibleText = request.Text.Substring(line.TextStart, line.TextLength);
            using var probe = context.CreateTextLayout(new TextLayoutRequest(visibleText, request.Style,
                direction: rtl ? TextLayoutDirection.RightToLeft : TextLayoutDirection.LeftToRight,
                language: request.Language));
            var visibleWidth = probe.Metrics.Lines.Count > 0 ? probe.Metrics.Lines[0].Width : probe.Metrics.Size.Width;
            visibleWidth = Math.Min(line.Width, Math.Max(0, visibleWidth));
            if (visibleWidth <= 0) continue;
            var left = rtl ? line.Left + line.Width - visibleWidth : line.Left;
            boxes.Add(new Rect(left, line.Top, visibleWidth, line.Height));
        }
        var result = boxes.AsReadOnly();
        lock (cache) return cache.TrimmedPlainBounds ??= result;
    }

    private static bool IsRightToLeftLine(TextLayoutRequest request, in TextLineMetrics line)
    {
        if (request.Direction == TextLayoutDirection.RightToLeft) return true;
        if (request.Direction == TextLayoutDirection.LeftToRight) return false;
        var text = request.Text;
        var start = line.TextStart;
        while (start > 0 && text[start - 1] is not ('\r' or '\n')) start--;
        var end = line.TextStart + line.TextLength;
        while (end < text.Length && text[end] is not ('\r' or '\n')) end++;
        return (new TextBidiLevels(text.Substring(start, end - start), TextLayoutDirection.Auto).BaseLevel & 1) != 0;
    }
}
