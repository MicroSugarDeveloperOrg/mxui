using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Standard XAML MaskedTextBox capability (Mask / PromptChar / MaskCompleted / MaskFull). The edit buffer applies the
// mask, so typing, paste, IME commits and deletes all overwrite mask positions; Text always has the mask's shape.
public partial class DrawingTextBox
{
    public static readonly BindableProperty<DrawingTextBox, string?> MaskProperty =
        BindableProperty<DrawingTextBox, string?>.Create(nameof(Mask), null, propertyChanged: static (box, _, _) => box.RebuildMask());
    public static readonly BindableProperty<DrawingTextBox, char> PromptCharProperty =
        BindableProperty<DrawingTextBox, char>.Create(nameof(PromptChar), '_', validateValue: static (_, c) => !char.IsControl(c),
            propertyChanged: static (box, _, _) => box.RebuildMask());

    public static readonly BindableProperty<DrawingTextBox, bool> AsciiOnlyProperty = MaskOption(nameof(AsciiOnly), false);
    public static readonly BindableProperty<DrawingTextBox, bool> ResetOnPromptProperty = MaskOption(nameof(ResetOnPrompt), true);
    public static readonly BindableProperty<DrawingTextBox, bool> ResetOnSpaceProperty = MaskOption(nameof(ResetOnSpace), true);
    public static readonly BindableProperty<DrawingTextBox, System.Globalization.CultureInfo?> MaskCultureProperty =
        BindableProperty<DrawingTextBox, System.Globalization.CultureInfo?>.Create(nameof(MaskCulture), null, propertyChanged: static (box, _, _) => box.RebuildMask());
    public static readonly BindableProperty<DrawingTextBox, bool> HidePromptOnLeaveProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(HidePromptOnLeave), false, propertyChanged: static (box, _, _) => box.RefreshPromptDisplay());
    private static BindableProperty<DrawingTextBox, bool> MaskOption(string name, bool value)
        => BindableProperty<DrawingTextBox, bool>.Create(name, value, propertyChanged: static (box, _, _) => box.RebuildMask());
    /// <summary>Only ASCII characters are accepted into mask positions.</summary>
    public bool AsciiOnly { get => GetValue(AsciiOnlyProperty); set => SetValue(AsciiOnlyProperty, value); }
    /// <summary>Typing the prompt character clears the position (default true).</summary>
    public bool ResetOnPrompt { get => GetValue(ResetOnPromptProperty); set => SetValue(ResetOnPromptProperty, value); }
    /// <summary>Typing a space clears the position (default true).</summary>
    public bool ResetOnSpace { get => GetValue(ResetOnSpaceProperty); set => SetValue(ResetOnSpaceProperty, value); }
    /// <summary>Culture of the mask separators (. , : / $); null uses the current culture (standard MaskedTextBox.Culture).</summary>
    public System.Globalization.CultureInfo? MaskCulture { get => GetValue(MaskCultureProperty); set => SetValue(MaskCultureProperty, value); }
    /// <summary>Unfilled positions show as spaces while the box is not focused; Text keeps its prompts.</summary>
    public bool HidePromptOnLeave { get => GetValue(HidePromptOnLeaveProperty); set => SetValue(HidePromptOnLeaveProperty, value); }
    private bool HidesPrompts => HidePromptOnLeave && !IsFocused && _edit.Mask is not null;
    private void RefreshPromptDisplay() { if (_edit.Mask is not null && !IsDisposed) { InvalidateMeasure(); InvalidateVisual(); } }

    /// <summary>The input mask (<see cref="TextMask"/> syntax); null or empty for free text.</summary>
    public string? Mask { get => GetValue(MaskProperty); set => SetValue(MaskProperty, value); }
    /// <summary>Shown in mask positions with nothing entered.</summary>
    public char PromptChar { get => GetValue(PromptCharProperty); set => SetValue(PromptCharProperty, value); }
    /// <summary>Every required mask position has a character (true without a mask).</summary>
    public bool MaskCompleted => _edit.Mask?.IsCompleted(Text) ?? true;
    /// <summary>Every mask position has a character (true without a mask).</summary>
    public bool MaskFull => _edit.Mask?.IsFull(Text) ?? true;
    /// <summary>The entered characters without literals and prompts (the text itself without a mask).</summary>
    public string UnmaskedText => _edit.Mask?.Unmasked(Text) ?? Text;

    private void RebuildMask()
    {
        var old = _edit.Mask;
        var raw = old is not null ? old.Unmasked(Text) : Text;
        _edit.Mask = string.IsNullOrEmpty(Mask) ? null : new TextMask(Mask!, PromptChar, MaskCulture, AsciiOnly, ResetOnPrompt, ResetOnSpace);
        if (_edit.Mask is { } mask) Text = mask.Format(raw);
        else if (old is not null) Text = raw;
    }
}
