using Foundation;
using CoreGraphics;
using UIKit;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using System.Globalization;
namespace MicroSugar.Mxui.iOS.Rendering;
public sealed partial class IOSRenderSurfaceHost
{
    private class SemanticPatternElement : SemanticElement
    {
        protected readonly IOSRenderSurfaceHost _owner; protected readonly int _id;
        private DrawingSemanticExpansionState? _expansion; private bool _selected, _enabled, _virtual;
        public SemanticPatternElement(IOSRenderSurfaceHost owner, int id) : base(owner) { _owner = owner; _id = id; }
        private DrawingSemanticNode Node => _owner._semantics.TryGetNode(_id, out var node) ? node : default;
        [Export("accessibilityActivate")]
        public bool Activate() => Node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded && Node.SelectionOwnerId == 0
            ? _owner._semantics.SetExpanded(_id, Node.ExpansionState != DrawingSemanticExpansionState.Expanded) : _owner._semantics.Invoke(_id);
        [Export("accessibilityIncrement")]
        public void Increment() => _owner._semantics.AdjustRangeValue(_id, 1);
        [Export("accessibilityDecrement")]
        public void Decrement() => _owner._semantics.AdjustRangeValue(_id, -1);
        public override string? AccessibilityValue {
            get => Node.ValueState is { } scalar ? scalar.Value : Node.RangeState is { } range ? range.IsIndeterminate ? "Indeterminate" : range.HasValue ? range.Value.ToString(CultureInfo.CurrentCulture) : null :
                Node.ExpansionState is DrawingSemanticExpansionState.Expanded ? "Expanded" : Node.ExpansionState is DrawingSemanticExpansionState.Collapsed ? "Collapsed" : null;
            set { if (Node.ValueState.HasValue) { if (value is not null) _owner._semantics.SetValue(_id, value); }
                else if (Node.RangeState.HasValue && double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number)) _owner._semantics.SetRangeValue(_id, number); }
        }
        public void RefreshActions(DrawingSemanticNode node)
        {
            if (_expansion == node.ExpansionState && _selected == node.IsSelected && _enabled == node.IsEnabled && _virtual == node.IsVirtual) return;
            foreach (var action in AccessibilityCustomActions ?? []) action.Dispose();
            _expansion = node.ExpansionState; _selected = node.IsSelected; _enabled = node.IsEnabled; _virtual = node.IsVirtual;
            var actions = new List<UIAccessibilityCustomAction>();
            if (node.IsEnabled && node.IsVirtual)
                actions.Add(new UIAccessibilityCustomAction("Show on screen", (Func<UIAccessibilityCustomAction, bool>)(_ => _owner._semantics.Realize(_id))));
            if(node.IsEnabled && node.Role==DrawingSemanticRole.ScrollViewer) {
                actions.Add(new UIAccessibilityCustomAction("Scroll forward",(Func<UIAccessibilityCustomAction,bool>)(_=>_owner._semantics.Scroll(_id,DrawingSemanticScrollAmount.None,DrawingSemanticScrollAmount.LargeIncrement))));
                actions.Add(new UIAccessibilityCustomAction("Scroll backward",(Func<UIAccessibilityCustomAction,bool>)(_=>_owner._semantics.Scroll(_id,DrawingSemanticScrollAmount.None,DrawingSemanticScrollAmount.LargeDecrement))));
            }
            if (node.IsEnabled && node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded) {
                var expand = node.ExpansionState == DrawingSemanticExpansionState.Collapsed;
                actions.Add(new UIAccessibilityCustomAction(expand ? "Expand" : "Collapse", (Func<UIAccessibilityCustomAction, bool>)(_ => _owner._semantics.SetExpanded(_id, expand))));
            }
            if (node.IsEnabled && node.SelectionOwnerId > 0) {
                actions.Add(new UIAccessibilityCustomAction("Select", (Func<UIAccessibilityCustomAction, bool>)(_ => _owner._semantics.SelectItem(_id, true))));
                if (node.IsSelected) actions.Add(new UIAccessibilityCustomAction("Deselect", (Func<UIAccessibilityCustomAction, bool>)(_ => _owner._semantics.SelectItem(_id, false))));
            }
            AccessibilityCustomActions = actions.ToArray();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { foreach (var action in AccessibilityCustomActions ?? []) action.Dispose(); AccessibilityCustomActions = null; }
            base.Dispose(disposing);
        }
    }
    private class SemanticContainerElement : SemanticPatternElement, IUIAccessibilityContainer
    {
        // VoiceOver does not descend into an element which is itself an accessibility element.
        // Keep the group's own actions on a separate first child, followed by logical items.
        protected readonly IOSRenderSurfaceHost owner;
        protected readonly int id;
        private readonly SemanticPatternElement _header;
        public SemanticContainerElement(IOSRenderSurfaceHost owner, int id) : base(owner, id)
        { this.owner = owner; this.id = id; _header = new(owner, id); }
        internal void RefreshHeader(DrawingSemanticNode node)
        {
            _header.SemanticId = id; _header.IsAccessibilityElement = true;
            _header.AccessibilityContainer = this;
            _header.AccessibilityLabel = AccessibilityLabel; _header.AccessibilityTraits = AccessibilityTraits;
            _header.AccessibilityHint = AccessibilityHint;
            _header.AccessibilityFrameInContainerSpace = new CGRect(0, 0, node.Bounds.Width, node.Bounds.Height);
            _header.RefreshActions(node);
        }
        [Export("accessibilityElementCount")]
        public nint AccessibilityElementCount() => owner._disposed || !owner._semantics.TryGetNode(id, out _) ? 0 : 1 + owner._semantics.GetPresentedChildCount(id);
        [Export("accessibilityElementAtIndex:")]
        public NSObject GetAccessibilityElementAt(nint index) => (owner._disposed || index < 0 || index > int.MaxValue ? null
            : index == 0 && owner._semantics.TryGetNode(id, out _) ? _header
                : owner.GetSemanticElement(owner._semantics.GetPresentedChild(id, (int)index - 1)))!;
        [Export("indexOfAccessibilityElement:")]
        public nint GetIndexOfAccessibilityElement(NSObject element)
        {
            if (owner._disposed || !owner._semantics.TryGetNode(id, out _)) return -1;
            if (ReferenceEquals(element, _header)) return 0;
            var index = element is SemanticElement peer ? owner._semantics.GetPresentedChildIndex(id, peer.SemanticId) : -1;
            return index < 0 ? -1 : index + 1;
        }
        protected override void Dispose(bool disposing) { if (disposing) _header.Dispose(); base.Dispose(disposing); }
    }
    // UIKit keeps row/column counts separate from the presented child tree. A
    // cell is realized only for an explicit native data-table lookup.
    private sealed class SemanticTableElement : SemanticContainerElement, IUIAccessibilityContainerDataTable
    {
        public SemanticTableElement(IOSRenderSurfaceHost owner, int id) : base(owner, id) { }
        [Export("accessibilityContainerType")]
        public UIAccessibilityContainerType AccessibilityContainerType => UIAccessibilityContainerType.DataTable;
        [Export("accessibilityRowCount")]
        public nuint AccessibilityRowCount => owner._semantics.TryGetNode(id, out var node) ? (nuint)Math.Max(0, node.RowCount) : 0;
        [Export("accessibilityColumnCount")]
        public nuint AccessibilityColumnCount => owner._semantics.TryGetNode(id, out var node) ? (nuint)Math.Max(0, node.ColumnCount) : 0;
        [Export("accessibilityDataTableCellElementForRow:column:")]
        public NSObject? GetAccessibilityDataTableCellElement(nuint row, nuint column)
            => owner._disposed || row > int.MaxValue || column > int.MaxValue ? null :
                owner.GetSemanticElement(owner._semantics.GetTableCell(id, (int)row, (int)column));
    }

    private sealed class SemanticTableCellElement : SemanticPatternElement, IUIAccessibilityContainerDataTableCell
    {
        public SemanticTableCellElement(IOSRenderSurfaceHost owner, int id) : base(owner, id) { }
        [Export("accessibilityRowRange")]
        public NSRange GetAccessibilityRowRange() => _owner._semantics.TryGetNode(_id, out var node)
            ? new NSRange(node.RowIndex, node.RowSpan) : new NSRange(NSRange.NotFound, 0);
        [Export("accessibilityColumnRange")]
        public NSRange GetAccessibilityColumnRange() => _owner._semantics.TryGetNode(_id, out var node)
            ? new NSRange(node.ColumnIndex, node.ColumnSpan) : new NSRange(NSRange.NotFound, 0);
    }

}
