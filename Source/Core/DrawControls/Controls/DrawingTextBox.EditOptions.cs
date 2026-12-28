using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox
{
    public static readonly BindableProperty<DrawingTextBox, bool> IsPasswordProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsPassword), false,
            propertyChanged: static (box, _, _) => box.PasswordPolicyChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, bool> IsPasswordRevealedProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsPasswordRevealed), false,
            propertyChanged: static (box, _, _) => box.PasswordPolicyChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, char> PasswordCharProperty =
        BindableProperty<DrawingTextBox, char>.Create(nameof(PasswordChar), '\u2022',
            validateValue: static (_, value) => !char.IsControl(value) && !char.IsSurrogate(value),
            propertyChanged: static (box, _, _) => box.PasswordPolicyChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, bool> UndoGroupingEnabledProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(UndoGroupingEnabled), false,
            propertyChanged: static (box, _, _) => box._history.BreakGroup());
    public static readonly BindableProperty<DrawingTextBox, double> UndoGroupingIntervalProperty =
        BindableProperty<DrawingTextBox, double>.Create(nameof(UndoGroupingInterval), 1000d,
            validateValue: static (_, value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value),
            propertyChanged: static (box, _, _) => box._history.BreakGroup());
    public bool IsPassword { get => GetValue(IsPasswordProperty); set => SetValue(IsPasswordProperty, value); }
    public bool IsPasswordRevealed { get => GetValue(IsPasswordRevealedProperty); set => SetValue(IsPasswordRevealedProperty, value); }
    public char PasswordChar { get => GetValue(PasswordCharProperty); set => SetValue(PasswordCharProperty, value); }
    public bool UndoGroupingEnabled { get => GetValue(UndoGroupingEnabledProperty); set => SetValue(UndoGroupingEnabledProperty, value); }
    public double UndoGroupingInterval { get => GetValue(UndoGroupingIntervalProperty); set => SetValue(UndoGroupingIntervalProperty, value); }
    private void PasswordPolicyChanged()
    {
        if (IsPassword) SetRichSnapshot(null);
        _history.Clear(); _editingVersion++; _composition = string.Empty;
        OnReleaseDrawingResources(); InvalidateVisual();
    }
    // Preserve UTF-16 offsets used by the editing service. No secret is sent to the rendering backend while masked.
    private string MaskText(string text) => new(text.Select(character => character is '\r' or '\n' ? character : PasswordChar).ToArray());
    private string DisplayText(string text) => IsPassword && !IsPasswordRevealed ? MaskText(text) : HidesPrompts ? _edit.Mask!.HidePrompts(text) : text;
    private TextEditKind Group(TextEditKind kind) => UndoGroupingEnabled ? kind : TextEditKind.Transaction;
    public bool SetMaskedSemanticText(string value, int? caret = null)
    {
        ResolvePendingInput();
        if (!IsPassword) return SetSemanticText(value);
        if (value is null || IsDisposed || !IsVisible || !IsInputEnabled || IsReadOnly || _composition.Length != 0) return false;
        var old = MaskText(Text); var prefix = 0;
        if (value.Length != old.Length && value.All(character => character == PasswordChar))
        {
            // Mask characters cannot identify an edited range. Native proxies must report the post-edit caret.
            if (caret is not int position || position < 0 || position > value.Length || value.Length > old.Length) return false;
            prefix = position;
            var removed = old.Length - value.Length;
            var beforeDelete = CaptureEditSnapshot();
            _edit.Select(SnapVisualBoundary(Text, prefix), SnapVisualBoundaryForward(Text, prefix + removed));
            CommitEdit(_edit.ReplaceSelection(string.Empty), beforeDelete); return true;
        }
        while (prefix < Math.Min(old.Length, value.Length) && old[prefix] == value[prefix]) prefix++;
        var suffix = 0;
        while (suffix < old.Length - prefix && suffix < value.Length - prefix && old[old.Length - suffix - 1] == value[value.Length - suffix - 1]) suffix++;
        if (prefix == old.Length && prefix == value.Length) return true;
        var before = CaptureEditSnapshot();
        var start = SnapVisualBoundary(Text, prefix); var end = SnapVisualBoundaryForward(Text, old.Length - suffix);
        _edit.Select(start, end);
        CommitEdit(_edit.ReplaceSelection(value.Substring(prefix, value.Length - prefix - suffix)), before);
        return true;
    }
}
