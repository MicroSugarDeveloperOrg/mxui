namespace MicroSugar.Mxui.Input;

/// <summary>A read-only UTF-16 snapshot for platform text services. Text includes any visible
/// composition preview; the authoritative committed text remains owned by the editor.</summary>
public sealed class TextEditingState
{
    public string Text { get; }
    public TextSelection Selection { get; }
    public int Caret { get; }
    public TextSelection? Composition { get; }
    public bool AcceptsReturn { get; }
    /// <summary>Trusted text-service snapshot only. Hosts must disable prediction/personalized learning.</summary>
    public bool IsPassword { get; init; }
    public TextInputReturnKey ReturnKey { get; init; }
    public TextInputContentType ContentType { get; init; }
    /// <summary>Standard InputMethod.IsInputMethodEnabled: false asks the platform for direct (non-IME) character input.</summary>
    public bool IsInputMethodEnabled { get; init; } = true;
    public bool UseSystemSoftKeyboard { get; init; } = true;
    /// <summary>Optional stable identity of the active logical editor. Hosts can restart an
    /// input session when focus moves between editors whose text happens to be identical.</summary>
    public object? EditorToken { get; }

    public TextEditingState(string text, TextSelection selection, int caret,
        TextSelection? composition = null, object? editorToken = null, bool acceptsReturn = false)
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        if (selection.End > text.Length) throw new ArgumentOutOfRangeException(nameof(selection));
        if (caret < selection.Start || caret > selection.End)
            throw new ArgumentOutOfRangeException(nameof(caret));
        if (composition is { } range && range.End > text.Length)
            throw new ArgumentOutOfRangeException(nameof(composition));
        Selection = selection;
        Caret = caret;
        Composition = composition;
        EditorToken = editorToken;
        AcceptsReturn = acceptsReturn;
    }
}

/// <summary>Optional editor state exposed to text-service hosts without a native control handler.</summary>
public interface ITextEditingStateSource
{
    TextEditingState? EditingState { get; }
}

/// <summary>Optional selection operation from a text service, using UTF-16 offsets.</summary>
public interface ITextSelectionTarget
{
    void SelectText(int start, int end);
}

/// <summary>Marks existing UTF-16 text as composing without changing its contents or selection.</summary>
public interface ITextCompositionRegionTarget
{
    bool SetCompositionRegion(int start, int end);
}
