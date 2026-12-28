namespace MicroSugar.Mxui.DrawControls;

public enum DrawingSpinSlot { Indicator, Description }

/// <summary>Optional template projection of a loading indicator or description. No theme dependency.</summary>
public interface IDrawingSpinPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingSpinPresentationContext context);
    void Clear();
    void Synchronize();
}

public interface IDrawingSpinPresentationContext
{
    bool IsActive { get; }
    DrawingSpinSlot Slot { get; }
    object? Content { get; }
    IDrawingDataTemplate? ContentTemplate { get; }
}
