using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ComboBox.SelectionBoxItemTemplate: the template of the closed selection box (ItemTemplate when null).
public partial class DrawingComboBox
{
    public static readonly BindableProperty<DrawingComboBox, IDrawingDataTemplate?> SelectionBoxItemTemplateProperty =
        BindableProperty<DrawingComboBox, IDrawingDataTemplate?>.Create(nameof(SelectionBoxItemTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Template for the selected item in the closed box; null uses ItemTemplate.</summary>
    public IDrawingDataTemplate? SelectionBoxItemTemplate { get => GetValue(SelectionBoxItemTemplateProperty); set => SetValue(SelectionBoxItemTemplateProperty, value); }
}

// Standard AutoCompleteBox.CaretIndex and ClearSelectionOnLostFocus, forwarded to the editable text box part.
public partial class DrawingAutoCompleteBox
{
    public static readonly BindableProperty<DrawingAutoCompleteBox, bool> ClearSelectionOnLostFocusProperty =
        BindableProperty<DrawingAutoCompleteBox, bool>.Create(nameof(ClearSelectionOnLostFocus), true, propertyChanged: static (box, _, _) => box.ForwardEditorOptions());
    /// <summary>Text selection collapses when the editor loses focus (standard default true).</summary>
    public bool ClearSelectionOnLostFocus { get => GetValue(ClearSelectionOnLostFocusProperty); set => SetValue(ClearSelectionOnLostFocusProperty, value); }
    /// <summary>Caret position in the editor (0 without an editor).</summary>
    public int CaretIndex
    {
        get => EditorTextBox?.CaretIndex ?? 0;
        set { if (EditorTextBox is { IsDisposed: false } editor) editor.CaretIndex = value; }
    }
    private void ForwardEditorOptions() { if (EditorTextBox is { IsDisposed: false } editor) editor.ClearSelectionOnLostFocus = ClearSelectionOnLostFocus; }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e) { base.OnApplyTemplate(e); ForwardEditorOptions(); AttachDropDownButton(e); }
}
