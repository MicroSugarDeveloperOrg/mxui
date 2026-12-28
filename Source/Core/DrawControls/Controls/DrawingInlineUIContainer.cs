using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML InlineUIContainer: an element flowing inside a text block's text. The text reserves a placeholder of
/// the child's measured size whose bottom sits on the baseline; the hosting <see cref="DrawingTextBlock"/> measures the
/// child, makes it its visual and logical child, and arranges it where the text engine placed the placeholder.
/// </summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Child))]
public sealed class DrawingInlineUIContainer : DrawingInline
{
    public static readonly BindableProperty<DrawingInlineUIContainer, DrawingElement?> ChildProperty =
        BindableProperty<DrawingInlineUIContainer, DrawingElement?>.Create(nameof(Child), null);
    /// <summary>The element shown inline.</summary>
    public DrawingElement? Child { get => GetValue(ChildProperty); set => SetValue(ChildProperty, value); }

    public DrawingInlineUIContainer() { }
    public DrawingInlineUIContainer(DrawingElement child) => Child = child;

    /// <summary>Size reserved in the text (the child's desired size, set by the host before flattening).</summary>
    internal Size ReservedSize { get; set; }
    /// <summary>Top-left of the placeholder in text block coordinates at the last draw; null when it was not drawn
    /// (trimmed or clipped away by the text engine).</summary>
    internal Point? DrawnAt { get; private set; }
    internal bool DrawnThisFrame { get; private set; }
    internal void BeginFrame() => DrawnThisFrame = false;
    internal void EndFrame() { if (!DrawnThisFrame) DrawnAt = null; }

    internal override void Flatten(List<RichTextRun> runs, InlineFormat inherited, FontDescriptor baseFont)
    {
        if (Child is not { } child) return;
        // Standard TextBlock.BaselineOffset on the inline element: its baseline that far from its top; 0 puts its
        // bottom on the baseline.
        var offset = child.GetValue(DrawingTextElement.BaselineOffsetProperty);
        runs.Add(new RichTextRun("￼", Resolve(inherited).ToStyle(baseFont), new Placeholder(this, ReservedSize, offset == 0 ? ReservedSize.Height : Math.Min(Math.Max(offset, 0), ReservedSize.Height))));
    }

    /// <summary>Reserves space and reports where the text engine put it; the child element draws itself.
    /// Not scaled by the system text scale (the child scales its own text).</summary>
    internal sealed class Placeholder(DrawingInlineUIContainer owner, Size size, double baseline) : TextInlineObject(size, baseline)
    {
        public override void Draw(IDrawingContext context, Point origin, Color foreground)
        { if (SnapshotTextLayouts.IsActive) return; owner.DrawnAt = origin; owner.DrawnThisFrame = true; }
    }
}
