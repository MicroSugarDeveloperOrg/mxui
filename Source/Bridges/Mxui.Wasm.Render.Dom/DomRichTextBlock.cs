using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession : IDrawingRichTextBlockPresentationContext
{
    internal Dictionary<int, DrawingTextBlock>? RichTextBlocks { get; init; }

    private static bool SupportsRichTextBlock(DrawingTextBlock block)
        => (block.GetType() == typeof(DrawingTextBlock) || block.GetType() == typeof(DrawingSelectableTextBlock)) &&
            block is { RichText: not null, CacheMode: null } &&
            block.SelectionBrush is null or SolidColorBrush && block.SelectionForegroundBrush is null or SolidColorBrush;

    public bool TryPresentRichTextBlock(DrawingTextBlock block, TextLayout layout, Brush foreground)
    {
        if (!SupportsRichTextBlock(block) || layout.Request is not { RichText: { } document } request) return false;
        foreground = block.ResolveBrushPresentation(foreground) ?? foreground;
        var paintInheritedInk = foreground is not SolidColorBrush;
        // Native selection colors must be able to replace the selected glyph ink.
        if (paintInheritedInk && block.SelectionForegroundBrush is not null) return false;
        var fallback = DrawingTextBrush.SolidColor(foreground);

        var id = block.IsSelectable ? NativeSemantics?.GetElementId(block) ?? 0 : 0;
        if (block.IsSelectable && id == 0) return false;
        var packet = new StringBuilder();
        var inline = new List<(TextInlineObject Ink, Color Foreground)>();
        var widgets = new List<(DrawingInlineUIContainer.Placeholder Slot, Point Position)>();
        var runIndex = 0;
        var runStart = 0;
        // Standard text still flows inside each measured DOM line. Custom
        // paragraphs also need the shaped fragments' expanded spaces and markers.
        var needsFragments = request.ParagraphOptions is not null ||
            document.Runs.Any(run => run.InlineObject is DrawingInlineUIContainer.Placeholder ||
                run.Style.HorizontalScale != 1 || run.Style.FontVariant != TextRunFontVariant.Normal);
        var fragments = needsFragments && layout is AdvancedTextLayout composed ? composed.GetParagraphFragments() : null;
        var fragmentIndex = 0;
        var paragraphEnd = -1;
        var direction = request.Direction;
        for (var lineIndex = 0; lineIndex < layout.Metrics.Lines.Count; lineIndex++)
        {
            var line = layout.Metrics.Lines[lineIndex];
            if (line.TextStart > paragraphEnd)
            {
                paragraphEnd = document.Text.IndexOfAny(['\r', '\n'], line.TextStart);
                if (paragraphEnd < 0) paragraphEnd = document.Text.Length;
                if (request.Direction == TextLayoutDirection.Auto)
                    direction = new TextBidiParagraph(document.Text.Substring(line.TextStart, paragraphEnd - line.TextStart)).Direction;
            }
            packet.Append("line\t").Append(line.TextStart.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(line.TextLength.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(DomPresentation.Number(line.OuterLeft)).Append('\t').Append(DomPresentation.Number(line.Top)).Append('\t')
                .Append(direction == TextLayoutDirection.RightToLeft ? "rtl" : "ltr");
            if (fragments is not null)
                packet.Append('\t').Append(DomPresentation.Number(line.WidthIncludingTrailingWhitespace)).Append('\t').Append(DomPresentation.Number(line.Height));
            packet.Append('\n');
            if (fragments is not null)
            {
                while (fragmentIndex < fragments.Count && fragments[fragmentIndex].Line == lineIndex)
                {
                    var fragment = fragments[fragmentIndex++];
                    packet.Append("piece\t").Append(DomPresentation.Number(fragment.Bounds.X - line.OuterLeft)).Append('\t')
                        .Append(DomPresentation.Number(fragment.Bounds.Y - line.Top)).Append('\t')
                        .Append(DomPresentation.Number(fragment.Bounds.Width)).Append('\t')
                        .Append(DomPresentation.Number(fragment.Bounds.Height)).Append('\t')
                        .Append(fragment.IsRightToLeft ? "rtl" : "ltr").Append('\t')
                        .Append(DomPresentation.Number(fragment.LetterSpacing)).Append('\t')
                        .Append(DomPresentation.Number(fragment.HorizontalScale)).Append('\t')
                        .Append(fragment.Uppercase ? "uppercase" : "").Append('\n');
                    if (fragment.Marker is { } marker)
                    {
                        packet.Append(marker == "…" ? "ellipsis\t" : "hyphen\t");
                        DomPresentation.AppendRichRun(packet, marker, new(fragment.Font, fragment.MarkerColor), null, 1);
                    }
                    else AppendSource(fragment.Start, fragment.Length, fragment.Font, new Point(fragment.Bounds.X, fragment.Bounds.Y));
                }
            }
            else
            {
                var styleAtEnd = AppendSource(line.TextStart, line.TextLength);
                if (line.IsTrimmed)
                {
                    packet.Append("ellipsis\t");
                    DomPresentation.AppendRichRun(packet, "…", styleAtEnd ?? new(), null, 1);
                }
            }
        }

        TextRunStyle? AppendSource(int start, int length, FontDescriptor? projectedFont = null, Point? projectedOrigin = null)
        {
            var end = start + length;
            TextRunStyle? lastStyle = null;
            while (runIndex < document.Runs.Count)
            {
                var run = document.Runs[runIndex];
                var runEnd = runStart + run.Text.Length;
                if (runStart >= end)
                {
                    if (length == 0) lastStyle = run.Style;
                    break;
                }
                var first = Math.Max(start, runStart);
                var count = Math.Min(end, runEnd) - first;
                if (count > 0)
                {
                    if (run.InlineObject is DrawingInlineUIContainer.Placeholder widget && projectedOrigin is { } at)
                    {
                        packet.Append("widget\t");
                        widgets.Add((widget, at));
                    }
                    else
                    {
                        packet.Append("run\t");
                        if (run.InlineObject is { } ink) inline.Add((ink, run.Style.Color ?? fallback));
                    }
                    var style = projectedFont is not null && run.InlineObject is null ? run.Style with { Font = projectedFont } : run.Style;
                    DomPresentation.AppendRichRun(packet, run.Text.Substring(first - runStart, count), style, run.InlineObject, 1);
                    lastStyle = run.Style;
                }
                if (runEnd > end) break;
                runIndex++;
                runStart = runEnd;
            }
            return lastStyle;
        }

        var font = request.Style;
        var style = string.Join("\t", new[] { WasmFonts.FamilyList(font) ?? "sans-serif",
            DomPresentation.Number(font.FontSize) + "px", font.Weight.ToOpenTypeWeight().ToString(CultureInfo.InvariantCulture),
            font.Style == FontStyle.Italic ? "italic" : "normal", paintInheritedInk ? "transparent" : DomPresentation.Css(foreground), request.Language ?? "",
            block.SelectionBrush is null ? "" : DomPresentation.Css(block.SelectionBrush),
            block.SelectionForegroundBrush is null ? "" : DomPresentation.Css(block.SelectionForegroundBrush) }
            .Concat(DomPresentation.FontTypography(font)).Select(Uri.EscapeDataString));
        if (!DomInterop.BeginRichTextBlock(ImmediateSession, id, block.LayoutRect.Width, block.LayoutRect.Height,
            block.IsSemanticEnabled, style, packet.ToString())) return false;
        try
        {
            for (var index = 0; index < inline.Count; index++)
            {
                var (ink, color) = inline[index];
                DomInterop.BeginRichTextBlockInk(ImmediateSession, index);
                try
                {
                    using var state = Save();
                    ink.Draw(this, Point.Zero, color);
                }
                finally { DomInterop.EndRichTextBlockInk(ImmediateSession); }
            }
        }
        finally { DomInterop.EndRichTextBlock(ImmediateSession); }
        // Keep one selectable text tree. Only the inherited foreground ink
        // needs the normal brush painter; explicit run colors and atoms own
        // their ink in the DOM block.
        var size = layout.Metrics.Size;
        if (paintInheritedInk && size.Width > 0 && size.Height > 0)
        {
            var bounds = new Rect(size);
            using var mask = PushTextMask(layout, Point.Zero, bounds);
            DrawingBrushPainter.FillRectangle(mask.Context, bounds, foreground);
        }
        // The shared host arranges each live control at its laid-out slot and
        // owns the child's template, input, and focus independently of the text.
        foreach (var (slot, position) in widgets) slot.Draw(this, position, fallback);
        if (id > 0 && RichTextBlocks is { } blocks) blocks[id] = block;
        return true;
    }
}

internal static partial class DomInterop
{
    [JSImport("beginRichTextBlock", WasmDrawingInterop.Module)]
    internal static partial bool BeginRichTextBlock(JSObject session, int id, double width, double height, bool selectable, string style, string packet);
    [JSImport("endRichTextBlock", WasmDrawingInterop.Module)]
    internal static partial void EndRichTextBlock(JSObject session);
    [JSImport("beginRichTextBlockInk", WasmDrawingInterop.Module)]
    internal static partial void BeginRichTextBlockInk(JSObject session, int index);
    [JSImport("endRichTextBlockInk", WasmDrawingInterop.Module)]
    internal static partial void EndRichTextBlockInk(JSObject session);
}
