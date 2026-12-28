namespace MicroSugar.Mxui.Rendering;

/// <summary>Physical pixels per local drawing unit, including the current transform.</summary>
public interface IDrawingRasterScaleContext : IDrawingContext
{
    Point RasterScale { get; }
}
