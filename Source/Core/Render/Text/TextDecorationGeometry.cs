using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Font/object boxes for decorations. Selection boxes deliberately keep the complete line height.</summary>
public static class TextDecorationGeometry
{
    // Keyed by this backend's layout, never shared between software/GPU contexts.
    // Values retain metrics only; no native font or layout is owned by the cache.
    private static readonly ConditionalWeakTable<TextLayout, Dictionary<FontDescriptor, (double Baseline, double Height)>> Metrics = new();
    public static IReadOnlyList<Rect> GetBounds(ITextLayoutContext context, TextLayout layout, int start, int length)
        => GetBoundsWithBaseline(context, layout, start, length).Select(item => item.Bounds).ToList().AsReadOnly();

    /// <summary>Font boxes with the line baseline each sits on (for a decoration drawn at the baseline).</summary>
    public static IReadOnlyList<(Rect Bounds, double Baseline)> GetBoundsWithBaseline(ITextLayoutContext context, TextLayout layout, int start, int length)
    {
        if (context is not ITextRangeGeometryContext geometry) throw new NotSupportedException("Text decorations require range geometry.");
        if (start < 0 || length < 0 || start > layout.Request.Text.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
        var result = new List<(Rect Bounds, double Baseline)>(); if (length == 0) return result;
        void Add(int first, int count, FontDescriptor font, TextInlineObject? ink)
        {
            double baseline, height;
            if (ink is not null) { baseline = ink.Baseline; height = ink.Size.Height; }
            else
            {
                var cache = Metrics.GetOrCreateValue(layout);
                lock (cache)
                {
                    if (!cache.TryGetValue(font, out var metrics))
                    {
                        using var sample = context.CreateTextLayout(new TextLayoutRequest("Mg", font));
                        metrics = (sample.Metrics.FirstBaseline, sample.Metrics.Size.Height);
                        if (cache.Count >= 64) cache.Clear(); cache.Add(font, metrics);
                    }
                    (baseline, height) = metrics;
                }
            }
            foreach (var rect in geometry.GetTextRangeBounds(layout, first, count))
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
}
