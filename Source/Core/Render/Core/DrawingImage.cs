using System.Diagnostics.CodeAnalysis;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Immutable, CPU-owned RGBA32 image for immediate-mode drawing.
/// The instance owns a private copy of its pixels; callers cannot mutate a frame after it has
/// been submitted. Native backends may create short-lived, generation-local representations.
/// </summary>
/// <remarks>This object holds managed pixels only and does not require disposal.
/// Release references when finished. Dispose separately owned streams and drawing sessions
/// according to their own lifetimes.</remarks>
public sealed class DrawingImage
{
    private readonly byte[] _rgba32;
    // Internal hot-path access only: callers must never mutate this owned buffer.
    internal byte[] PixelsForReadOnlyUse => _rgba32;
    internal bool IsTransient { get; }

    private DrawingImage(int pixelWidth, int pixelHeight, byte[] rgba32, bool isTransient = false)
    {
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        _rgba32 = rgba32;
        IsTransient = isTransient;
    }

    /// <summary>Decoded image width in physical pixels.</summary>
    public int PixelWidth { get; }

    /// <summary>Decoded image height in physical pixels.</summary>
    public int PixelHeight { get; }

    /// <summary>Storage layout of the owned pixel snapshot.</summary>
    public DrawingPixelFormat PixelFormat => DrawingPixelFormat.Rgba32;

    /// <summary>The snapshot stores straight alpha; native adapters premultiply only when required.</summary>
    public DrawingAlphaMode AlphaMode => DrawingAlphaMode.Straight;

    /// <summary>
    /// Pixel channels are interpreted as sRGB. Encoded profiles are not exposed as a second
    /// rendering color space by this version of the contract.
    /// </summary>
    public DrawingColorSpace ColorSpace => DrawingColorSpace.Srgb;

    /// <summary>Creates an image from packed, row-major RGBA32 pixels and takes an independent copy.</summary>
    public static DrawingImage FromRgba32(int pixelWidth, int pixelHeight, byte[] rgba32)
    {
        if (pixelWidth <= 0) throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        if (pixelHeight <= 0) throw new ArgumentOutOfRangeException(nameof(pixelHeight));
        if (rgba32 is null) throw new ArgumentNullException(nameof(rgba32));
        return FromRgba32(pixelWidth, pixelHeight, (ReadOnlySpan<byte>)rgba32);
    }

    /// <summary>Creates an image from packed, row-major RGBA32 pixels and takes an independent copy. The source can be
    /// native memory or a rented buffer.</summary>
    public static DrawingImage FromRgba32(int pixelWidth, int pixelHeight, ReadOnlySpan<byte> rgba32)
    {
        if (pixelWidth <= 0) throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        if (pixelHeight <= 0) throw new ArgumentOutOfRangeException(nameof(pixelHeight));
        if (rgba32.Length != RequiredByteCount(pixelWidth, pixelHeight))
            throw new ArgumentException("RGBA32 data length does not match the supplied dimensions.", nameof(rgba32));
        return new DrawingImage(pixelWidth, pixelHeight, rgba32.ToArray());
    }

