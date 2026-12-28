using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard XAML CroppedBitmap: the image view shows only SourceRect (image pixels) of its decoded source; the crop is
// what gets measured and stretched. The page converter folds <Image.Source><CroppedBitmap …/></Image.Source> into it.
public partial class DrawingImageView
{
    public static readonly BindableProperty<DrawingImageView, Rect?> SourceRectProperty =
        BindableProperty<DrawingImageView, Rect?>.Create(nameof(SourceRect), null,
            validateValue: static (_, rect) => rect is not { } r || r.Width >= 0 && r.Height >= 0 && !double.IsInfinity(r.Width) && !double.IsInfinity(r.Height),
            options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>The part of the source image to show, in image pixels; null shows the whole image.</summary>
    public Rect? SourceRect { get => GetValue(SourceRectProperty); set => SetValue(SourceRectProperty, value); }

    /// <summary>The crop clamped to the decoded image; null when there is no crop or it leaves no pixels.</summary>
    private Rect? CropRect(DrawingImage image)
    {
        if (SourceRect is not { } rect) return null;
        var left = Math.Max(0, rect.X); var top = Math.Max(0, rect.Y);
        var right = Math.Min(image.PixelWidth, rect.X + rect.Width); var bottom = Math.Min(image.PixelHeight, rect.Y + rect.Height);
        return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : null;
    }
}
