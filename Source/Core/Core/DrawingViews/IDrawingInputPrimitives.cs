using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingSwitch : IDrawingToggleButton { bool IsLoading { get; set; } }
public interface IDrawingRepeatButton : IDrawingButton { int Delay { get; set; } int Interval { get; set; } }
public interface IDrawingThumb : IDrawingTemplatedControl
{
    bool IsDragging { get; }
    void CancelDrag();
    event EventHandler<DragStartedEventArgs>? DragStarted;
    event EventHandler<DragDeltaEventArgs>? DragDelta;
    event EventHandler<DragCompletedEventArgs>? DragCompleted;
}
public interface IDrawingScrollBar : IDrawingSlider { double ViewportSize { get; set; } }
