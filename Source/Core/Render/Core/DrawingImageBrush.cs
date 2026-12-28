using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Immutable image fill description for immediate-mode drawing. Unlike the UI background
/// <see cref="ImageBrush"/>, this type owns no path, stream or decoding work: it refers to an
/// already decoded, immutable <see cref="DrawingImage"/> resource.
/// </summary>
public sealed class DrawingImageBrush : Brush, IEquatable<DrawingImageBrush>
{
    /// <summary>Creates a brush that samples the complete image.</summary>
    public DrawingImageBrush(
        DrawingImage image,
        ImageStretch stretch = ImageStretch.UniformToFill,
        DrawingImageTileMode tileModeX = DrawingImageTileMode.None,
        DrawingImageTileMode tileModeY = DrawingImageTileMode.None)
        : this(image, FullSource(image), stretch, tileModeX, tileModeY, ImageSampling.Linear)
    {
    }

    /// <summary>Creates a brush that samples the complete image using the requested mode.</summary>
    public DrawingImageBrush(
        DrawingImage image,
        ImageStretch stretch,
        DrawingImageTileMode tileModeX,
        DrawingImageTileMode tileModeY,
        ImageSampling sampling)
        : this(image, FullSource(image), stretch, tileModeX, tileModeY, sampling)
    {
    }

    /// <summary>Creates a brush that samples a physical-pixel subregion of the image.</summary>
    public DrawingImageBrush(
        DrawingImage image,
        Rect source,
        ImageStretch stretch = ImageStretch.UniformToFill,
        DrawingImageTileMode tileModeX = DrawingImageTileMode.None,
        DrawingImageTileMode tileModeY = DrawingImageTileMode.None)
        : this(image, source, stretch, tileModeX, tileModeY, ImageSampling.Linear)
    {
    }

    /// <summary>Creates a brush that samples a physical-pixel subregion using the requested mode.</summary>
    public DrawingImageBrush(
        DrawingImage image,
        Rect source,
        ImageStretch stretch,
        DrawingImageTileMode tileModeX,
        DrawingImageTileMode tileModeY,
        ImageSampling sampling)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        image.ValidateSourceRectangle(source);
        if (source.IsEmpty) throw new ArgumentOutOfRangeException(nameof(source));
        ValidateStretch(stretch);
        ValidateTileMode(tileModeX, nameof(tileModeX));
        ValidateTileMode(tileModeY, nameof(tileModeY));
        ValidateSampling(sampling);

        Image = image;
        Source = source;
        Stretch = stretch;
        TileModeX = tileModeX;
        TileModeY = tileModeY;
        Sampling = sampling;
    }

    /// <summary>The decoded immutable image resource. Equality uses resource identity.</summary>
    public DrawingImage Image { get; }

    /// <summary>Sampled source region in physical image pixels.</summary>
    public Rect Source { get; }

    /// <summary>How the sampled region is sized and centered inside the local brush bounds.</summary>
    public ImageStretch Stretch { get; }

    /// <summary>Horizontal extension from the centered base tile.</summary>
    public DrawingImageTileMode TileModeX { get; }

    /// <summary>Vertical extension from the centered base tile.</summary>
    public DrawingImageTileMode TileModeY { get; }

    /// <summary>Pixel sampling used by every projected tile.</summary>
    public ImageSampling Sampling { get; }

    /// <summary>Stable representative pixel used only when a drawing backend cannot render this image brush.</summary>
    public Color FallbackColor
    {
        get
        {
            var x = Math.Min(Image.PixelWidth - 1, (int)(Source.X + Source.Width / 2));
            var y = Math.Min(Image.PixelHeight - 1, (int)(Source.Y + Source.Height / 2));
            var offset = (y * Image.PixelWidth + x) * 4;
            var pixels = Image.PixelsForReadOnlyUse;
            return Color.FromArgb(pixels[offset + 3], pixels[offset], pixels[offset + 1], pixels[offset + 2]);
        }
    }

    // Typed equality includes the base members (Opacity / Transform / TransformOrigin) through Brush.Equals.
    public bool Equals(DrawingImageBrush? other) => Equals((Brush?)other);

    private bool SameImage(DrawingImageBrush other)
        => ReferenceEquals(Image, other.Image)
           && Source == other.Source
           && Stretch == other.Stretch
           && TileModeX == other.TileModeX
           && TileModeY == other.TileModeY
           && Sampling == other.Sampling;

    protected override bool EqualsCore(Brush other) => other is DrawingImageBrush image && SameImage(image);

    protected override int GetHashCodeCore()
    {
        unchecked
        {
            var hash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Image);
            hash = (hash * 397) ^ Source.GetHashCode();
            hash = (hash * 397) ^ (int)Stretch;
            hash = (hash * 397) ^ (int)TileModeX;
            hash = (hash * 397) ^ (int)TileModeY;
            return (hash * 397) ^ (int)Sampling;
        }
    }

    private static Rect FullSource(DrawingImage image)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        return new Rect(0, 0, image.PixelWidth, image.PixelHeight);
    }

    private static void ValidateStretch(ImageStretch stretch)
    {
        switch (stretch)
        {
            case ImageStretch.None:
            case ImageStretch.Fill:
            case ImageStretch.Uniform:
            case ImageStretch.UniformToFill:
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(stretch));
        }
    }

    private static void ValidateTileMode(DrawingImageTileMode mode, string parameterName)
    {
        switch (mode)
        {
            case DrawingImageTileMode.None:
            case DrawingImageTileMode.Repeat:
            case DrawingImageTileMode.Mirror:
                return;
            default:
                throw new ArgumentOutOfRangeException(parameterName);
        }
    }

    private static void ValidateSampling(ImageSampling sampling)
    {
        if (sampling is not (ImageSampling.Linear or ImageSampling.Nearest or ImageSampling.HighQuality))
            throw new ArgumentOutOfRangeException(nameof(sampling));
    }
}
