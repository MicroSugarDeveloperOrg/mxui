namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional layout state of drawing content: lets a host tell a layout change from a plain repaint.</summary>
public interface IDrawingContentLayout
{
    bool IsMeasureValid { get; }
}

internal interface IDrawingDeferredContentLayout
{
    bool HasDeferredMeasure { get; }
}
