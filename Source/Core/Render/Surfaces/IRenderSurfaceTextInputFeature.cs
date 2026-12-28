using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional native text-service lease for one drawing surface. This is separate from
/// physical key routing; an IME may commit text without producing corresponding key events.</summary>
public interface IRenderSurfaceTextInputFeature : IRenderSurfaceFeature
{
    IDisposable BindTextInput(Action<TextInputEventArgs> committed,
        Action<TextCompositionEventArgs> composing);
    /// <summary>Caret rectangle in surface-local logical pixels, or null when no editor is focused.</summary>
    void SetCaretBounds(Rect? bounds);
}
