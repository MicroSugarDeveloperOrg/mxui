namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional factory context for declaration-scope resources; no runtime member discovery.</summary>
public interface IDrawingContextualDataTemplate : IDrawingDataTemplate
{
    IDrawingElement Create(object? item, IDrawingElement host);
}
