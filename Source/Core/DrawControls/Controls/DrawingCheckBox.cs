namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless three-state check box. Its optional theme supplies the indicator.</summary>
public class DrawingCheckBox : DrawingToggleButton, IDrawingCheckBox
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingCheckBox);
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.CheckBox;
}
