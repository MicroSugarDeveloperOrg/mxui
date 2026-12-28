using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox
{
    /// <summary>Space reserved by an optional template for adornments. Padding remains an independent application input.
    /// All text, caret, selection, scrolling and IME geometry use the same resulting viewport.</summary>
    public static readonly BindableProperty<DrawingTextBox, Thickness> TextViewportInsetsProperty =
        BindableProperty<DrawingTextBox, Thickness>.Create(nameof(TextViewportInsets), Thickness.Zero,
            validateValue: static (_, value) => ValidInset(value.Left) && ValidInset(value.Top) && ValidInset(value.Right) && ValidInset(value.Bottom),
            options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);
    public Thickness TextViewportInsets { get => GetValue(TextViewportInsetsProperty); set => SetValue(TextViewportInsetsProperty, value); }
    private Command? _clearCommand, _revealCommand;
    private bool _clearAvailable, _revealAvailable;
    public bool CanClear => !IsDisposed && IsVisible && IsInputEnabled && !IsReadOnly && _composition.Length == 0 && Text.Length > 0;
    public ICommand ClearCommand
    {
        get { if (_clearCommand is null) { _clearAvailable = CanClear; _clearCommand = new Command(() => { if (Clear()) Focus(); }, () => CanClear); } return _clearCommand; }
    }
    public ICommand TogglePasswordVisibilityCommand
    {
        get { if (_revealCommand is null) { _revealAvailable = CanTogglePasswordVisibility; _revealCommand = new Command(() => { if (CanTogglePasswordVisibility) IsPasswordRevealed = !IsPasswordRevealed; }, () => CanTogglePasswordVisibility); } return _revealCommand; }
    }
    private bool CanTogglePasswordVisibility => !IsDisposed && IsVisible && IsInputEnabled && IsPassword && _composition.Length == 0;
    /// <summary>Clear as an ordinary undoable edit. Read-only, disabled and active-composition editors reject the action.</summary>
    public bool Clear() => CanClear && ReplaceSemanticTextRange(0, Text.Length, string.Empty);
    private void RefreshActionCommands()
    {
        if (_clearCommand is not null && _clearAvailable != CanClear)
        { _clearAvailable = CanClear; _clearCommand.RaiseCanExecuteChanged(); }
        if (_revealCommand is not null && _revealAvailable != CanTogglePasswordVisibility)
        { _revealAvailable = CanTogglePasswordVisibility; _revealCommand.RaiseCanExecuteChanged(); }
    }
}
