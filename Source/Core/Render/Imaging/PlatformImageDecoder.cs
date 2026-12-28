namespace MicroSugar.Mxui.Rendering;

/// <summary>Source size and frame budget of one decode, checked before pixels are allocated.</summary>
internal delegate void ImageSizeCheck(int width, int height);

/// <summary>
/// Turns the platform's still image decoder into the decoder of drawing images: limits, icons, orientation, scaling and
/// the first picture of an animation behave the same on every platform.
/// </summary>
internal sealed class PlatformImageDecoder(PlatformImageCodec codec) : IDrawingImageDecoder, IDrawingImageEncoder
{
    internal const int MaximumEncodedBytes = 33554432;
    private const long MaximumSourcePixels = 16777216;
    internal PlatformImageCodec Codec { get; } = codec;

    internal static void CheckDefaultSize(int width, int height)
    {
        if ((long)width * height > MaximumSourcePixels) throw new InvalidDataException("The image exceeds the default size limit.");
    }

    public DrawingImage Decode(byte[] encoded, int maxPixelWidth = 0, int maxPixelHeight = 0)
    {
        CheckArguments(encoded, maxPixelWidth, maxPixelHeight);
        try { return Decode(encoded, maxPixelWidth, maxPixelHeight, CheckDefaultSize, default); }
        catch (InvalidDataException error) { throw Undecodable(error); }
    }

    internal async Task<DrawingImage> DecodeAsync(byte[] encoded, int maxPixelWidth, int maxPixelHeight, CancellationToken token)
    {
        CheckArguments(encoded, maxPixelWidth, maxPixelHeight);
        try { return await DecodeAsync(encoded, maxPixelWidth, maxPixelHeight, CheckDefaultSize, token).ConfigureAwait(false); }
        catch (InvalidDataException error) { throw Undecodable(error); }
    }

    private static ArgumentException Undecodable(InvalidDataException error) => new("Encoded data is not a supported, valid image.", "encoded", error);

