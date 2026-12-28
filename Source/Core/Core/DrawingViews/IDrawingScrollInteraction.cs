namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingScrollInteraction
{
    bool IsInertiaEnabled { get; set; }
    double InertiaFriction { get; set; }
    bool IsInertiaActive { get; }
    void StopInertia();
}
