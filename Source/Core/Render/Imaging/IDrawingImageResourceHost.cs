using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

/// <summary>A drawing scene that supplies inherited image decoding and a scene-local
/// cache. The host owns the cache; image views only borrow it while attached.</summary>
public interface IDrawingImageResourceHost : IDrawingScene
{
    /// <summary>Optional scene-wide loader used when an image view has no local loader.</summary>
    IDrawingImageSourceLoader? ImageSourceLoader { get; }

    /// <summary>Shared decoded pixels and in-flight loads for this scene.</summary>
    DrawingImageCache ImageCache { get; }

    /// <summary>Raised when the inherited loader changes. Subscribers should detach
    /// when they leave the scene.</summary>
    event EventHandler? ImageSourceLoaderChanged;
}
