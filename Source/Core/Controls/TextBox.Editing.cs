using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

// programmatic editing of the native text box (WPF TextBox selection, clipboard and undo members). The platform
// handler performs the operations (TextBoxEditRequest); an operation the handler leaves unhandled is unsupported there.
public partial class TextBox
{
    private (int Start, int Length, bool CaretAtStart)? _lastSelect;

    /// <summary>Raised when the selection or caret changes.</summary>
    public event EventHandler? SelectionChanged;
    /// <inheritdoc />
    public void OnSelectionChanged() { if (!IsDisposed) SelectionChanged?.Invoke(this, EventArgs.Empty); }

    /// <summary>Start of the selection, in UTF-16 code units of <see cref="Text"/>.</summary>
    public int SelectionStart { get => ReadSelection().Start; set => Select(value, Math.Max(0, ReadSelection().Start + ReadSelection().Length - Math.Max(0, value))); }
    /// <summary>Length of the selection (0: just a caret).</summary>
    public int SelectionLength { get => ReadSelection().Length; set => Select(ReadSelection().Start, value); }
    /// <summary>The selected text (empty for a password box).</summary>
    public string SelectedText
    {
        get { if (IsPassword) return string.Empty; var (start, length, _) = ReadSelection(); return (Text ?? string.Empty).Substring(start, length); }
    }
    /// <summary>The caret: the moving end of the selection. Setting it collapses the selection there.</summary>
    public int CaretIndex { get { var (start, length, atStart) = ReadSelection(); return atStart ? start : start + length; } set => Select(value, 0); }

    /// <summary>False when the platform handler does not support programmatic editing.</summary>
    public bool IsEditingSupported => !IsDisposed && Edit(new TextBoxEditRequest(TextBoxEditOperation.GetSelection)).Handled;

    /// <summary>Selects <paramref name="length"/> characters from <paramref name="start"/>, the caret at the end.</summary>
    public void Select(int start, int length) => SelectRange(start, length, caretAtStart: false);
    public void SelectAll() => Select(0, (Text ?? string.Empty).Length);
    public bool Copy() => !IsPassword && ReadSelection().Length > 0 && Perform(TextBoxEditOperation.Copy);
    public bool Cut() => !IsPassword && !IsReadOnly && ReadSelection().Length > 0 && Perform(TextBoxEditOperation.Cut);
    public bool Paste() => !IsReadOnly && Perform(TextBoxEditOperation.Paste);
    public bool Undo() => !IsReadOnly && Perform(TextBoxEditOperation.Undo);
    public bool Redo() => !IsReadOnly && Perform(TextBoxEditOperation.Redo);
    public bool CanUndo => !IsReadOnly && Query(TextBoxEditOperation.QueryUndo);
    public bool CanRedo => !IsReadOnly && Query(TextBoxEditOperation.QueryRedo);

    /// <summary>Replaces the selection with <paramref name="text"/> as typing would; false when read-only or unsupported.</summary>
    public bool ReplaceSelection(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (IsReadOnly || IsDisposed) return false;
        if (!IsPassword) text = Input.TextCasing.Convert(text, CharacterCasing);
        return Edit(new TextBoxEditRequest(TextBoxEditOperation.ReplaceSelection, text: text)).Handled;
    }

    internal void SelectRange(int start, int length, bool caretAtStart)
    {
        if (IsDisposed) return;
        var textLength = (Text ?? string.Empty).Length;
        if (length < 0) { start += length; length = -length; }
        start = Math.Max(0, Math.Min(start, textLength)); length = Math.Max(0, Math.Min(length, textLength - start));
        if (length == 0) caretAtStart = false;
        if (Edit(new TextBoxEditRequest(TextBoxEditOperation.Select, start, length, caretAtStart)).Handled) _lastSelect = (start, length, caretAtStart);
    }

    internal (int Start, int Length, bool CaretAtStart) ReadSelection()
    {
        var textLength = (Text ?? string.Empty).Length;
        var request = Edit(new TextBoxEditRequest(TextBoxEditOperation.GetSelection));
        if (!request.Handled) return (textLength, 0, false);
        var start = Math.Max(0, Math.Min(request.Start, textLength)); var length = Math.Max(0, Math.Min(request.Length, textLength - start));
        // Platforms that cannot tell the caret side keep the side this text box last set for the same range.
        var atStart = request.CaretAtStart ?? (_lastSelect is { } last && last.Start == start && last.Length == length && last.CaretAtStart);
        return (start, length, length != 0 && atStart);
    }

    private TextBoxEditRequest Edit(TextBoxEditRequest request)
    {
        if (!IsDisposed) Handler?.Invoke(TextBoxEditRequest.Command, request);
        return request;
    }
    private bool Perform(TextBoxEditOperation operation)
    {
        if (IsDisposed) return false;
        var request = Edit(new TextBoxEditRequest(operation));
        return request.Handled && request.Result;
    }
    private bool Query(TextBoxEditOperation operation)
    {
        if (IsDisposed) return false;
        var request = Edit(new TextBoxEditRequest(operation));
        return request.Handled && request.Result;
    }
}
