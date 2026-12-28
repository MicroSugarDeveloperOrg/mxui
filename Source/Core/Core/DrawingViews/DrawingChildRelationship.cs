namespace MicroSugar.Mxui.DrawControls;

/// <summary>Parent links maintained by an <see cref="IDrawingElementCollection"/> implementation.</summary>
[Flags]
public enum DrawingChildRelationship
{
    Visual = 1,
    Logical = 2,
    VisualAndLogical = Visual | Logical,
}
