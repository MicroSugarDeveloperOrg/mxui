namespace MicroSugar.Mxui.Rendering;

/// <summary>Logical size and actual backing-buffer size. Generation changes whenever the native surface is recreated.</summary>
public sealed class RenderSurfaceInfo
{
    public Size LogicalSize { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    /// <summary>Compatibility alias for ScaleX. Use both axes for backing-buffer calculations.</summary>
    public double Scale => ScaleX;
    public double ScaleX { get; }
    public double ScaleY { get; }
    public long Generation { get; }
    public RenderSurfaceInfo(Size logicalSize, int pixelWidth, int pixelHeight, double scale, long generation)
        : this(logicalSize, pixelWidth, pixelHeight, scale, scale, generation) { }

    public RenderSurfaceInfo(Size logicalSize, int pixelWidth, int pixelHeight, double scaleX, double scaleY, long generation)
    {
        if (double.IsNaN(logicalSize.Width) || double.IsInfinity(logicalSize.Width) || logicalSize.Width < 0 ||
            double.IsNaN(logicalSize.Height) || double.IsInfinity(logicalSize.Height) || logicalSize.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(logicalSize));
        if (pixelWidth < 0) throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        if (pixelHeight < 0) throw new ArgumentOutOfRangeException(nameof(pixelHeight));
        if (double.IsNaN(scaleX) || double.IsInfinity(scaleX) || scaleX <= 0) throw new ArgumentOutOfRangeException(nameof(scaleX));
        if (double.IsNaN(scaleY) || double.IsInfinity(scaleY) || scaleY <= 0) throw new ArgumentOutOfRangeException(nameof(scaleY));
        if (generation < 0) throw new ArgumentOutOfRangeException(nameof(generation));
        LogicalSize = logicalSize; PixelWidth = pixelWidth; PixelHeight = pixelHeight;
        ScaleX = scaleX; ScaleY = scaleY; Generation = generation;
    }
}
