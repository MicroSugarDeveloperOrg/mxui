using System.IO;
using MicroSugar.Mxui.Media;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Rendering;

public enum DrawingImageEncoding { Png, Jpeg }

/// <summary>Encoder options. JPEG composites straight-alpha pixels onto Background before encoding.</summary>
public sealed class DrawingImageEncodeOptions
{
    public DrawingImageEncoding Format { get; }
    public int Quality { get; }
    public Color Background { get; }
    public DrawingImageEncodeOptions(DrawingImageEncoding format = DrawingImageEncoding.Png,
        int quality = 90, Color? background = null)
    {
        if (format is not DrawingImageEncoding.Png and not DrawingImageEncoding.Jpeg) throw new ArgumentOutOfRangeException(nameof(format));
        if (quality < 1 || quality > 100) throw new ArgumentOutOfRangeException(nameof(quality));
        var matte = background ?? Colors.White;
        if (matte.A != 255) throw new ArgumentException("An opaque JPEG background is required.", nameof(background));
        Format = format; Quality = quality; Background = matte;
    }
}

public static class DrawingImageEncoder
{
    /// <summary>Encode an independent byte array. The source image remains unchanged.</summary>
    public static byte[] Encode(this DrawingImage image, DrawingImageEncodeOptions? options = null)=>Encode(image,options,null);
    public static byte[] Encode(this DrawingImage image, DrawingImageEncodeOptions? options, IDrawingImageEncoder? encoder)
    {
        using var output = new MemoryStream();
        image.Save(output, options, encoder);
        return output.ToArray();
    }

    /// <summary>Write at the stream's current position. Does not flush, close or own the destination.</summary>
    public static void Save(this DrawingImage image, Stream destination, DrawingImageEncodeOptions? options = null)=>Save(image,destination,options,null);
    public static void Save(this DrawingImage image, Stream destination, DrawingImageEncodeOptions? options, IDrawingImageEncoder? encoder)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        if (destination is null) throw new ArgumentNullException(nameof(destination));
        if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
        options ??= new DrawingImageEncodeOptions();
        if (options.Format == DrawingImageEncoding.Png) { image.SavePng(destination); return; }
        (encoder ?? DrawingImageCodecs.GetEncoder()).Save(image, destination, options);
    }
}
