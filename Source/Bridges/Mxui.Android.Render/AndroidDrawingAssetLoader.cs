using System.IO;
using MicroSugar.Mxui.Rendering;
using AContext = global::Android.Content.Context;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>Reads drawing assets from the APK using the same Link-name convention as native images.</summary>
public static class AndroidDrawingAssetLoader
{
    public static IAsyncDrawingImageSourceLoader Create(AContext context, IDrawingImageSourceLoader decoder)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        return new AssetDrawingImageSourceLoader(decoder, name =>
        {
            // AssetManager is already rooted at the APK's assets/ directory.
            var slash = name.IndexOf('/');
            var relative = slash >= 0 ? name.Substring(slash + 1) : name;
            if (relative.Length == 0) throw new FileNotFoundException("Invalid APK asset name.", name);
            return context.Assets?.Open(relative) ?? throw new FileNotFoundException("APK asset not found.", name);
        });
    }
}
