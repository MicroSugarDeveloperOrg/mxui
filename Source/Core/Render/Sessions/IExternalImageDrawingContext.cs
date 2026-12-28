namespace MicroSugar.Mxui.Rendering;

/// <summary>Borrowed immutable platform image, such as a browser VideoFrame. The frame owner must outlive drawing.
/// This does not imply CPU pixel access or permission to capture protected media.</summary>
public interface IExternalDrawingImage
{
    int PixelWidth { get; }
    int PixelHeight { get; }
    TFeature? GetFeature<TFeature>() where TFeature : class;
}
/// <summary>Optional direct image-source import. GPU implementations upload/import the source without CPU readback;
/// ordinary software drawing contexts may draw the same source through their own software presentation API.</summary>
public interface IExternalImageDrawingContext
{
    bool DrawExternalImage(IExternalDrawingImage image, Rect source, Rect destination);
}
/// <summary>Optional typed native-surface source. Each backend supplies an allocator for its own device;
/// the source fills and retains the immutable surface until its frame lease ends. No cross-device identity is inferred.</summary>
public interface IExternalImageSurfaceSource<TSurface> where TSurface : class
{
    TSurface GetSurface(object deviceIdentity, Func<TSurface> allocate);
}
