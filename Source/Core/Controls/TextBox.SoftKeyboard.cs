using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

public partial class TextBox : ITextInputCasing, ITextInputPreeditTarget, ITextInputContentOptions, Input.ITextInputMethodOptions
{
    /// <summary>Identifies the CharacterCasing bindable property.</summary>
    public static readonly BindableProperty<TextBox, CharacterCasing> CharacterCasingProperty =
        BindableProperty<TextBox, CharacterCasing>.Create(nameof(CharacterCasing), CharacterCasing.Normal,
            validateValue: static (_, value) => value is >= CharacterCasing.Normal and <= CharacterCasing.Upper);
    /// <summary>Converts new user input on commit. Existing text, assignments, preedit and passwords are preserved.</summary>
    public CharacterCasing CharacterCasing { get => GetValue(CharacterCasingProperty); set => SetValue(CharacterCasingProperty, value); }

    public static readonly BindableProperty<TextBox, TextInputContentType> ContentTypeProperty = BindableProperty<TextBox, TextInputContentType>.Create(nameof(ContentType), TextInputContentType.Normal,
        validateValue: static (_, value) => value >= TextInputContentType.Normal && value <= TextInputContentType.Search);
    /// <summary>Expected content (standard TextInputOptions.ContentType): selects the soft keyboard layout and input hints.</summary>
    public TextInputContentType ContentType { get => GetValue(ContentTypeProperty); set => SetValue(ContentTypeProperty, value); }
    /// <summary>Standard InputMethod.IsInputMethodEnabled: false asks the platform for direct character input.</summary>
    public static readonly BindableProperty<TextBox, bool> IsInputMethodEnabledProperty = BindableProperty<TextBox, bool>.Create(nameof(IsInputMethodEnabled), true);
    public bool IsInputMethodEnabled { get => GetValue(IsInputMethodEnabledProperty); set => SetValue(IsInputMethodEnabledProperty, value); }
    public static readonly BindableProperty<TextBox, TextInputReturnKey> ReturnKeyProperty = BindableProperty<TextBox, TextInputReturnKey>.Create(nameof(ReturnKey), TextInputReturnKey.Default,
        validateValue: static (_, value) => value >= TextInputReturnKey.Default && value <= TextInputReturnKey.Send);
    public static readonly BindableProperty<TextBox, bool> UseSystemSoftKeyboardProperty = BindableProperty<TextBox, bool>.Create(nameof(UseSystemSoftKeyboard), true);
    public static readonly BindableProperty<TextBox, ICommand?> ReturnCommandProperty = BindableProperty<TextBox, ICommand?>.Create(nameof(ReturnCommand), null);
    public static readonly BindableProperty<TextBox, object?> ReturnCommandParameterProperty = BindableProperty<TextBox, object?>.Create(nameof(ReturnCommandParameter), null);
    public TextInputReturnKey ReturnKey { get => GetValue(ReturnKeyProperty); set => SetValue(ReturnKeyProperty, value); }
    public bool UseSystemSoftKeyboard { get => GetValue(UseSystemSoftKeyboardProperty); set => SetValue(UseSystemSoftKeyboardProperty, value); }
    public ICommand? ReturnCommand { get => GetValue(ReturnCommandProperty); set => SetValue(ReturnCommandProperty, value); }
    public object? ReturnCommandParameter { get => GetValue(ReturnCommandParameterProperty); set => SetValue(ReturnCommandParameterProperty, value); }
    private TextInputReturnKey EffectiveReturnKey => ReturnKey != TextInputReturnKey.Default ? ReturnKey : ReturnCommand is not null ? TextInputReturnKey.Done : TextInputReturnKey.Default;
    TextInputReturnKey ITextInputKeyboardOptions.ReturnKey => EffectiveReturnKey;
    private string _softwarePreedit = string.Empty;
    private NativePreeditSnapshot? _nativePreeditSnapshot;
    private bool _nativeTextKeyPending;
    private string? _restoringPreeditText;
    bool ITextInputPreeditTarget.HasOwnedPreedit => TextCompositionKeys.IsActive(this);
    void ITextInputPreeditTarget.CancelOwnedPreedit() => TextCompositionKeys.CancelExternal(this);
    void ITextInputPreeditTarget.ProcessPreeditKey(KeyEventArgs args, bool isDown) => ProcessPreeditKey(args, isDown);
    private void ProcessPreeditKey(KeyEventArgs args, bool isDown)
    {
        if (!isDown) { _nativeTextKeyPending = false; TextCompositionKeys.KeyUp(args, TextCompositionKeys.NativeScope(this)); return; }
        _nativeTextKeyPending = false;
        if (args.Handled) return;
        if (args.IsComposing || Handler is IKeyboardCompositionSource { IsComposing: true })
        { TextCompositionKeys.CancelExternal(this); return; }
        if (TextCompositionKeys.KeyDown(this, args)) return;
        // This records intent only. The text itself is read from the native edit,
        // never reconstructed from a virtual key or keyboard layout.
        _nativeTextKeyPending = _softwarePreedit.Length != 0 && TextCompositionKeys.IsActive(this) &&
            (args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Alt | ModifierKeys.Cmd)) == 0 &&
            (args.Key is >= Key.A and <= Key.Z || args.Key == Key.OemQuotes);
    }
    public void OnTextComposition(TextCompositionEventArgs e)
    {
        if (IsDisposed || IsReadOnly && e.Text.Length != 0) return;
        if (e.Text.Length == 0 && TextCompositionKeys.IsActive(this) && !TextCompositionKeys.IsOutput(this)) return;
        if (!TextCompositionKeys.IsOutput(this) && e.Text.Length != 0) TextCompositionKeys.CancelExternal(this);
        if (_softwarePreedit.Length == 0 && e.Text.Length != 0 && TextCompositionKeys.IsActive(this))
        {
            _nativePreeditSnapshot = null;
            var capture = SoftwareTextInputRequest.Capture((text, start, end) => _nativePreeditSnapshot = new(text, start, end));
            Handler?.Invoke(SoftwareTextInputRequest.Command, capture);
        }
        _softwarePreedit = e.Text;
        if (e.Text.Length == 0) { _nativePreeditSnapshot = null; _nativeTextKeyPending = false; }
    }
    private bool ContinueNativePreedit(string changed)
    {
        var pending = _nativeTextKeyPending; _nativeTextKeyPending = false;
        if (!pending || !IsFocused || IsReadOnly || IsPassword || Handler is IKeyboardCompositionSource { IsComposing: true } ||
            _nativePreeditSnapshot is not { } snapshot || snapshot.Text != (Text ?? string.Empty) ||
            snapshot.InsertedText(changed) is not { Length: > 0 } insertion) return false;
        var args = new TextInputEventArgs(insertion); var before = Text;
        var handled = TextCompositionKeys.TextInput(this, args, () =>
        {
            var restore = SoftwareTextInputRequest.Restore(snapshot);
            _restoringPreeditText = snapshot.Text;
            try { Handler?.Invoke(SoftwareTextInputRequest.Command, restore); return restore.Applied; }
            finally { _restoringPreeditText = null; }
        });
        return handled || Text != before;
    }
    public void OnTextInput(TextInputEventArgs e)
    {
        if (IsDisposed || !IsFocused || IsReadOnly || Handler is null) return;
        if (Handler is IKeyboardCompositionSource { IsComposing: true }) TextCompositionKeys.CancelExternal(this);
        else if (TextCompositionKeys.TextInput(this, e)) return;
        var input = !IsPassword && e.Action == TextInputAction.Insert && CharacterCasing != CharacterCasing.Normal
            ? new TextInputEventArgs(TextCasing.Convert(e.Text, CharacterCasing)) : e;
        Handler.Invoke(SoftwareTextInputRequest.Command, new SoftwareTextInputRequest(input));
        e.Handled = input.Handled;
        if (e.Handled) { _softwarePreedit = string.Empty; _nativePreeditSnapshot = null; }
    }
    public bool PerformTextInputAction(TextInputReturnKey action)
    {
        if (IsDisposed || !IsFocused || _softwarePreedit.Length != 0 || Handler is IKeyboardCompositionSource { IsComposing: true }) return false;
        if (action == TextInputReturnKey.Default) action = EffectiveReturnKey;
        if (action is TextInputReturnKey.Default or TextInputReturnKey.Return) return false;
        if (ReturnCommand is { } command)
        { if (!command.CanExecute(ReturnCommandParameter)) return false; command.Execute(ReturnCommandParameter); if (IsDisposed || !IsFocused) return true; }
        if (action == TextInputReturnKey.Done)
        {
            for (IVirtualView? current = this; current is not null; current = current.Parent)
                if (current is IWindow window) { SoftKeyboard.For(window).Hide(); break; }
        }
        return action is TextInputReturnKey.Next or TextInputReturnKey.Previous ? TextInputFocusNavigation.Move(this, action == TextInputReturnKey.Previous) : true;
    }
}
