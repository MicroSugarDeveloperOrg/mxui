namespace MicroSugar.Mxui.DrawControls;

/// <summary>Owns borrowed logical-only children independently of visual presentation.</summary>
public interface IDrawingLogicalContainer : IDrawingElement
{
    /// <summary>Changes logical ownership only; does not load, unload, draw or dispose children.</summary>
    IDrawingElementCollection LogicalOnlyChildren { get; }
}
