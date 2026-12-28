namespace MicroSugar.Mxui.DrawControls;

public enum DrawingFlowDirection { LeftToRight, RightToLeft }
public interface IDrawingFlowDirection { DrawingFlowDirection FlowDirection { get; set; } }

/// <summary>Layout mirrors coordinates, never the rendered glyphs, images or transforms.
/// Foreign layout implementations can use the same logical/physical conversion.</summary>
public static class DrawingFlowLayout
{
    public static bool IsRightToLeft(IDrawingElement? element) => element is IDrawingFlowDirection { FlowDirection: DrawingFlowDirection.RightToLeft };
    public static Rect ConvertSlot(IDrawingElement? parent, Rect slot) => IsRightToLeft(parent)
        ? new Rect(parent!.LayoutRect.Width - slot.X - slot.Width, slot.Y, slot.Width, slot.Height) : slot;
    /// <summary>Use for popup, adorner and other rectangles already calculated in physical parent coordinates.</summary>
    public static void ArrangePhysical(IDrawingElement child, Rect slot) => child.Arrange(ConvertSlot(child.VisualParent, slot));
    public static int HorizontalStep(IDrawingElement element, int physicalStep) => IsRightToLeft(element) ? -physicalStep : physicalStep;
    public static MicroSugar.Mxui.Input.Key LogicalKey(IDrawingElement element, MicroSugar.Mxui.Input.Key key) => IsRightToLeft(element) ? key switch {
        MicroSugar.Mxui.Input.Key.Left => MicroSugar.Mxui.Input.Key.Right,
        MicroSugar.Mxui.Input.Key.Right => MicroSugar.Mxui.Input.Key.Left, _ => key } : key;
}
