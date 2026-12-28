using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Css;

namespace MicroSugar.Mxui.Wasm;

internal sealed partial class BrowserImageCodec : PlatformImageCodec
{
    private static readonly HttpClient Client = new();
    internal override bool IsAsynchronousOnly => true;
    internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
        => throw new NotSupportedException("Browser images must be decoded asynchronously.");
    internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality)
        => throw new NotSupportedException("Browser JPEG encoding is asynchronous.");
    internal override Stream Open(ImageSource source)
        => throw new NotSupportedException("Browser resources must be opened asynchronously.");

    internal override Task<Stream> OpenAsync(ImageSource source, CancellationToken cancellationToken)
        => Client.GetStreamAsync(Resolve(CssImageText.ToWasmImageUrl(source)
            ?? throw new ArgumentException("Missing image URL.", nameof(source))), cancellationToken);

    internal override async Task<PlatformImagePixels?> DecodeAsync(byte[] encoded, PlatformImageRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var image = await OpenImage(encoded);
        cancellationToken.ThrowIfCancellationRequested();
        if (image is null) return null;
        int width = image.GetPropertyAsInt32("naturalWidth"), height = image.GetPropertyAsInt32("naturalHeight");
        request.Accept(width, height);

        using var bitmap = await DecodeBitmap(image) ?? throw new InvalidDataException("The browser could not decode the image.");
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (width != bitmap.GetPropertyAsInt32("width") || height != bitmap.GetPropertyAsInt32("height"))
                throw new InvalidDataException("The browser returned inconsistent image dimensions.");
            var pixels = new byte[checked(width * height * 4)];
            ReadBitmap(bitmap, pixels);
            return new(pixels, width, height) { IsOriented = true };
        }
        finally { CloseBitmap(bitmap); }
    }

    [JSImport("resolveImageUrl", "mxui")]
    private static partial string Resolve(string url);
    [JSImport("openEncodedImage", "mxui")]
    internal static partial Task<JSObject?> OpenImage(byte[] encoded);
    [JSImport("decodeImageBitmap", "mxui")]
    private static partial Task<JSObject?> DecodeBitmap(JSObject image);
    [JSImport("readImageBitmap", "mxui")]
    private static partial void ReadBitmap(JSObject bitmap, [JSMarshalAs<JSType.MemoryView>] Span<byte> destination);
    [JSImport("closeImageBitmap", "mxui")]
    private static partial void CloseBitmap(JSObject bitmap);
}
