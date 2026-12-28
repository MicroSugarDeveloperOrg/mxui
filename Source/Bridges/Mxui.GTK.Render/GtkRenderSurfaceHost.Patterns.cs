using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK.Rendering;

using Atk = MicroSugar.Mxui.GTK.Native.Atk;
public sealed partial class GtkRenderSurfaceHost
{
    private sealed class SemanticSelectedTextAccessible : SemanticTextAccessible, Atk.ISelection
    {
        private readonly GtkRenderSurfaceHost _host; private readonly int _nodeId;
        public SemanticSelectedTextAccessible(GtkRenderSurfaceHost host, int id) : base(host, id) { _host = host; _nodeId = id; }
        public int SelectionCount => _host._semantics.GetSelection(_nodeId).Length;
        public Atk.Object RefSelection(int index)
        {
            var selected = _host._semantics.GetSelection(_nodeId);
            return index >= 0 && index < selected.Length && _host._semantics.TryGetNode(selected[index], out var node) ? _host.GetSemanticNode(node) : null!;
        }
        private int Child(int index) => _host._semantics.GetVirtualSelectionItem(_nodeId, index);
        public bool AddSelection(int index) => _host._semantics.SelectItem(Child(index), true);
        public bool IsChildSelected(int index) => _host._semantics.TryGetNode(Child(index), out var node) && node.IsSelected;
        bool Atk.ISelection.RemoveSelection(int index) => RemoveSelectedItem(index);
        private bool RemoveSelectedItem(int index)
        {
            var selected = _host._semantics.GetSelection(_nodeId);
            return index >= 0 && index < selected.Length && _host._semantics.SelectItem(selected[index], false);
        }
        public bool ClearSelection() => _host._semantics.SetSelectionAll(_nodeId, false);
        public bool SelectAllSelection() => false;
    }
    private sealed class SemanticRangeAccessible : SemanticNodeAccessible, Atk.IValue
    {
        private readonly GtkRenderSurfaceHost _host; private readonly int _nodeId;
        public SemanticRangeAccessible(GtkRenderSurfaceHost host, int id) : base(host, id) { _host = host; _nodeId = id; }
        private DrawingSemanticRangeState State => _host._semantics.TryGetNode(_nodeId, out var node) ? node.RangeState.GetValueOrDefault() : default;
        public double Current => State.HasValue && !State.IsIndeterminate ? State.Value : double.NaN;
        public double Minimum => State.Minimum;
        public double Maximum => State.Maximum;
        public double Increment => State.SmallChange;
        public bool SetCurrentValue(double value) => _host._semantics.SetRangeValue(_nodeId, value);
    }
    private sealed class SemanticSelectionAccessible : SemanticNodeAccessible, Atk.ISelection
    {
        private readonly GtkRenderSurfaceHost _host; private readonly int _nodeId;
        public SemanticSelectionAccessible(GtkRenderSurfaceHost host, int id) : base(host, id) { _host = host; _nodeId = id; }
        public void NotifySelectionChanged() { Native.AccessibleSignals.TryEmit(Handle, "selection-changed", Array.Empty<object>()); }
        public int SelectionCount => _host._semantics.GetSelection(_nodeId).Length;
        public Atk.Object RefSelection(int index)
        {
            var selected = _host._semantics.GetSelection(_nodeId);
            return index >= 0 && index < selected.Length && _host._semantics.TryGetNode(selected[index], out var node) ? _host.GetSemanticNode(node) : null!;
        }
        private int Child(int index) => _host._semantics.GetVirtualSelectionItem(_nodeId, index);
        public bool AddSelection(int index) => index >= 0 && _host._semantics.TryGetNode(_nodeId, out var owner) && _host._semantics.SelectItem(Child(index), true, owner.CanSelectMultiple);
        public bool IsChildSelected(int index) => index >= 0 && _host._semantics.TryGetNode(Child(index), out var node) && node.SelectionOwnerId == _nodeId && node.IsSelected;
        public bool RemoveSelection(int index)
        {
            var selected = _host._semantics.GetSelection(_nodeId);
            return index >= 0 && index < selected.Length && _host._semantics.SelectItem(selected[index], false);
        }
        public bool ClearSelection()
        {
            if (!_host._semantics.TryGetNode(_nodeId, out var node) || node.IsSelectionRequired) return false;
            return _host._semantics.SetSelectionAll(_nodeId, false);
        }
        public bool SelectAllSelection() => _host._semantics.SetSelectionAll(_nodeId, true);
    }
}
