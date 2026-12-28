using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Text painting part, distinct from an editor implementing IDrawingTextEditorPart.</summary>
public interface IDrawingTextBoxPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingTextBoxPresentationContext context);
}

public interface IDrawingTextBoxPresentationContext
{
    bool IsActive { get; }
    /// <summary>Paint in owner-local DIP coordinates. The context compensates for the part's placement.
    /// The owner prepares layout, hit testing, IME/caret/semantic state and interaction handles.</summary>
    void Present(IDrawingElement part, IDrawingContext drawing, Action<IDrawingTextBoxPresentationFrame> paint);
}

/// <summary>Optional native editor presentation for a backend. Returning true replaces only
/// the standard text part's ink; the owner retains editing, bindings, template and geometry.
/// False must leave the frame untouched, so custom presentation can paint normally.</summary>
public interface IDrawingNativeTextPresentationContext : IDrawingContext
{
    bool TryPresentText(IDrawingElement part, IDrawingTextBoxPresentationFrame frame);
}

/// <summary>Optional presentation-context capability. Returns conservative own ink in the
/// supplied part's local coordinates; null preserves full repaint for unknown painters.</summary>
public interface IDrawingPresentationInkBounds
{
    Rect? GetLocalInkBounds(IDrawingElement part);
}

/// <summary>Borrowed, UI-thread, callback-scoped measured frame. Never retain it or its drawing context.
/// No native text layout handle is transferred. Geometry is in owner-local coordinates.</summary>
public interface IDrawingTextBoxPresentationFrame
{
    string Text { get; }
    Rect Clip { get; }
    Point Origin { get; }
    IReadOnlyList<Rect> SelectionBounds { get; }
    IReadOnlyList<Rect> CompositionBounds { get; }
    Rect? CaretBounds { get; }
    Brush? SelectionBrush { get; }
    Brush? Foreground { get; }
    Brush? CaretBrush { get; }
    void DrawText();
    void DrawPlaceholder();
    Rect GetCaretBounds(int textPosition);
    IReadOnlyList<Rect> GetRangeBounds(int start, int length);
    int HitTest(Point position);
}
