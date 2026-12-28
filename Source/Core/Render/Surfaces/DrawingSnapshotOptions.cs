namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable logical size, independent physical scales and allocation budget for one capture.</summary>
public sealed class DrawingSnapshotOptions
{
    public RenderSurfaceInfo SurfaceInfo { get; }
    public long MaximumPixelBytes { get; }
    public DrawingSnapshotOptions(Size size, double scaleX = 1, double scaleY = 1,
        long maximumPixelBytes = 256L * 1024 * 1024)
    {
        if (!Positive(size.Width) || !Positive(size.Height)) throw new ArgumentOutOfRangeException(nameof(size));
        if (!Positive(scaleX)) throw new ArgumentOutOfRangeException(nameof(scaleX));
        if (!Positive(scaleY)) throw new ArgumentOutOfRangeException(nameof(scaleY));
        if (maximumPixelBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumPixelBytes));
        var width = Math.Ceiling(size.Width * scaleX); var height = Math.Ceiling(size.Height * scaleY);
        if (!Positive(width) || width > int.MaxValue || !Positive(height) || height > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(size));
        long bytes;
        try { bytes = checked((long)width * (long)height * 4); }
        catch (OverflowException) { throw new ArgumentOutOfRangeException(nameof(size)); }
        if (bytes > maximumPixelBytes || bytes > int.MaxValue) throw new ArgumentException("Snapshot pixel budget exceeded.", nameof(size));
        MaximumPixelBytes = maximumPixelBytes;
        SurfaceInfo = new(size, (int)width, (int)height, scaleX, scaleY, 0);
    }
    private static bool Positive(double value) => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value);
}
