using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using ImageIO;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

internal sealed class AppleImageCodec : PlatformImageCodec
{
    internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
    {
        using var pool = new NSAutoreleasePool();
        using var data = NSData.FromArray(encoded);
        using var source = CGImageSource.FromData(data);
        if (source is null || source.TypeIdentifier is null) return null;
        if (source.ImageCount == 0) throw Damaged();
        var properties = source.GetProperties(0, null);
        if (properties?.PixelWidth is not int width || properties.PixelHeight is not int height ||
            width <= 0 || height <= 0) throw Damaged();
        request.Accept(width, height);

        // CreateImage returns stored rows. The common decoder applies EXIF and scaling once.
        using var image = source.CreateImage(0, new CGImageOptions());
        if (image is null || image.Width != width || image.Height != height ||
            source.GetStatus(0) != CGImageSourceStatus.Complete) throw Damaged();

        using var space = CGColorSpace.CreateSrgb() ?? throw new InvalidOperationException("Cannot create sRGB.");
        var row = checked(width * 4);
        var pixels = new byte[checked(row * height)];
        // Avoid a lossy premultiplication round trip when ImageIO exposes straight sRGB samples.
        using var color = image.ColorSpace;
        if (image.BitsPerComponent == 8 && image.BitsPerPixel == 32 &&
            image.AlphaInfo == CGImageAlphaInfo.Last && color?.Name == space.Name &&
            (image.BitmapInfo & CGBitmapFlags.ByteOrderMask) != CGBitmapFlags.ByteOrder32Little)
        {
            using var provider = image.DataProvider;
            using var bytes = provider.CopyData();
            if (bytes is null || image.BytesPerRow < row || bytes.Length < (nuint)(image.BytesPerRow * height))
                throw Damaged();
            for (int y = 0; y < height; ++y)
                Marshal.Copy(bytes.Bytes + y * image.BytesPerRow, pixels, y * row, row);
        }
        else
        {
            using var context = new CGBitmapContext(IntPtr.Zero, width, height, 8, row, space, CGImageAlphaInfo.PremultipliedLast);
            context.DrawImage(new CGRect(0, 0, width, height), image);
            Marshal.Copy(context.Data, pixels, 0, pixels.Length);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                if (alpha == 0 || alpha == 255) continue;
                for (int c = i; c < i + 3; c++)
                    pixels[c] = (byte)Math.Min(255, (pixels[c] * 255 + alpha / 2) / alpha);
            }
        }
        return new PlatformImagePixels(pixels, width, height);

        static InvalidDataException Damaged() => new("ImageIO could not read the complete image.");
    }

    internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality)
    {
        using var pool = new NSAutoreleasePool();
        using var space = CGColorSpace.CreateSrgb() ?? throw new InvalidOperationException("Cannot create sRGB.");
        using var provider = new CGDataProvider(rgba);
        using var image = new CGImage(width, height, 8, 32, checked(width * 4), space,
            CGImageAlphaInfo.NoneSkipLast, provider, null, false, CGColorRenderingIntent.Default);
        using var data = new NSMutableData();
        using var writer = CGImageDestination.Create(data, "public.jpeg", 1)
            ?? throw new NotSupportedException("ImageIO has no JPEG encoder.");
        writer.AddImage(image, new CGImageDestinationOptions { LossyCompressionQuality = quality / 100f });
        if (!writer.Close()) throw new IOException("ImageIO could not write the JPEG.");
        return data.ToArray();
    }

    internal override Stream Open(ImageSource source)
    {
        var path = source.Path ?? source.Asset ?? throw new ArgumentException("Missing image path.", nameof(source));
        if (Path.IsPathRooted(path)) return File.OpenRead(path);
        var file = Path.Combine(NSBundle.MainBundle.ResourcePath ?? AppContext.BaseDirectory, path);
        if (File.Exists(file)) return File.OpenRead(file);
        // Asset catalogs and named images need not have a separate file in the bundle.
#if IOS
        using var data = UIKit.UIImage.FromBundle(path)?.AsPNG();
#else
        using var data = AppKit.NSImage.ImageNamed(path)?.AsTiff();
#endif
        return data is null ? throw new FileNotFoundException("Image resource not found.", path)
            : new MemoryStream(data.ToArray(), writable: false);
    }

    internal override Task<Stream> OpenAsync(ImageSource source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Open(source));
    }
}
