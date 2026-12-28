namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML SelectableTextBlock: a <see cref="DrawingTextBlock"/> whose text is selectable by default
/// (IsSelectable = true). Selection, copy, handles and themes are the text block's own.
/// </summary>
public class DrawingSelectableTextBlock : DrawingTextBlock
{
    static DrawingSelectableTextBlock() => IsSelectableProperty.OverrideMetadata<DrawingSelectableTextBlock, bool>(true);
    // A metadata default does not run the IsSelectable change callback: apply focusability, cursor and selection input here.
    public DrawingSelectableTextBlock() => ApplySelectionMode();
}
