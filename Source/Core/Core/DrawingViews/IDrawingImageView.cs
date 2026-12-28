using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A handler-free image control using the shared native/drawing image-source contract.</summary>
public interface IDrawingImageView : IDrawingControl
{
    ImageSource? Source { get; set; }
    ImageStretch Stretch { get; set; }
    ImageSampling Sampling { get; set; }
    /// <summary>Text announced for an informative image; empty images are absent from the accessibility tree.</summary>
    string? AlternativeText { get; set; }
    /// <summary>Hide this image from accessibility even when alternative text is present.</summary>
    bool IsDecorative { get; set; }
}
