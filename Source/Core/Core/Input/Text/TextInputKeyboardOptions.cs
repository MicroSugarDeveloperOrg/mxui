namespace MicroSugar.Mxui.Input;

public enum TextInputReturnKey { Default, Return, Next, Previous, Done, Go, Search, Send }
/// <summary>The kind of text an editor expects (standard TextInputContentType): platforms pick the soft keyboard layout and
/// input hints from it. It does not validate or mask input (use IsPassword / MaxLength for that).</summary>
public enum TextInputContentType { Normal, Alpha, Digits, Pin, Number, Email, Url, Name, Password, Social, Search }

/// <summary>Standard InputMethod.IsInputMethodEnabled for platforms that express direct input through the content type: with the
/// input method off, free-text kinds become half-width alphanumeric input (digits, e-mail, URL and password already are direct).</summary>
public static class TextInputMethod
{
    public static TextInputContentType DirectInput(TextInputContentType type, bool inputMethodEnabled)
        => !inputMethodEnabled && type is TextInputContentType.Normal or TextInputContentType.Name or TextInputContentType.Social or TextInputContentType.Search
            ? TextInputContentType.Alpha : type;
    /// <summary>The content type a native editor applies: its ContentType, as direct input when its input method is off.</summary>
    public static TextInputContentType DirectInputFor(object? editor)
        => DirectInput((editor as ITextInputContentOptions)?.ContentType ?? TextInputContentType.Normal, IsEnabled(editor));
    /// <summary>Whether an editor allows its input method (true unless it opts out through ITextInputMethodOptions).</summary>
    public static bool IsEnabled(object? editor) => editor is not ITextInputMethodOptions { IsInputMethodEnabled: false };
}

/// <summary>Optional editor hints shared by native and drawing text input.</summary>
public interface ITextInputKeyboardOptions
{
    TextInputReturnKey ReturnKey { get; }
    bool UseSystemSoftKeyboard { get; }
}
/// <summary>Optional: the editor's expected content kind. Editors without it are treated as Normal.</summary>
/// <summary>Optional standard InputMethod.IsInputMethodEnabled of an editor (false asks for direct character input).</summary>
public interface ITextInputMethodOptions
{
    bool IsInputMethodEnabled { get; }
}
public interface ITextInputContentOptions
{
    TextInputContentType ContentType { get; }
}
public interface ITextInputActionTarget
{
    bool PerformTextInputAction(TextInputReturnKey action);
}
public interface ITextInputReturnCommandSource
{
    System.Windows.Input.ICommand? ReturnCommand { get; }
    object? ReturnCommandParameter { get; }
}
/// <summary>Optional native capture-phase key bridge for an application-owned preedit.</summary>
public interface ITextInputPreeditTarget
{
    bool HasOwnedPreedit { get; }
    void ProcessPreeditKey(KeyEventArgs args, bool isDown);
    void CancelOwnedPreedit();
}

/// <summary>Native selection-aware software edits, through the existing handler command channel.</summary>
public sealed class SoftwareTextInputRequest(TextInputEventArgs input) : RetrievePlatformValueRequest<bool>
{
    private Action<string, int, int>? _capture;
    private NativePreeditSnapshot? _restore;
    internal bool Applied { get; private set; }
    internal static SoftwareTextInputRequest Capture(Action<string, int, int> capture)
        => new(new TextInputEventArgs(TextInputAction.DeleteSelection)) { _capture = capture };
    internal static SoftwareTextInputRequest Restore(NativePreeditSnapshot snapshot)
        => new(new TextInputEventArgs(TextInputAction.DeleteSelection)) { _restore = snapshot };
    public const string Command = "SoftwareTextInput";
    public TextInputEventArgs Input { get; } = input ?? throw new ArgumentNullException(nameof(input));
    public static int Utf16Offset(string text, int codePoints)
    { var p = 0; for (var i = 0; i < codePoints && p < text.Length; i++) p += char.IsSurrogatePair(text, p) ? 2 : 1; return p; }
    public static int CodePointOffset(string text, int utf16)
    { var count = 0; for (var p = 0; p < Math.Min(utf16, text.Length); count++) p += char.IsSurrogatePair(text, p) ? 2 : 1; return count; }
    public void Apply(ITextBox editor, string text, int start, int end, Action<string, int, int> write)
    {
        if (_capture is { } capture)
        { capture(text, Math.Max(0, Math.Min(text.Length, start)), Math.Max(0, Math.Min(text.Length, end))); Applied = true; SetResult(true); return; }
        if (_restore is { } snapshot)
        {
            if (editor.IsReadOnly || (editor.Text ?? string.Empty) != snapshot.Text) { SetResult(false); return; }
            write(snapshot.Text, snapshot.Start, snapshot.End); Applied = (editor.Text ?? string.Empty) == snapshot.Text; SetResult(Applied); return;
        }
        if (editor.IsReadOnly) { SetResult(false); return; }
        var buffer = new TextEditBuffer { Text = text };
        buffer.Select(Math.Max(0, Math.Min(text.Length, start)), Math.Max(0, Math.Min(text.Length, end)));
        var changed = Input.Action switch
        {
            TextInputAction.Insert => buffer.ReplaceSelection(Input.Text.Replace("\r", string.Empty).Replace("\n", string.Empty)),
            TextInputAction.DeleteBackward => buffer.DeleteBackward(),
            TextInputAction.DeleteForward => buffer.DeleteForward(),
            TextInputAction.DeleteSelection => buffer.ReplaceSelection(string.Empty),
            _ => false
        };
        if (!changed || editor.MaxLength > 0 && buffer.Text.Length > editor.MaxLength) { SetResult(false); return; }
        var published = false;
        EventHandler<TextChangedEventArgs> observed = (_, _) => published = true;
        editor.TextChanged += observed;
        try { write(buffer.Text, buffer.Selection.Start, buffer.Selection.End); }
        finally { editor.TextChanged -= observed; }
        if (!published && editor.Text != buffer.Text) editor.OnTextChanged(new TextChangedEventArgs(buffer.Text));
        Input.Handled = true; SetResult(true);
    }
}
internal sealed class NativePreeditSnapshot(string text, int start, int end)
{
    internal string Text { get; } = text;
    internal int Start { get; } = Math.Min(start, end);
    internal int End { get; } = Math.Max(start, end);
    internal string? InsertedText(string changed)
    {
        var suffix = Text.Length - End;
        if (changed.Length < Start + suffix || !changed.StartsWith(Text.Substring(0, Start), StringComparison.Ordinal) ||
            !changed.EndsWith(Text.Substring(End), StringComparison.Ordinal)) return null;
        return changed.Substring(Start, changed.Length - Start - suffix);
    }
}

public static class TextInputFocusNavigation
{
    /// <summary>Native form editor order, bounded to its window. Does not wrap.</summary>
    public static bool Move(IView origin, bool reverse)
    {
        if (origin is not IVirtualView node) return false;
        var root = node;
        while (root.Parent is { } parent) root = parent;
        var editors = new List<IView>();
        void Visit(IVirtualView current)
        {
            if (current is ITextInputTarget && current is IView { Focusable: true } view && current is not MxObject { IsDisposed: true }) editors.Add(view);
            if (current is IWindow { Content: { } content }) Visit(content);
            else if (current is IPanel panel) foreach (var child in panel.Children) Visit(child);
        }
        Visit(root); var index = editors.FindIndex(view => ReferenceEquals(view, origin));
        var next = index + (reverse ? -1 : 1);
        return index >= 0 && next >= 0 && next < editors.Count && editors[next].Focus();
    }
}
