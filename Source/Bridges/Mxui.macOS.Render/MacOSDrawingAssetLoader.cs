using Foundation;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Reads linked drawing assets from Contents/Resources, not MonoBundle.</summary>
public static class MacOSDrawingAssetLoader
{
    public static IAsyncDrawingImageSourceLoader Create(IDrawingImageSourceLoader decoder)
        => new AssetDrawingImageSourceLoader(decoder, name =>
            File.OpenRead(Path.Combine(NSBundle.MainBundle.ResourcePath
                ?? throw new DirectoryNotFoundException("The main bundle has no resource path."), name)));
}
