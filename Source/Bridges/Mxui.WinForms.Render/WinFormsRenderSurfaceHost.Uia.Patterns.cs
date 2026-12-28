using System.Windows.Automation;
using System.Windows.Automation.Provider;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost
{
    private sealed partial class DrawingUiaRoot
    {
        private void RefreshPatternEvents(DrawingSemanticNode node, DrawingSemanticNode old)
        {
            if (Nullable.Equals(node.RangeState, old.RangeState) && Nullable.Equals(node.ValueState, old.ValueState) && node.ExpansionState == old.ExpansionState && node.IsSelected == old.IsSelected && node.IsFocused == old.IsFocused) return;
            var element = Element(node.Id);
            void Changed(AutomationProperty property, object? before, object? after) {
                if (!Equals(before, after)) TryNotify(() => AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(element, new AutomationPropertyChangedEventArgs(property, before, after)));
            }
            Changed(AutomationElementIdentifiers.HasKeyboardFocusProperty, old.IsFocused, node.IsFocused);
            if (node.ValueState is { } value && old.ValueState is { } previousValue) {
                Changed(ValuePatternIdentifiers.ValueProperty, previousValue.Value, value.Value);
                Changed(ValuePatternIdentifiers.IsReadOnlyProperty, previousValue.IsReadOnly, value.IsReadOnly);
            }
            if (node.RangeState is { } range && old.RangeState is { } previous) {
                Changed(RangeValuePatternIdentifiers.ValueProperty, previous.HasValue && !previous.IsIndeterminate ? previous.Value : double.NaN, range.HasValue && !range.IsIndeterminate ? range.Value : double.NaN);
                Changed(RangeValuePatternIdentifiers.MinimumProperty, previous.Minimum, range.Minimum);
                Changed(RangeValuePatternIdentifiers.MaximumProperty, previous.Maximum, range.Maximum);
                Changed(RangeValuePatternIdentifiers.IsReadOnlyProperty, previous.IsReadOnly, range.IsReadOnly);
                Changed(RangeValuePatternIdentifiers.SmallChangeProperty, previous.SmallChange, range.SmallChange);
                Changed(RangeValuePatternIdentifiers.LargeChangeProperty, previous.LargeChange, range.LargeChange);
            }
            if (node.ExpansionState.HasValue) Changed(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, Native(old.ExpansionState), Native(node.ExpansionState));
            if ((node.SelectionOwnerId > 0 || node.TableId > 0 && node.RowIndex >= 0) && old.IsSelected != node.IsSelected) {
                Changed(SelectionItemPatternIdentifiers.IsSelectedProperty, old.IsSelected, node.IsSelected);
                var multiple = node.SelectionOwnerId > 0 && Semantics.TryGetNode(node.SelectionOwnerId, out var owner) && owner.CanSelectMultiple && Semantics.GetSelectedIndexes(owner.Id).Count > 1;
                var ev = node.IsSelected ? (multiple ? SelectionItemPatternIdentifiers.ElementAddedToSelectionEvent : SelectionItemPatternIdentifiers.ElementSelectedEvent) : SelectionItemPatternIdentifiers.ElementRemovedFromSelectionEvent;
                TryNotify(() => AutomationInteropProvider.RaiseAutomationEvent(ev, element, new AutomationEventArgs(ev)));
            }
        }
        private static ExpandCollapseState Native(DrawingSemanticExpansionState? state) => state switch {
            DrawingSemanticExpansionState.Expanded => ExpandCollapseState.Expanded, DrawingSemanticExpansionState.Collapsed => ExpandCollapseState.Collapsed, _ => ExpandCollapseState.LeafNode };
    }
    private sealed partial class DrawingUiaElement
    {
        private DrawingSemanticScrollState ScrollState => _root.OnUi(() => Semantics.TryGetScrollState(_id, out var state) ? state : throw new InvalidOperationException("Scroll container is unavailable."));
        public double HorizontalScrollPercent => ScrollState.HorizontalPercent;
        public double VerticalScrollPercent => ScrollState.VerticalPercent;
        public double HorizontalViewSize => ScrollState.HorizontalViewSize;
        public double VerticalViewSize => ScrollState.VerticalViewSize;
        public bool HorizontallyScrollable => ScrollState.HorizontallyScrollable;
        public bool VerticallyScrollable => ScrollState.VerticallyScrollable;
        private static DrawingSemanticScrollAmount ScrollAmountOf(ScrollAmount value) => value switch {
            ScrollAmount.NoAmount => DrawingSemanticScrollAmount.None, ScrollAmount.SmallDecrement => DrawingSemanticScrollAmount.SmallDecrement,
            ScrollAmount.SmallIncrement => DrawingSemanticScrollAmount.SmallIncrement, ScrollAmount.LargeDecrement => DrawingSemanticScrollAmount.LargeDecrement,
            ScrollAmount.LargeIncrement => DrawingSemanticScrollAmount.LargeIncrement, _ => (DrawingSemanticScrollAmount)(-1) };
        public void Scroll(ScrollAmount horizontalAmount, ScrollAmount verticalAmount) { if (!_root.OnUi(() => Semantics.Scroll(_id, ScrollAmountOf(horizontalAmount), ScrollAmountOf(verticalAmount)))) throw new InvalidOperationException("Scroll is unavailable."); }
        public void SetScrollPercent(double horizontalPercent, double verticalPercent) { if (!_root.OnUi(() => Semantics.SetScrollPercent(_id, horizontalPercent, verticalPercent))) throw new InvalidOperationException("Invalid or unavailable scroll axis."); }
        public IRawElementProviderSimple? FindItemByProperty(IRawElementProviderSimple startAfter, int propertyId, object value) => _root.OnUi(() => {
            if (startAfter is not null && (startAfter is not DrawingUiaElement previous || !ReferenceEquals(previous._root, _root))) throw new ArgumentException("Foreign starting provider.", nameof(startAfter));
            string? name = null; bool? selected = null;
            if (propertyId == AutomationElementIdentifiers.NameProperty.Id && value is string text) name = text;
            else if (propertyId == SelectionItemPatternIdentifiers.IsSelectedProperty.Id && value is bool state) selected = state;
            else if (propertyId != 0) throw new ArgumentException("Unsupported item property.", nameof(propertyId));
            var id = Semantics.FindItem(_id, (startAfter as DrawingUiaElement)?._id ?? 0, name, selected);
            return id > 0 ? _root.Element(id) : null;
        });
        public void Realize() { if (!_root.OnUi(() => Semantics.Realize(_id))) throw new InvalidOperationException("Logical item is unavailable."); }
        private DrawingSemanticRangeState Range => _root.OnUi(() => TryNode(out var node) && node.RangeState is { } range
            ? range : throw new InvalidOperationException("Range is unavailable."));
        double IRangeValueProvider.Value => Range.HasValue && !Range.IsIndeterminate ? Range.Value : double.NaN;
        bool IRangeValueProvider.IsReadOnly => Range.IsReadOnly;
        public double Minimum => Range.Minimum;
        public double Maximum => Range.Maximum;
        public double SmallChange => Range.SmallChange;
        public double LargeChange => Range.LargeChange;
        void IRangeValueProvider.SetValue(double value)
        { if (!_root.OnUi(() => Semantics.SetRangeValue(_id, value))) throw new InvalidOperationException("Range is read-only, disabled or the value is invalid."); }
        public bool CanSelectMultiple => _root.OnUi(() => TryNode(out var node) && node.CanSelectMultiple);
        public bool IsSelectionRequired => _root.OnUi(() => TryNode(out var node) && node.IsSelectionRequired);
        IRawElementProviderSimple[] ISelectionProvider.GetSelection() => _root.OnUi(() => Semantics.GetSelection(_id).Select(id => (IRawElementProviderSimple)_root.Element(id)).ToArray());
        public ExpandCollapseState ExpandCollapseState => _root.OnUi(() => TryNode(out var node) ? node.ExpansionState switch
        { DrawingSemanticExpansionState.Expanded => ExpandCollapseState.Expanded,
          DrawingSemanticExpansionState.Collapsed => ExpandCollapseState.Collapsed, _ => ExpandCollapseState.LeafNode } : ExpandCollapseState.LeafNode);
        public void Expand() => ChangeExpanded(true);
        public void Collapse() => ChangeExpanded(false);
        private void ChangeExpanded(bool value)
        { if (!_root.OnUi(() => Semantics.SetExpanded(_id, value))) throw new InvalidOperationException("Disclosure is disabled or a leaf."); }
    }
}
