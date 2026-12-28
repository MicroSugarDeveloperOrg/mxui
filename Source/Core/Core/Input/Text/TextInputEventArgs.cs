namespace MicroSugar.Mxui.Input;

/// <summary>Text-service edit independent of physical key events. Native controls can share it.</summary>
public enum TextInputAction { Insert, DeleteBackward, DeleteForward, DeleteSurrounding, DeleteSelection }

public sealed class TextInputEventArgs : EventArgs
{
    public string Text { get; }
    public TextInputAction Action { get; }
    public int BeforeLength { get; }
    public int AfterLength { get; }
    public bool LengthsAreCodePoints { get; }
    public bool Handled { get; set; }
    public TextInputEventArgs(string text)
    {
        Text = !string.IsNullOrEmpty(text) ? text : throw new ArgumentException("Committed text cannot be empty.", nameof(text));
        Action = TextInputAction.Insert;
    }
    public TextInputEventArgs(TextInputAction action)
    {
        if (action is not (TextInputAction.DeleteBackward or TextInputAction.DeleteForward or TextInputAction.DeleteSelection))
            throw new ArgumentOutOfRangeException(nameof(action));
        Action = action;
        Text = string.Empty;
    }
    /// <summary>Delete around (but not within) the current selection, as requested by an IME.</summary>
    public TextInputEventArgs(int beforeLength, int afterLength, bool lengthsAreCodePoints)
    {
        if (beforeLength < 0) throw new ArgumentOutOfRangeException(nameof(beforeLength));
        if (afterLength < 0) throw new ArgumentOutOfRangeException(nameof(afterLength));
        Action = TextInputAction.DeleteSurrounding;
        BeforeLength = beforeLength;
        AfterLength = afterLength;
        LengthsAreCodePoints = lengthsAreCodePoints;
        Text = string.Empty;
    }
}

/// <summary>Uncommitted IME preedit text. Empty text cancels the current composition.</summary>
public sealed class TextCompositionEventArgs : EventArgs
{
    public string Text { get; }
    /// <summary>Optional UTF-16 caret offset from the beginning of the replacement preview.
    /// The caret may lie outside the composing span; consumers clamp it to the visible text.</summary>
    public int? CaretOffset { get; }
    public TextCompositionEventArgs(string text, int? caretOffset = null)
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        CaretOffset = caretOffset;
    }
}

/// <summary>Receives platform text input without assuming a native view handler.</summary>
public interface ITextInputTarget
{
    void OnTextInput(TextInputEventArgs e);
    void OnTextComposition(TextCompositionEventArgs e);
}
