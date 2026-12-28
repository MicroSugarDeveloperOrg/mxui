namespace MicroSugar.Mxui.DrawControls;

/// <summary>Styleable absolute-layout container. Child rectangles are parent-local; children are borrowed.</summary>
public class DrawingPanel : DrawingControl, IDrawingContainer
{
    public override Type? ChildClipStateOwner => typeof(DrawingPanel);
    public DrawingElementCollection Children { get; }
    IDrawingElementCollection IDrawingContainer.Children => Children;
    public DrawingPanel() : this(DrawingChildRelationship.VisualAndLogical) { }
    protected DrawingPanel(DrawingChildRelationship relationships) => Children = new DrawingElementCollection(this, relationships);
}
