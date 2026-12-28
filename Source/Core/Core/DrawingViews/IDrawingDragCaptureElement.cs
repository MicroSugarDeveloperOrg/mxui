namespace MicroSugar.Mxui.DrawControls;

/// <summary>A captured drag needs release coordinates even when released outside its original leaf.</summary>
public interface IDrawingDragCaptureElement
{
    bool IsPointerDragging { get; }
}
