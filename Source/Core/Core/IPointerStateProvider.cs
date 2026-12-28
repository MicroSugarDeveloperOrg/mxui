using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

public interface IPointerStateProvider
{
    PointerState? Current { get; }
    bool HasGlobalReading { get; }
    void UpdateFromPointerEvent(PointerEventArgs e);
    void UpdateFromGestureEvent(GestureType type, GesturePhase phase, double? scale = null, double? rotation = null, double? deltaX = null, double? deltaY = null);
}
