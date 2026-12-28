using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Provider;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.WinUI.Rendering;

public sealed partial class WinUIRenderSurfaceHost
{
    private static Microsoft.UI.Xaml.Automation.ExpandCollapseState NativeExpansion(DrawingSemanticExpansionState? state) => state switch {
        DrawingSemanticExpansionState.Expanded => Microsoft.UI.Xaml.Automation.ExpandCollapseState.Expanded,
        DrawingSemanticExpansionState.Collapsed => Microsoft.UI.Xaml.Automation.ExpandCollapseState.Collapsed,
        _ => Microsoft.UI.Xaml.Automation.ExpandCollapseState.LeafNode };
    private sealed partial class SemanticPeer
    {
        private DrawingSemanticScrollState ScrollState => Proxy.Owner._semantics.TryGetScrollState(Proxy.Id, out var state) ? state : throw new InvalidOperationException("Scroll container is unavailable.");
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
        public void Scroll(ScrollAmount horizontalAmount, ScrollAmount verticalAmount) { if (!Proxy.Owner._semantics.Scroll(Proxy.Id, ScrollAmountOf(horizontalAmount), ScrollAmountOf(verticalAmount))) throw new InvalidOperationException("Scroll is unavailable."); }
        public void SetScrollPercent(double horizontalPercent, double verticalPercent) { if (!Proxy.Owner._semantics.SetScrollPercent(Proxy.Id, horizontalPercent, verticalPercent)) throw new InvalidOperationException("Invalid or unavailable scroll axis."); }
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IRawElementProviderSimple, ProviderIdentity> _itemProviders = new();
        private sealed class ProviderIdentity(int id) { internal int Id = id; }
        public IRawElementProviderSimple? FindItemByProperty(IRawElementProviderSimple startAfter, AutomationProperty property, object value)
        {
            var after = 0;
            if (startAfter is not null && !_itemProviders.TryGetValue(startAfter, out var previous)) throw new ArgumentException("Foreign starting provider.", nameof(startAfter));
            if (startAfter is not null) after = _itemProviders.GetValue(startAfter, _ => throw new InvalidOperationException()).Id;
            string? name = null; bool? selected = null;
            if (property == AutomationElementIdentifiers.NameProperty && value is string text) name = text;
            else if (property == SelectionItemPatternIdentifiers.IsSelectedProperty && value is bool state) selected = state;
            else if (property is not null) throw new ArgumentException("Unsupported item property.", nameof(property));
            var id = Proxy.Owner._semantics.FindItem(Proxy.Id, after, name, selected);
            if (id <= 0) return null;
            var result = Provider(id); _itemProviders.GetValue(result, _ => new(id)); return result;
        }
        public void Realize() { if (!Proxy.Owner._semantics.Realize(Proxy.Id)) throw new InvalidOperationException("Logical item is unavailable."); }
        private DrawingSemanticRangeState Range => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && node.RangeState is { } range
            ? range : throw new InvalidOperationException("Range is unavailable.");
        double IRangeValueProvider.Value => Range.HasValue && !Range.IsIndeterminate ? Range.Value : double.NaN;
        bool IRangeValueProvider.IsReadOnly => Range.IsReadOnly;
        public double Minimum => Range.Minimum;
        public double Maximum => Range.Maximum;
        public double SmallChange => Range.SmallChange;
        public double LargeChange => Range.LargeChange;
        void IRangeValueProvider.SetValue(double value)
        { if (!Proxy.Owner._semantics.SetRangeValue(Proxy.Id, value)) throw new InvalidOperationException("Invalid or read-only range value."); }
        public bool CanSelectMultiple => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && node.CanSelectMultiple;
        public bool IsSelectionRequired => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) && node.IsSelectionRequired;
        IRawElementProviderSimple[] ISelectionProvider.GetSelection() => Proxy.Owner._semantics.GetSelection(Proxy.Id).Select(Provider).ToArray();
        public ExpandCollapseState ExpandCollapseState => Proxy.Owner._semantics.TryGetNode(Proxy.Id, out var node) ? node.ExpansionState switch
        { DrawingSemanticExpansionState.Expanded => ExpandCollapseState.Expanded,
          DrawingSemanticExpansionState.Collapsed => ExpandCollapseState.Collapsed, _ => ExpandCollapseState.LeafNode } : ExpandCollapseState.LeafNode;
        public void Expand() => ChangeExpanded(true);
        public void Collapse() => ChangeExpanded(false);
        private void ChangeExpanded(bool value)
        { if (!Proxy.Owner._semantics.SetExpanded(Proxy.Id, value)) throw new InvalidOperationException("Disclosure is unavailable."); }
    }
}
