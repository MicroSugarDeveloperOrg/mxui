namespace MicroSugar.Mxui.Rendering;

/// <summary>Decodes a shared image source into an immutable drawing resource.
/// A host may replace the default reader when assets or paths require platform-specific resolution.</summary>
public interface IDrawingImageSourceLoader
{
    DrawingImage Load(ImageSource source);
}

/// <summary>Optional cancellable reader for images that should not block layout.
/// Implementations must not mutate the returned image after completion. The caller retains
/// ownership of the source stream and the loader; cancellation may race with completion.</summary>
public interface IAsyncDrawingImageSourceLoader : IDrawingImageSourceLoader
{
    Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken cancellationToken);
}

/// <summary>Optional bounded-output decode. A zero bound means unconstrained.
/// The result must preserve aspect ratio and must not exceed either positive bound.</summary>
public interface ISizedDrawingImageSourceLoader : IAsyncDrawingImageSourceLoader
{
    DrawingImage Load(ImageSource source, int maxPixelWidth, int maxPixelHeight);
    Task<DrawingImage> LoadAsync(ImageSource source, int maxPixelWidth, int maxPixelHeight,
        CancellationToken cancellationToken);
}

/// <summary>Async-only readers make inherited image controls select the async path automatically.</summary>
public interface IAsyncOnlyDrawingImageSourceLoader : IAsyncDrawingImageSourceLoader { }
