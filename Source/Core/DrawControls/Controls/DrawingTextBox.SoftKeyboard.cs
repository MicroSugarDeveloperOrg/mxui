using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox : ITextInputCasing, ITextInputKeyboardOptions, ITextInputActionTarget, ITextInputReturnCommandSource, ITextInputContentOptions
{
    /// <summary>Identifies the CharacterCasing bindable property.</summary>
    public static readonly BindableProperty<DrawingTextBox, CharacterCasing> CharacterCasingProperty =
        BindableProperty<DrawingTextBox, CharacterCasing>.Create(nameof(CharacterCasing), CharacterCasing.Normal,
            validateValue: static (_, value) => value is >= CharacterCasing.Normal and <= CharacterCasing.Upper);
    /// <summary>Converts new user input on commit. Existing text, assignments, preedit and passwords are preserved.</summary>
    public CharacterCasing CharacterCasing { get => GetValue(CharacterCasingProperty); set => SetValue(CharacterCasingProperty, value); }

    public static readonly BindableProperty<DrawingTextBox, TextInputContentType> ContentTypeProperty = BindableProperty<DrawingTextBox, TextInputContentType>.Create(nameof(ContentType), TextInputContentType.Normal,
        validateValue: static (_, value) => value >= TextInputContentType.Normal && value <= TextInputContentType.Search, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Expected content (standard TextInputOptions.ContentType): selects the soft keyboard layout and input hints.</summary>
    public TextInputContentType ContentType { get => GetValue(ContentTypeProperty); set => SetValue(ContentTypeProperty, value); }
    public static readonly BindableProperty<DrawingTextBox, TextInputReturnKey> ReturnKeyProperty = BindableProperty<DrawingTextBox, TextInputReturnKey>.Create(nameof(ReturnKey), TextInputReturnKey.Default,
        validateValue: static (_, value) => value >= TextInputReturnKey.Default && value <= TextInputReturnKey.Send, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, bool> UseSystemSoftKeyboardProperty = BindableProperty<DrawingTextBox, bool>.Create(nameof(UseSystemSoftKeyboard), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, ICommand?> ReturnCommandProperty = BindableProperty<DrawingTextBox, ICommand?>.Create(nameof(ReturnCommand), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, object?> ReturnCommandParameterProperty = BindableProperty<DrawingTextBox, object?>.Create(nameof(ReturnCommandParameter), null);
    public TextInputReturnKey ReturnKey { get => GetValue(ReturnKeyProperty); set => SetValue(ReturnKeyProperty, value); }
    public bool UseSystemSoftKeyboard { get => GetValue(UseSystemSoftKeyboardProperty); set => SetValue(UseSystemSoftKeyboardProperty, value); }
    public ICommand? ReturnCommand { get => GetValue(ReturnCommandProperty); set => SetValue(ReturnCommandProperty, value); }
    public object? ReturnCommandParameter { get => GetValue(ReturnCommandParameterProperty); set => SetValue(ReturnCommandParameterProperty, value); }
    private TextInputReturnKey EffectiveReturnKey => ReturnKey != TextInputReturnKey.Default ? ReturnKey : ReturnCommand is not null && !AcceptsReturn ? TextInputReturnKey.Done : TextInputReturnKey.Default;
    TextInputReturnKey ITextInputKeyboardOptions.ReturnKey => EffectiveReturnKey;
    public bool PerformTextInputAction(TextInputReturnKey action)
    {
        if (IsDisposed || !IsFocused || !IsInputEnabled || _composition.Length != 0) return false;
        if (action == TextInputReturnKey.Default) action = EffectiveReturnKey;
        if (action is TextInputReturnKey.Default or TextInputReturnKey.Return) return false;
        var scene = FindScene();
        if (ReturnCommand is { } command)
        { if (!command.CanExecute(ReturnCommandParameter)) return false; if (command is IDrawingTextInputReturnCommand result) { if (!result.ExecuteReturn(ReturnCommandParameter)) return false; } else command.Execute(ReturnCommandParameter); if (IsDisposed || !IsFocused || !ReferenceEquals(scene, FindScene())) return true; }
        if (action == TextInputReturnKey.Done && scene is DrawingScene { Window: { } window }) SoftKeyboard.For(window).Hide();
        if (action is not (TextInputReturnKey.Next or TextInputReturnKey.Previous)) return true;
        if (scene is null) return false;
        var key = new KeyEventArgs(Key.Tab, action == TextInputReturnKey.Previous ? ModifierKeys.Shift : ModifierKeys.None);
        scene.OnKeyDown(key); return key.Handled;
    }
}