    /// <summary>Transfer an exact-sized, privately allocated buffer to an immutable image.
    /// Internal callers must never use the buffer again after this call.</summary>
    internal static DrawingImage FromOwnedRgba32(int pixelWidth, int pixelHeight, byte[] rgba32, bool isTransient = false)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0 || rgba32 is null ||
            rgba32.Length != RequiredByteCount(pixelWidth, pixelHeight))
            throw new ArgumentException("RGBA32 data length does not match the supplied dimensions.", nameof(rgba32));
        return new DrawingImage(pixelWidth, pixelHeight, rgba32, isTransient);
    }

    /// <summary>Decode through the registered application codec. Outside an application, pass an explicit decoder.</summary>
    public static DrawingImage Decode(byte[] encoded) => Decode(encoded,0,0);
    public static DrawingImage Decode(byte[] encoded,int maxPixelWidth,int maxPixelHeight)
    {
        CheckDecodeArguments(encoded,maxPixelWidth,maxPixelHeight);
        return Decode(encoded,DrawingImageCodecs.GetDecoder(),maxPixelWidth,maxPixelHeight);
    }
    public static DrawingImage Decode(byte[] encoded,IDrawingImageDecoder decoder,int maxPixelWidth=0,int maxPixelHeight=0)
    {
        CheckDecodeArguments(encoded,maxPixelWidth,maxPixelHeight);
        if(decoder is null)throw new ArgumentNullException(nameof(decoder));
        return decoder.Decode(encoded,maxPixelWidth,maxPixelHeight);
    }

    /// <summary>Decode through the registered application codec without an exception for a missing codec or undecodable data.
    /// Invalid arguments still throw.</summary>
    public static bool TryDecode(byte[] encoded,[NotNullWhen(true)] out DrawingImage? image)=>TryDecode(encoded,0,0,out image);
    /// <inheritdoc cref="TryDecode(byte[],out DrawingImage?)"/>
    public static bool TryDecode(byte[] encoded,int maxPixelWidth,int maxPixelHeight,[NotNullWhen(true)] out DrawingImage? image)
    {
        CheckDecodeArguments(encoded,maxPixelWidth,maxPixelHeight);
        image=null;
        return DrawingImageCodecs.TryGetDecoder(out var decoder)&&TryDecode(encoded,decoder,maxPixelWidth,maxPixelHeight,out image);
    }
    /// <summary>Decode with an explicit codec; false when it reports that it cannot decode the data. Invalid arguments and
    /// other failures inside the codec still throw.</summary>
    public static bool TryDecode(byte[] encoded,IDrawingImageDecoder decoder,int maxPixelWidth,int maxPixelHeight,[NotNullWhen(true)] out DrawingImage? image)
    {
        CheckDecodeArguments(encoded,maxPixelWidth,maxPixelHeight);
        if(decoder is null)throw new ArgumentNullException(nameof(decoder));
        // The arguments are valid, so an ArgumentException from the codec describes the data.
        try{image=decoder.Decode(encoded,maxPixelWidth,maxPixelHeight);return true;}
        catch(Exception error)when(error is ArgumentException or InvalidDataException or NotSupportedException){image=null;return false;}
    }
    private static void CheckDecodeArguments(byte[] encoded,int maxPixelWidth,int maxPixelHeight)
    {
        if(encoded is null)throw new ArgumentNullException(nameof(encoded));
        if(maxPixelWidth<0||maxPixelHeight<0)throw new ArgumentOutOfRangeException(nameof(maxPixelWidth));
    }

    /// <summary>Aspect-preserving output dimensions for a pair of optional upper bounds.</summary>
    public static (int Width, int Height) BoundSize(int width, int height, int maxWidth, int maxHeight)
    {
        if (width <= 0 || height <= 0 || maxWidth < 0 || maxHeight < 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        var scale = Math.Min(1d, Math.Min(maxWidth == 0 ? 1d : (double)maxWidth / width,
            maxHeight == 0 ? 1d : (double)maxHeight / height));
        return (Math.Max(1, (int)Math.Floor(width * scale)),
            Math.Max(1, (int)Math.Floor(height * scale)));
    }

    /// <summary>Returns an independent RGBA32 copy in row-major order.</summary>
    public byte[] CopyRgba32Pixels()
    {
        var copy = new byte[_rgba32.Length];
        Buffer.BlockCopy(_rgba32, 0, copy, 0, copy.Length);
        return copy;
    }

    /// <summary>Copies the RGBA32 pixels in row-major order, for example into native memory. Allocates nothing.</summary>
    /// <param name="destination">At least width × height × 4 bytes.</param>
    public void CopyRgba32Pixels(Span<byte> destination)
    {
        if (destination.Length < _rgba32.Length) throw new ArgumentException("The destination is too small for the RGBA32 pixels.", nameof(destination));
        _rgba32.AsSpan().CopyTo(destination);
    }

    /// <summary>Validates a source rectangle expressed in physical image pixels.</summary>
    public void ValidateSourceRectangle(Rect source)
    {
        if (source.Width < 0 || source.Height < 0 ||
            !IsFinite(source.X) || !IsFinite(source.Y) || !IsFinite(source.Width) || !IsFinite(source.Height) ||
            !IsFinite(source.Right) || !IsFinite(source.Bottom) ||
            source.X < 0 || source.Y < 0 || source.Right > PixelWidth || source.Bottom > PixelHeight)
            throw new ArgumentOutOfRangeException(nameof(source));
    }

    private static int RequiredByteCount(int pixelWidth, int pixelHeight)
    {
        try { return checked(pixelWidth * pixelHeight * 4); }
        catch (OverflowException) { throw new ArgumentOutOfRangeException(nameof(pixelWidth)); }
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
