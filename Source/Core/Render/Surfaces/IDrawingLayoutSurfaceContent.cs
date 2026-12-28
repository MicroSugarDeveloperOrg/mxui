namespace MicroSugar.Mxui.Rendering;

/// <summary>Receives the borrowed layout feature source before the first measure.
/// Selection is local to the mounted surface; detaching clears it.</summary>
public interface IDrawingLayoutSurfaceContent
{
    void SetLayoutSurface(IRenderSurface? surface);
}

internal interface IDrawingPreShowLayout
{
    void MeasureBeforeShow(Action measure);
}
