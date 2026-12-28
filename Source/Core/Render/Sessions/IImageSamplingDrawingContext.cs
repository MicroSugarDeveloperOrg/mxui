using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional explicit image-sampling capability. Undefined values throw
/// <see cref="ArgumentOutOfRangeException"/>; a backend that cannot guarantee a defined mode throws
/// <see cref="NotSupportedException"/>.
/// </summary>
public interface IImageSamplingDrawingContext : IImageDrawingContext
{
    void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling);
}