    private static void CheckArguments(byte[] encoded, int width, int height)
    {
        if (encoded is null) throw new ArgumentNullException(nameof(encoded));
        if (width < 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height < 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (encoded.Length > MaximumEncodedBytes) throw new ArgumentException("The encoded image exceeds the default size limit.", nameof(encoded));
    }

    internal DrawingImage Decode(byte[] encoded, int maxWidth, int maxHeight, ImageSizeCheck check, CancellationToken token)
    {
        var (data, header, animation) = Open(encoded, check);
        if (animation is null) { var still = new Still(header, maxWidth, maxHeight, check); return still.Finish(Codec.Decode(data, still.Request), token); }
        var frame = animation.Frames[0]; check(frame.Width, frame.Height);
        return Compose(animation, frame, DecodeFrame(frame, header.Format), maxWidth, maxHeight, token);
    }

    internal async Task<DrawingImage> DecodeAsync(byte[] encoded, int maxWidth, int maxHeight, ImageSizeCheck check, CancellationToken token)
    {
        var (data, header, animation) = Open(encoded, check);
        if (animation is null)
        {
            var still = new Still(header, maxWidth, maxHeight, check);
            return still.Finish(await Codec.DecodeAsync(data, still.Request, token).ConfigureAwait(false), token);
        }
        var frame = animation.Frames[0]; check(frame.Width, frame.Height);
        return Compose(animation, frame, await DecodeFrameAsync(frame, header.Format, token).ConfigureAwait(false), maxWidth, maxHeight, token);
    }

    // The first frame of a GIF may cover only a part of its canvas, so it is composed like the frames of an animation.
    private static (byte[] Data, EncodedImageHeader Header, AnimatedImageFile? Animation) Open(byte[] encoded, ImageSizeCheck check)
    {
        var header = EncodedImageHeader.Read(encoded);
        if (header.Format == EncodedImageFormat.Icon)
        {
            encoded = IconFile.SelectLargest(encoded) ?? throw Damaged(EncodedImageFormat.Icon);
            var picture = EncodedImageHeader.Read(encoded); if (picture.Format == EncodedImageFormat.Png) header = picture;
        }
        if (header.Width != 0 && header.Height != 0) check(header.Width, header.Height);
        if (header.Format != EncodedImageFormat.Gif && !header.IsAnimated) return (encoded, header, null);
        return (encoded, header, AnimatedImageFile.Read(encoded, header) ?? throw Damaged(header.Format));
    }

    private static DrawingImage Compose(AnimatedImageFile file, AnimatedImageFrame frame, PlatformImagePixels pixels, int maxWidth, int maxHeight, CancellationToken token)
        => ImagePixelProjection.Project(new AnimatedImageCanvas(file.Width, file.Height).Draw(frame, pixels), file.Width, file.Height, 1,
            DrawingImage.BoundSize(file.Width, file.Height, maxWidth, maxHeight), token);

    internal PlatformImagePixels DecodeFrame(AnimatedImageFrame frame, EncodedImageFormat format)
        => Codec.Decode(frame.Encode(), FullSize) ?? throw Unsupported(format);

    internal async Task<PlatformImagePixels> DecodeFrameAsync(AnimatedImageFrame frame, EncodedImageFormat format, CancellationToken token)
        => await Codec.DecodeAsync(frame.Encode(), FullSize, token).ConfigureAwait(false) ?? throw Unsupported(format);

    private static readonly PlatformImageRequest FullSize = new(static (width, height) => (width, height));

    /// <summary>One still picture between the request for its size and the finished pixels.</summary>
    private sealed class Still
    {
        private readonly EncodedImageHeader _header;
        private readonly int _maxWidth, _maxHeight;
        internal PlatformImageRequest Request { get; }

        internal Still(EncodedImageHeader header, int maxWidth, int maxHeight, ImageSizeCheck check)
        {
            _header = header; _maxWidth = maxWidth; _maxHeight = maxHeight;
            Request = new((width, height) =>
            {
                if (width < 1 || height < 1) throw Damaged(header.Format);
                check(width, height);
                var swap = header.SwapsDimensions; var size = DrawingImage.BoundSize(swap ? height : width, swap ? width : height, maxWidth, maxHeight);
                return swap ? (size.Height, size.Width) : size;
            });
        }

        internal DrawingImage Finish(PlatformImagePixels? pixels, CancellationToken token)
        {
            if (pixels is null) throw _header.Format is EncodedImageFormat.Unknown or EncodedImageFormat.Png or EncodedImageFormat.Jpeg or EncodedImageFormat.Bmp
                ? Damaged(_header.Format) : Unsupported(_header.Format);
            if (pixels.Rgba.LongLength != (long)pixels.Width * pixels.Height * 4) throw new InvalidOperationException("The platform image codec returned rows of an unexpected size.");
            var orientation = pixels.IsOriented ? 1 : _header.Orientation; var swap = orientation >= 5;
            var size = DrawingImage.BoundSize(swap ? pixels.SourceHeight : pixels.SourceWidth, swap ? pixels.SourceWidth : pixels.SourceHeight, _maxWidth, _maxHeight);
            return ImagePixelProjection.Project(pixels.Rgba, pixels.Width, pixels.Height, orientation, size, token, owned: true);
        }
    }

    private static InvalidDataException Damaged(EncodedImageFormat format)
        => new(format == EncodedImageFormat.Unknown ? "Unknown or malformed image format." : $"The {Name(format)} image is damaged.");

    private static NotSupportedException Unsupported(EncodedImageFormat format)
        => new($"This system cannot decode {Name(format)} images. Install the system's codec for the format, or register UseSimdCodecsImaging() from the Mxui.Imaging.SimdCodecs package.");

    private static string Name(EncodedImageFormat format) => format switch
    {
        EncodedImageFormat.Heif => "HEIC", EncodedImageFormat.Icon => "icon", EncodedImageFormat.WebP => "WebP",
        _ => format.ToString().ToUpperInvariant()
    };

    public void Save(DrawingImage image, Stream destination, DrawingImageEncodeOptions options)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        if (destination is null) throw new ArgumentNullException(nameof(destination));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
        if (options.Format == DrawingImageEncoding.Png) { image.SavePng(destination); return; }
        if (options.Format != DrawingImageEncoding.Jpeg) throw new NotSupportedException("Only PNG and JPEG export are supported.");
        var rgba = image.CopyRgba32Pixels(); var matte = options.Background;
        for (var index = 0; index < rgba.Length; index += 4)
        {
            var alpha = rgba[index + 3]; if (alpha == 255) continue;
            rgba[index] = (byte)((rgba[index] * alpha + matte.R * (255 - alpha) + 127) / 255);
            rgba[index + 1] = (byte)((rgba[index + 1] * alpha + matte.G * (255 - alpha) + 127) / 255);
            rgba[index + 2] = (byte)((rgba[index + 2] * alpha + matte.B * (255 - alpha) + 127) / 255);
            rgba[index + 3] = 255;
        }
        var jpeg = Codec.EncodeJpeg(rgba, image.PixelWidth, image.PixelHeight, options.Quality);
        destination.Write(jpeg, 0, jpeg.Length);
    }
}

