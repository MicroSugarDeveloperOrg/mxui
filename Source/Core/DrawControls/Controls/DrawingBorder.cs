namespace MicroSugar.Mxui.DrawControls;

/// <summary>Decorator with brush-based fill and border. Inherited
/// <see cref="DrawingElement.ClipToBounds"/> enables/disables subtree clipping;
/// nonzero CornerRadius uses the rounded outline. Explicit Clip remains independent.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Child))]
public partial class DrawingBorder : DrawingDecorator, IDrawingBorder
{
    public override Type? ChildClipStateOwner => typeof(DrawingBorder);
    protected override bool DrawOwnBackground => true;
    protected override void OnDraw(MicroSugar.Mxui.Rendering.IDrawingContext context)
    {
        base.OnDraw(context);
        // Descendant fills must stop at the inner contour, otherwise their
        // square corners paint over the curved border's inner stroke.
        if (!ClipToBounds || CornerRadius.IsZero || BorderThickness.IsZero ||
            (context is not MicroSugar.Mxui.Rendering.IRoundedRectangleClipDrawingContext &&
             context is not MicroSugar.Mxui.Rendering.IPathClipDrawingContext)) return;
        var b = BorderThickness;
        var bounds = new Rect(b.Left, b.Top, Math.Max(0, LayoutRect.Width - b.Horizontal), Math.Max(0, LayoutRect.Height - b.Vertical));
        // A compressed layout can consume the entire inner area with the border.
        // Empty path geometry is invalid; an empty rectangle is the drawing contract's
        // explicit clip-all operation (returning without a clip would leak the child).
        if (bounds.IsEmpty) { context.ClipRectangle(bounds); return; }
        var radius = CornerRadius.Deflate(b);
        MicroSugar.Mxui.Rendering.DrawingRoundedRectangle.ClipOrPath(context, bounds, radius);
    }
}
