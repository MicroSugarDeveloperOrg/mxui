using MicroSugar.Mxui.Rendering;
using Sdcb.SimdCodecs.Abstractions;

namespace MicroSugar.Mxui.TestSupport;

/// <summary>Decodes a still picture in tests that run without a platform.</summary>
internal sealed class TestImageDecoder : IDrawingImageDecoder
{
    internal static TestImageDecoder Instance { get; } = new();
    public DrawingImage Decode(byte[] encoded, int maxPixelWidth = 0, int maxPixelHeight = 0)
    {
        if (!Sdcb.SimdCodecs.ImageCodecs.TryReadInfo(encoded, out var info)) throw new InvalidDataException("Unknown image.");
        var pixels = new byte[info.Width * info.Height * 4];
        return Sdcb.SimdCodecs.ImageCodecs.TryDecodeInto(encoded, pixels, 0, PixelFormat.Rgba32)
            ? DrawingImage.FromRgba32(info.Width, info.Height, pixels) : throw new InvalidDataException("Damaged image.");
    }
}