/// <summary>Applies an EXIF orientation and a smaller size to straight-alpha pixels.</summary>
internal static class ImagePixelProjection
{
    /// <remarks>With <c>owned</c> the caller gives the buffer up, and an unchanged image takes it without a copy.</remarks>
    internal static DrawingImage Project(byte[] rgba, int width, int height, int orientation, (int Width, int Height) size, CancellationToken token, bool owned = false)
    {
        token.ThrowIfCancellationRequested();
        var orientedWidth = orientation >= 5 ? height : width; var orientedHeight = orientation >= 5 ? width : height;
        if (orientation == 1 && size.Width == width && size.Height == height)
            return owned ? DrawingImage.FromOwnedRgba32(width, height, rgba) : DrawingImage.FromRgba32(width, height, rgba);
        var result = new byte[checked(size.Width * size.Height * 4)];
        var exact = size.Width == orientedWidth && size.Height == orientedHeight;
        for (var y = 0; y < size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            if (exact)
            {
                for (var x = 0; x < size.Width; x++) Buffer.BlockCopy(rgba, Offset(x, y), result, (y * size.Width + x) * 4, 4);
                continue;
            }
            // Bilinear resampling in premultiplied space keeps transparent pixels from colouring their neighbours.
            var sourceY = Clamp((y + .5) * orientedHeight / size.Height - .5, orientedHeight - 1);
            var top = (int)sourceY; var bottom = Math.Min(top + 1, orientedHeight - 1); var fractionY = sourceY - top;
            for (var x = 0; x < size.Width; x++)
            {
                var sourceX = Clamp((x + .5) * orientedWidth / size.Width - .5, orientedWidth - 1);
                var left = (int)sourceX; var right = Math.Min(left + 1, orientedWidth - 1); var fractionX = sourceX - left;
                double a = 0, r = 0, g = 0, b = 0;
                Add(left, top, (1 - fractionX) * (1 - fractionY)); Add(right, top, fractionX * (1 - fractionY));
                Add(left, bottom, (1 - fractionX) * fractionY); Add(right, bottom, fractionX * fractionY);
                var to = (y * size.Width + x) * 4;
                if (a > 0) { result[to] = Round(r / a); result[to + 1] = Round(g / a); result[to + 2] = Round(b / a); }
                result[to + 3] = Round(a);

                void Add(int column, int row, double weight)
                {
                    var from = Offset(column, row); var alpha = rgba[from + 3] * weight;
                    a += alpha; r += rgba[from] * alpha; g += rgba[from + 1] * alpha; b += rgba[from + 2] * alpha;
                }
            }
        }
        return DrawingImage.FromOwnedRgba32(size.Width, size.Height, result);

        int Offset(int x, int y)
        {
            var (column, row) = orientation switch
            {
                2 => (width - 1 - x, y), 3 => (width - 1 - x, height - 1 - y), 4 => (x, height - 1 - y),
                5 => (y, x), 6 => (y, height - 1 - x), 7 => (width - 1 - y, height - 1 - x), 8 => (width - 1 - y, x),
                _ => (x, y)
            };
            return (row * width + column) * 4;
        }
    }

    private static double Clamp(double value, int maximum) => Math.Max(0, Math.Min(value, maximum));
    private static byte Round(double value) => (byte)Math.Max(0, Math.Min(255, (int)(value + .5)));
}
