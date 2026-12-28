using AppKit;
using Foundation;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.macOS.Rendering;
public sealed partial class MacOSRenderSurfaceHost
{
    private sealed class SemanticPatternElement : SemanticElement
    {
        private readonly MacOSRenderSurfaceHost _owner; private readonly int _id;
        public SemanticPatternElement(MacOSRenderSurfaceHost owner, int id) { _owner = owner; _id = id; }
        private DrawingSemanticNode Node => _owner._semantics.TryGetNode(_id, out var node) ? node : default;
        public override bool IsAccessibilitySelectorAllowed(ObjCRuntime.Selector selector)
            => selector.Name == "setAccessibilityValue:" && Node.ValueState is { } scalar
                ? Node.IsEnabled && !scalar.IsReadOnly : base.IsAccessibilitySelectorAllowed(selector);
        [Export("accessibilityPerformPress")]
        public bool Press() => Node.ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded && Node.SelectionOwnerId == 0
            ? _owner._semantics.SetExpanded(_id, Node.ExpansionState != DrawingSemanticExpansionState.Expanded) : _owner._semantics.Invoke(_id);
        public override bool AccessibilityPerformIncrement() => _owner._semantics.AdjustRangeValue(_id, 1);
        public override bool AccessibilityPerformDecrement() => _owner._semantics.AdjustRangeValue(_id, -1);
        [Export("accessibilityPerformScrollDown")]
        public bool ScrollDown()=>_owner._semantics.Scroll(_id,DrawingSemanticScrollAmount.None,DrawingSemanticScrollAmount.LargeIncrement);
        [Export("accessibilityPerformScrollUp")]
        public bool ScrollUp()=>_owner._semantics.Scroll(_id,DrawingSemanticScrollAmount.None,DrawingSemanticScrollAmount.LargeDecrement);
        [Export("accessibilityPerformScrollLeft")]
        public bool ScrollLeft()=>_owner._semantics.Scroll(_id,DrawingSemanticScrollAmount.LargeDecrement,DrawingSemanticScrollAmount.None);
        [Export("accessibilityPerformScrollRight")]
        public bool ScrollRight()=>_owner._semantics.Scroll(_id,DrawingSemanticScrollAmount.LargeIncrement,DrawingSemanticScrollAmount.None);
        private NSObject? SelectedElement(int id) {
            if(!_owner._semantics.TryGetNode(id,out var node))return null;
            if(!_owner._semanticElements.TryGetValue(id,out var element)) {
                element=new SemanticPatternElement(_owner,id){AccessibilityRole=NSAccessibilityRoles.RowRole,AccessibilityLabel=node.Name};
                _owner._semanticElements.Add(id,element);
            }
            return element;
        }
        public override nint AccessibilityDisclosureLevel { get => Math.Max(0, (Node.HierarchyState?.Level ?? 1) - 1); set { } }
        public override nint AccessibilityIndex { get => Node.ItemIndex; set { } }
        public override bool AccessibilityExpanded { get => Node.ExpansionState == DrawingSemanticExpansionState.Expanded; set => _owner._semantics.SetExpanded(_id, value); }
        public override bool AccessibilitySelected { get => Node.IsSelected; set => _owner._semantics.SelectItem(_id, value, _owner._semantics.TryGetNode(Node.SelectionOwnerId, out var selection) && selection.CanSelectMultiple); }
        public override NSObject? AccessibilityValue {
            get => Node.ValueState is { } scalar ? new NSString(scalar.Value) : Node.RangeState is { HasValue: true, IsIndeterminate: false } range ? new NSNumber(range.Value) : Node.SelectionOwnerId > 0 ? new NSNumber(Node.IsSelected) : null;
            set { if (Node.ValueState.HasValue && value is NSString text) _owner._semantics.SetValue(_id, text.ToString());
                else if (Node.RangeState.HasValue && value is NSNumber number) _owner._semantics.SetRangeValue(_id, number.DoubleValue); }
        }
        public override NSObject? AccessibilityMinValue { get => Node.RangeState is { } range ? new NSNumber(range.Minimum) : null; set { } }
        public override NSObject? AccessibilityMaxValue { get => Node.RangeState is { } range ? new NSNumber(range.Maximum) : null; set { } }
        public override NSObject[]? AccessibilitySelectedChildren {
            get => _owner._semantics.GetSelection(_id).Select(SelectedElement).Where(element=>element is not null).Cast<NSObject>().ToArray();
            set {
                if (value is null || !Node.HasSelection) return;
                if (value.Any(element => element is not SemanticPatternElement item || !ReferenceEquals(item._owner, _owner) || item.Node.SelectionOwnerId != _id)) return;
                var ids = value.Cast<SemanticPatternElement>().Select(item => item._id).Distinct().ToArray();
                if (!Node.CanSelectMultiple && ids.Length > 1 || Node.IsSelectionRequired && ids.Length == 0) return;
                var previous = _owner._semantics.GetSelection(_id);
                // Select replacements before removing the old selection: AlwaysSelected
                // must never pass through an empty set when replacing a multi-selection.
                foreach (var id in ids) if (!_owner._semantics.SelectItem(id, true, Node.CanSelectMultiple)) return;
                foreach (var id in previous.Except(ids)) _owner._semantics.SelectItem(id, false);
            }
        }
    }
}
