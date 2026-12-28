using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

// One immutable source/scaled snapshot per control; never owns native font handles.
internal sealed class RichTextScaleCache
{
    private RichTextDocument? source, scaled;
    private double factor;
    internal void Clear() { source = scaled = null; }
    internal RichTextDocument? Get(RichTextDocument? document, double scale)
    {
        if (document is null || scale == 1) return document;
        if (ReferenceEquals(document, source) && scale == factor) return scaled;
        scaled = new RichTextDocument(document.Runs.Select(run => new RichTextRun(run.Text,
            run.Style.Font is { } font ? run.Style with { Font = font.Scale(scale) } : run.Style,
            run.InlineObject is DrawingInlineUIContainer.Placeholder ? run.InlineObject : run.InlineObject?.Scale(scale))));
        source = document; factor = scale; return scaled;
    }
}
