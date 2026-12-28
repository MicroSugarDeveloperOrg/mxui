using Android.Graphics;
using Java.Nio;

namespace MicroSugar.Mxui.Android;

internal sealed class AndroidImageCodec : PlatformImageCodec
{
    internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
    {
        using var options = new BitmapFactory.Options
        {
            InJustDecodeBounds = true,
            InPremultiplied = false,
            InScaled = false,
            InPreferredConfig = Bitmap.Config.Argb8888
        };
        using var bounds = BitmapFactory.DecodeByteArray(encoded, 0, encoded.Length, options);
        int width = options.OutWidth, height = options.OutHeight;
        if (width <= 0 || height <= 0) return null;
        var target = request.Accept(width, height);
        int sample = 1;
        while (width / sample / 2 >= target.Width && height / sample / 2 >= target.Height)
            sample *= 2;
        options.InSampleSize = sample;
        options.InJustDecodeBounds = false;
        // A device may read the header of these formats without having their video decoder.
        var dependsOnDevice = options.OutMimeType is "image/heif" or "image/heic" or "image/avif";
        using var bitmap = BitmapFactory.DecodeByteArray(encoded, 0, encoded.Length, options);
        if (bitmap is null) return dependsOnDevice ? null : throw new InvalidDataException("Android could not decode the image.");
        int sourceWidth = width, sourceHeight = height;
        width = bitmap.Width;
        height = bitmap.Height;
        if (width < target.Width || height < target.Height || width > sourceWidth || height > sourceHeight)
            throw new InvalidDataException("Android returned inconsistent image dimensions.");

        // getPixels returns straight ARGB regardless of the bitmap's native storage format.
        var rgba = new byte[checked(width * height * 4)];
        var row = new int[width];
        int offset = 0;
        for (int y = 0; y < height; ++y)
        {
            bitmap.GetPixels(row, 0, width, 0, y, width, 1);
            foreach (int pixel in row)
            {
                rgba[offset++] = (byte)(pixel >> 16);
                rgba[offset++] = (byte)(pixel >> 8);
                rgba[offset++] = (byte)pixel;
                rgba[offset++] = (byte)(pixel >> 24);
            }
        }
        return new(rgba, width, height) { SourceWidth = sourceWidth, SourceHeight = sourceHeight };
    }

    internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality)
    {
        using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
        using var buffer = ByteBuffer.Wrap(rgba)!;
        bitmap.CopyPixelsFromBuffer(buffer);
        using var output = new MemoryStream();
        if (!bitmap.Compress(Bitmap.CompressFormat.Jpeg!, quality, output))
            throw new IOException("Android could not encode JPEG.");
        return output.ToArray();
    }

    internal override Stream Open(ImageSource source) => OpenSource(source);

    internal static Stream OpenSource(ImageSource source)
    {
        // The first segment of a packaged Link is the asset container itself.
        var name = source.Asset is { Length: > 0 } asset ? asset[(asset.IndexOf('/') + 1)..] : source.Path;
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Missing image path.", nameof(source));
        if (System.IO.Path.IsPathRooted(name)) return File.OpenRead(name);
        try { return global::Android.App.Application.Context.Assets!.Open(name); }
        catch (Java.IO.FileNotFoundException error) { throw new FileNotFoundException("The packaged image does not exist.", name, error); }
        catch (Java.IO.IOException error) { throw new IOException("Android could not open the packaged image.", error); }
    }
}
