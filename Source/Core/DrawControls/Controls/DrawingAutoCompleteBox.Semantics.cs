namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingComboBox
{
    // A suggestion's active cursor is independent of the committed source item.
    // The same actions serve DOM, UIA, ATK and mobile accessibility consumers.
    private sealed class AutoCompleteSuggestionList(DrawingComboBox owner) : DrawingListBox, IDrawingSemanticVirtualItemActions
    {
        public override Type StyleKey => typeof(DrawingListBox);
        private bool Live(int index) => !IsDisposed && !owner.IsDisposed && IsVisible && IsInputEnabled &&
            owner.IsInputEnabled && owner.IsEditable && owner.IsDropDownOpen && owner._popup.IsOpen &&
            index >= 0 && index < owner._dropdownSource.Count && IsItemEnabled(index);
        public bool FocusSemanticVirtualItem(int index)
        {
            if (!Live(index)) return false;
            SelectedIndex = index; ScrollIntoView(index); return owner._editor?.Focus() == true;
        }
        public bool InvokeSemanticVirtualItem(int index)
        {
            if (!Live(index)) return false;
            SelectedIndex = index; owner.CommitSuggestion();
            if (!owner.IsDisposed) owner._popup.Close();
            return true;
        }
        internal override bool InvokeSemanticItem(int index) => InvokeSemanticVirtualItem(index);
        internal override bool SelectSemanticIndex(int index, bool selected, bool add, bool reveal = true)
            // Android's Select action supplies add=true even for a single-select list.
            => selected ? InvokeSemanticVirtualItem(index) : false;
    }
}
