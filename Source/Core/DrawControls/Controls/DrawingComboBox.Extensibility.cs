using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Internal extension points used by DrawingAutoCompleteBox's standard members (filters, Populating / Populated,
// DropDownOpening / DropDownClosing, inline text completion). ComboBox behaviour is unchanged by default.
public partial class DrawingComboBox
{
    private bool _populateAccepted;
    /// <summary>Before suggestions are computed for <paramref name="query"/>; false defers population.</summary>
    private protected virtual bool OnPopulating(string query) => true;
    /// <summary>After suggestions were published for <paramref name="query"/>.</summary>
    private protected virtual void OnPopulated(IReadOnlyList<object?> suggestions, string query) { }
    /// <summary>Records a query below the minimum prefix without publishing a population event.</summary>
    private protected virtual void OnSuggestionsSuppressed(string query) { }
    /// <summary>Extra item filter after OptionFilter; null keeps the TextSearchMode match.</summary>
    private protected virtual bool? FilterSuggestion(object? item, string itemText, string query) => null;
    /// <summary>Whether IsDropDownOpen may change to <paramref name="open"/> (cancelable opening / closing).</summary>
    private protected virtual bool AllowDropDownChange(bool open) => true;
    /// <summary>Recomputes suggestions for the current text without asking OnPopulating again.</summary>
    private protected void Repopulate(bool open) { _populateAccepted = true; try { RefreshSuggestions(open); } finally { _populateAccepted = false; } }
    /// <summary>The text a chosen suggestion writes into the box (<paramref name="query"/> is the typed text).</summary>
    private protected virtual string CommittedText(object? item, string query) => ItemText(item);
    private protected string SuggestionText(object? item) => ItemText(item);
    private protected bool IsEditorFocused => _editor?.IsFocused == true;
    /// <summary>Upper bound on published suggestions; AutoCompleteBox maps it to MaxSuggestionCount.</summary>
    private protected virtual int SuggestionLimit => int.MaxValue;
    /// <summary>Presses on a template button that acts through its own command (the AutoCompleteBox drop-down button).</summary>
    private protected virtual bool IsPartButtonPress(IDrawingElement? source) => false;
    /// <summary>Whether the open list shows every local item (drop-down button) rather than the matches for the text.</summary>
    private protected bool IsListingAllSuggestions => _listAll;
    /// <summary>Lists every local item up to <see cref="SuggestionLimit"/> without touching Text, selection or SelectedItem;
    /// the next edit or closing the list returns to ordinary filtering. Nothing opens for an empty source.</summary>
    private protected void ShowAllSuggestions()
    {
        if (IsDisposed || !IsInputEnabled || !IsEditable) return;
        _listAll = true;
        Repopulate(open: true);
        if (IsDropDownOpen && Suggestions.Count > 0) { _editor?.Focus(); return; }
        _listAll = false; RefreshSuggestions(false);
    }
    /// <summary>The editable text box part when it is a <see cref="DrawingTextBox"/>.</summary>
    private protected DrawingTextBox? EditorTextBox => _editor as DrawingTextBox;
    /// <summary>Shows <paramref name="completed"/> as the text with the part after <paramref name="typedLength"/> selected,
    /// without recomputing suggestions (they stay those of the typed prefix).</summary>
    private protected void CompleteText(string completed, int typedLength)
    {
        if (_editor is not { } editor || IsDisposed) return;
        _changingText = true;
        try
        {
            Text = completed;
            var selection = new TextSelection(typedLength, completed.Length - typedLength);
            // Usually called while the editor is still notifying the typed change: the box applies it right after.
            if (editor is DrawingTextBox box) box.ReplaceText(completed, selection);
            else { editor.Text = completed; if (editor.Text == completed) editor.Selection = selection; }
        }
        finally { _changingText = false; }
    }
}
