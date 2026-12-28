namespace MicroSugar.Mxui;

/// <summary>A native text box editing operation the platform performs.</summary>
public enum TextBoxEditOperation
{
    /// <summary>Report the selection in <see cref="TextBoxEditRequest.Start"/>/<see cref="TextBoxEditRequest.Length"/>
    /// and, when the platform knows it, the caret side in <see cref="TextBoxEditRequest.CaretAtStart"/>.</summary>
    GetSelection,
    /// <summary>Select <see cref="TextBoxEditRequest.Start"/>/<see cref="TextBoxEditRequest.Length"/>, the caret at the start
    /// when <see cref="TextBoxEditRequest.CaretAtStart"/> is true, otherwise at the end.</summary>
    Select,
    /// <summary>Replace the selection with <see cref="TextBoxEditRequest.Text"/> as typing would (the platform's undo
    /// history and length limit apply); the caret ends after the inserted text.</summary>
    ReplaceSelection,
    Copy, Cut, Paste, Undo, Redo,
    /// <summary>Report in <see cref="TextBoxEditRequest.Result"/> whether <see cref="Undo"/> would do something.</summary>
    QueryUndo,
    /// <summary>Report in <see cref="TextBoxEditRequest.Result"/> whether <see cref="Redo"/> would do something.</summary>
    QueryRedo,
}

/// <summary>
/// Handler command (<see cref="Command"/>) through which a native text box (<see cref="ITextBox"/>) edits programmatically: selection,
/// replacing text, clipboard and undo. Offsets are UTF-16 code units of <see cref="ITextBox.Text"/>. A handler sets
/// <see cref="Handled"/> when it performed or answered the operation; operations it leaves unhandled are unsupported on
/// that platform. After any selection change, including one this request made, the handler calls
/// <see cref="ITextBox.OnSelectionChanged"/>.
/// </summary>
public sealed class TextBoxEditRequest
{
    public const string Command = "TextBoxEdit";
    public TextBoxEditRequest(TextBoxEditOperation operation, int start = 0, int length = 0, bool? caretAtStart = null, string? text = null)
    { Operation = operation; Start = start; Length = length; CaretAtStart = caretAtStart; Text = text; }
    public TextBoxEditOperation Operation { get; }
    public int Start { get; set; }
    public int Length { get; set; }
    /// <summary>Which end of the selection the caret is at; null when the platform cannot tell.</summary>
    public bool? CaretAtStart { get; set; }
    public string? Text { get; }
    /// <summary>Set by the handler: the operation was performed or answered.</summary>
    public bool Handled { get; set; }
    /// <summary>Set by the handler: the answer of a query, or whether a clipboard/undo operation changed anything.</summary>
    public bool Result { get; set; }
}
