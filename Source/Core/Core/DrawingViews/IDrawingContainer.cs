namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed drawing children; independent of style support (a layer is also a container).</summary>
public interface IDrawingContainer : IDrawingElement
{
    /// <summary>Construct once with this container as owner. Maintains reference-identity membership and Parent links.</summary>
    IDrawingElementCollection Children { get; }
}
