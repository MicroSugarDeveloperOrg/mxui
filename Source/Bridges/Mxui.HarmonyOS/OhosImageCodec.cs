namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Drawn images use the decoder of the system, like the native image control.</summary>
internal sealed class OhosImageCodec : PlatformImageCodec
{
    internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
    {
        using var picture = OhosPixelMap.Decode(encoded, request);
        return picture is null ? null
            : new(picture.ReadRgba(), picture.Width, picture.Height) { SourceWidth = picture.SourceWidth, SourceHeight = picture.SourceHeight };
    }

    internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality) => OhosPixelMap.EncodeJpeg(rgba, width, height, quality);

    internal override Stream Open(ImageSource source) => OhosImageData.Open(source);
}
