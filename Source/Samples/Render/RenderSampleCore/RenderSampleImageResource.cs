using System.IO.Compression;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>The sample image and its AOT-safe decoder belong to the shared sample, not a host.</summary>
internal static class RenderSampleImageResource
{
    private const string AssetName = "render-sample/image-demo";
    private const string ResourceName = "MicroSugar.Mxui.RenderSample.Assets.ImageDemoRgba";
    private const int Width = 240;
    private const int Height = 240;

    internal static ImageSource Source { get; } = ImageSource.FromAsset(AssetName);
    internal static IDrawingImageSourceLoader Loader { get; } = new SampleImageLoader();

    private sealed class SampleImageLoader : IDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            if (source.Asset != AssetName)
                throw new NotSupportedException("This loader only serves the shared RenderSample image.");

            using var resource = typeof(RenderSampleImageResource).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new FileNotFoundException("The RenderSample image resource is missing.", ResourceName);
            using var compressed = new ZLibStream(resource, CompressionMode.Decompress);
            var pixels = new byte[checked(Width * Height * 4)];
            compressed.ReadExactly(pixels);
            if (compressed.ReadByte() != -1)
                throw new InvalidDataException("The RenderSample image has unexpected trailing pixels.");
            return DrawingImage.FromRgba32(Width, Height, pixels);
        }
    }
}
