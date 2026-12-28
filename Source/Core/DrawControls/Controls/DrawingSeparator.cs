namespace MicroSugar.Mxui.DrawControls;

/// <summary>A non-interactive, lookless separator. Its line and spacing are supplied by a theme.</summary>
public class DrawingSeparator : DrawingTemplatedControl
{
    public DrawingSeparator() { Focusable = false; IsHitTestVisible = false; }
}
