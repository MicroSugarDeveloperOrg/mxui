using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>The selection policy for one user gesture. MoveCurrent moves the keyboard cursor only.</summary>
public enum DrawingSelectionAction { Replace, Toggle, Extend, AppendRange, SelectAll, MoveCurrent }

/// <summary>A proposed selection. The target is an occurrence, not just an item value.
/// Cancel suppresses the default, Handled indicates the application already applied its own policy.</summary>
public sealed class DrawingSelectionRequestedEventArgs : InteractionRequestEventArgs
{
    internal DrawingSelectionRequestedEventArgs(DrawingSelectionAction action, ModifierKeys modifiers,
        object? item, int index, int anchorIndex = -1, int columnIndex = -1) : base(modifiers)
    {
        Action = action;
        Item = item;
        Index = index;
        AnchorIndex = anchorIndex;
        ColumnIndex = columnIndex;
    }

    public DrawingSelectionAction Action { get; set; }
    public object? Item { get; }
    /// <summary>Zero-based occurrence, or -1 for an untargeted action.</summary>
    public int Index { get; }
    public int AnchorIndex { get; }
    public int ColumnIndex { get; }

    internal static DrawingSelectionAction FromModifiers(ModifierKeys modifiers)
        => (modifiers & ModifierKeys.Shift) != 0
            ? modifiers.HasPrimary() ? DrawingSelectionAction.AppendRange : DrawingSelectionAction.Extend
            : modifiers.HasPrimary() ? DrawingSelectionAction.Toggle : DrawingSelectionAction.Replace;
}
