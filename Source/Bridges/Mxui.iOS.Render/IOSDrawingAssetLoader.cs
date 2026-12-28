using Foundation;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.iOS.Rendering;

/// <summary>Reads linked drawing assets from the main application bundle.</summary>
public static class IOSDrawingAssetLoader
{
    public static IAsyncDrawingImageSourceLoader Create(IDrawingImageSourceLoader decoder)
        => new AssetDrawingImageSourceLoader(decoder, name =>
            File.OpenRead(Path.Combine(NSBundle.MainBundle.ResourcePath
                ?? throw new DirectoryNotFoundException("The main bundle has no resource path."), name)));
}
