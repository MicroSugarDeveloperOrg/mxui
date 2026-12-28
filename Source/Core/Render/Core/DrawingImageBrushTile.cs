namespace MicroSugar.Mxui.Rendering;

/// <summary>One resolved image-brush tile before clipping to the filled shape.</summary>
public readonly struct DrawingImageBrushTile
{
    internal DrawingImageBrushTile(Rect source, Rect destination, bool flipX, bool flipY)
    {
        Source = source;
        Destination = destination;
        FlipX = flipX;
        FlipY = flipY;
    }

    public Rect Source { get; }
    public Rect Destination { get; }
    public bool FlipX { get; }
    public bool FlipY { get; }
}

