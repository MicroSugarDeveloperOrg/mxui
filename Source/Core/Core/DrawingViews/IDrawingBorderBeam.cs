using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless border decoration. Templates own painting and animation, never content input.</summary>
public interface IDrawingBorderBeam : IDrawingContentControl
{
    bool IsBeamVisible { get; set; }
    int Count { get; set; }
    TimeSpan Duration { get; set; }
    double BeamSize { get; set; }
    double LineWidth { get; set; }
    /// <summary>Null follows the decorated content's border width; zero keeps the effect inside its box.</summary>
    double? Outset { get; set; }
    /// <summary>Solid color or linear gradient palette, with offsets from head (0) to tail (1).</summary>
    Brush? BeamBrush { get; set; }
}
