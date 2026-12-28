using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A functional editor part, independent of its template, brushes and typography.
/// Text is committed text; IME preview is exposed only through EditingState.</summary>
public interface IDrawingTextEditorPart : IDrawingElement, ITextInputTarget,
    ITextEditingStateSource, ITextSelectionTarget, ITextCompositionRegionTarget
{
    string Text { get; set; }
    TextSelection Selection { get; set; }
    bool IsReadOnly { get; set; }
    bool AcceptsReturn { get; set; }
    event EventHandler? TextChanged;

    /// <summary>Register a side-effect-free predicate for keys owned by the composite.
    /// Before editing a physical key, an implementation tests these predicates. A reserved
    /// key is left unhandled for normal routing, not executed here. Composition takes priority.
    /// The returned lease unregisters the predicate without disposing the editor.
    /// Registration failure must clean up any partial registration.</summary>
    IDisposable RegisterKeyReservation(Func<KeyEventArgs, bool> reservation);
}

/// <summary>Optional model-validation display for composite-owned editing sessions.</summary>
public interface IDrawingTextEditorValidationPart : IDrawingTextEditorPart
{
    IDisposable ObserveValidation(object? source, string? property);
    void PresentValidation(object source, string? error);
}

/// <summary>Optional return command whose result controls completion of a soft-keyboard action.
/// Returning false keeps the editing session and keyboard available for correction.</summary>
public interface IDrawingTextInputReturnCommand : System.Windows.Input.ICommand
{
    bool ExecuteReturn(object? parameter);
}
