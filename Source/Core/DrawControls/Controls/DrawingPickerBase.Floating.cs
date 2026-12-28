using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard UseFloatingWatermark / UseFloatingPlaceholder (forwarded to a text box editor part) and a hook for typed text
// that does not parse.
public abstract partial class DrawingPickerBase
{
    public static readonly BindableProperty<DrawingPickerBase, bool> UseFloatingPlaceholderProperty =
        BindableProperty<DrawingPickerBase, bool>.Create(nameof(UseFloatingPlaceholder), false, propertyChanged: static (picker, _, _) => picker.ForwardFloatingPlaceholder());
    /// <summary>For templates that float the placeholder above the text (the Ant theme does not); forwarded to the editor.</summary>
    public bool UseFloatingPlaceholder { get => GetValue(UseFloatingPlaceholderProperty); set => SetValue(UseFloatingPlaceholderProperty, value); }
    private protected void ForwardFloatingPlaceholder() { if (_editor is DrawingTextBox box && !box.IsDisposed) box.UseFloatingPlaceholder = UseFloatingPlaceholder; }
    /// <summary>Typed text that could not be committed (the picker is marked invalid and keeps its value).</summary>
    protected virtual void OnTextCommitFailed(string text) { }
}

/// <summary>Raised when typed text is not a valid date (standard CalendarDatePickerDateValidationErrorEventArgs).</summary>
public sealed class CalendarDatePickerDateValidationErrorEventArgs(Exception exception, string text) : EventArgs
{
    public Exception Exception { get; } = exception;
    public string Text { get; } = text;
    /// <summary>Set to rethrow <see cref="Exception"/> after the handlers run.</summary>
    public bool ThrowException { get; set; }
}
