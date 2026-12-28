using MicroSugar.Mxui.SampleCssColors;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class CssColorPageViewModel : PageViewModelBase
{
    public CssColorPageViewModel() : base("CSS Color / Gradient", "CSS 颜色、渐变、颜色混合与动态 currentColor；改变宽度观察实际几何") { }
    public CssColorSampleModel Colors { get; } = new();
    public Brush ImageInk { get; } = new DrawingImageBrush(DrawingImage.FromRgba32(4,1,
        new byte[]{22,119,255,255,114,46,209,255,235,47,150,255,250,173,20,255}),ImageStretch.Fill);
    private double _previewWidth = 420;
    public double PreviewWidth { get => _previewWidth; set => SetProperty(ref _previewWidth, value); }
    private double _lengthFontSize = 14;
    public double LengthFontSize { get => _lengthFontSize; set => SetProperty(ref _lengthFontSize, value); }
}
