using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Stateless, shareable handle appearance. The caller owns clipping and input;
/// never retain the drawing context or callback-scoped frame. Presenter lifetime belongs to its creator.</summary>
public interface IDrawingTextSelectionHandlePresenter
{
    void Draw(IDrawingContext context, IDrawingTextSelectionHandleFrame frame);
}

/// <summary>Owner-local DIP geometry; expires when Draw returns or its source changes.</summary>
public interface IDrawingTextSelectionHandleFrame
{
    bool IsActive { get; }
    bool IsStartHandle { get; }
    Rect Bounds { get; }
    Point CaretAnchor { get; }
    Brush Brush { get; }
}
