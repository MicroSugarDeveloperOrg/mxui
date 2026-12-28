namespace MicroSugar.Mxui.DrawControls;

/// <summary>AOT-safe factory for a fresh drawing tree representing one borrowed data item.</summary>
public interface IDrawingDataTemplate
{
    IDrawingElement Create(object? item);
}
