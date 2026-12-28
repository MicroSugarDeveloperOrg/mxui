namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable, reusable filled geometry. Contains no native resources.
/// Consumers snapshot custom implementations when accepting them.</summary>
public interface IDrawingGeometry : IDrawingPath
{
    DrawingFillRule FillRule { get; }
    Rect? Bounds { get; }
}
