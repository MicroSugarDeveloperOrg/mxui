using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional UI-thread cursor selection for drawing content. Null delegates to the
/// hosting view/default. Changes do not mutate any element's local Cursor property.</summary>
public interface IDrawingCursorSource
{
    CursorShape? CurrentCursor { get; }
    event EventHandler? CursorChanged;
}
