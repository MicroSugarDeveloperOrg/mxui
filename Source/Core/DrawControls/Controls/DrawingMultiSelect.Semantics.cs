namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingMultiSelect
{
    // SelectedIndex remains the keyboard highlight. Accessibility selection is
    // the committed value set, including when a row is recycled or unrealized.
    private sealed class MultiSelectList(DrawingMultiSelect owner) : DrawingListBox, IDrawingSemanticVirtualItemActions
    {
        public override Type StyleKey => typeof(DrawingListBox);
        private bool Live => !IsDisposed && !owner.IsDisposed && IsVisible && IsInputEnabled &&
            owner.IsInputEnabled && owner.IsDropDownOpen && owner.DropDownPopup.IsOpen;
        private DrawingMultiSelectOption? Option(int index) => index >= 0 && index < owner._candidates.Length ? owner._candidates[index] : null;
        public override bool SemanticCanSelectMultiple => true;
        public override bool SemanticIsSelectionRequired => false;
        public override IReadOnlyList<int> SemanticSelectedIndexes => owner._candidates.Select((item, index) => (item, index))
            .Where(pair => pair.item.IsSelected).Select(pair => pair.index).ToArray();
        internal override bool IsSemanticItemSelected(int index) => Option(index)?.IsSelected == true;
        internal override bool SelectSemanticIndex(int index, bool selected, bool add, bool reveal = true)
        {
            if (!Live || Option(index) is not { IsSelectable: true } option) return false;
            bool accepted;
            if (selected && !add)
            {
                // Explicit AT Select replaces the set; AddToSelection and
                // activation remain distinct. Merely focusing never selects.
                owner.SetValues(new[] { option.Value });
                accepted = owner._values.Count == 1 && Equals(owner._values[0], option.Value);
            }
            else accepted = option.IsSelected == selected || (selected ? owner.AddSelection(option.Value) : owner.RemoveSelection(option.Value));
            if (accepted) { if (reveal) ScrollIntoView(index); owner.FocusEditor(); }
            return accepted;
        }
        internal override bool InvokeSemanticItem(int index) => InvokeSemanticVirtualItem(index);
        public bool InvokeSemanticVirtualItem(int index)
        {
            if (!Live || Option(index) is not { IsSelectable: true } option) return false;
            var wasSelected = option.IsSelected;
            owner.CommitCandidate(option);
            return owner._values.Contains(option.Value) != wasSelected;
        }
        public bool FocusSemanticVirtualItem(int index)
        {
            if (!Live || Option(index) is not { IsSelectable: true }) return false;
            SelectedIndex = index; ScrollIntoView(index); return Focus();
        }
        public override bool SetSemanticSelectionAll(bool selected)
        {
            if (!Live) return false;
            if (!selected) { var cleared = !owner.HasSelection || owner.Clear(); if (cleared) owner.FocusEditor(); return cleared; }
            var values = owner._values.Concat(owner._candidates.Where(item => item.IsEnabled).Select(item => item.Value)).Distinct().ToArray();
            if (values.Length > owner.MaxSelectionCount) return false;
            owner.SetValues(values); owner.FocusEditor(); return true;
        }
    }
}
