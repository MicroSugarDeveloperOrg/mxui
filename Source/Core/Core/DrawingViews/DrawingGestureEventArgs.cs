namespace MicroSugar.Mxui.DrawControls;

public enum DrawingGesturePhase { Started, Updated, Completed, Cancelled }
/// <summary>Incremental DIP translation, scale ratio and rotation radians for an identified contact set.</summary>
public sealed class DrawingGestureEventArgs(DrawingGesturePhase phase, Point center, Point translation, double scale, double rotation, int contacts) : EventArgs
{
    public DrawingGesturePhase Phase { get; } = phase;
    public Point Center { get; } = center;
    public Point Translation { get; } = translation;
    public double Scale { get; } = scale;
    public double Rotation { get; } = rotation;
    public int Contacts { get; } = contacts;
    public bool Handled { get; set; }
}
