using Gtk;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK4.Rendering;
public sealed partial class Gtk4RenderSurfaceHost
{
    private readonly Dictionary<int, (int Parent, int Next)> _semanticParents = new();
    private void UpdateSemanticHierarchy(IReadOnlyList<DrawingSemanticNode> nodes)
    {
        if (Gtk.Functions.GetMinorVersion() < 10) return;
        foreach (var group in nodes.GroupBy(node => node.ParentId)) {
            var next = 0;
            foreach (var node in group.Reverse()) {
                var relation = (Parent: node.ParentId, Next: next);
                if (!_semanticParents.TryGetValue(node.Id, out var old) || old != relation) {
                    var parent = node.ParentId > 0 && _semanticPeers.TryGetValue(node.ParentId, out var owner) ? owner : _semanticLayer;
                    var sibling = next > 0 && _semanticPeers.TryGetValue(next, out var peer) ? peer.Handle.DangerousGetHandle() : IntPtr.Zero;
                    Gtk.Internal.Accessible.SetAccessibleParent(_semanticPeers[node.Id].Handle.DangerousGetHandle(), parent.Handle.DangerousGetHandle(), sibling);
                    _semanticParents[node.Id] = relation;
                }
                next = node.Id;
            }
        }
    }
    private static void State(Widget peer, AccessibleState state, bool? current)
    {
        if (current is null) { Gtk.Internal.Accessible.ResetState(peer.Handle.DangerousGetHandle(), state); return; }
        using var value = new GObject.Value(); Gtk.Functions.AccessibleStateInitValue(state, value);
        // Expanded and Selected use an optional boolean (G_TYPE_INT), unlike Disabled.
        if (state is AccessibleState.Expanded or AccessibleState.Selected) value.SetInt(current == true ? 1 : 0);
        else value.SetBoolean(current == true);
        using var values = GObject.Internal.ValueArray2OwnedHandle.Create([value]);
        Gtk.Internal.Accessible.UpdateState(peer.Handle.DangerousGetHandle(), 1, [state], values);
    }
    private static void Property(Widget peer, AccessibleProperty property, GObject.Value value)
    {
        using var values = GObject.Internal.ValueArray2OwnedHandle.Create([value]);
        Gtk.Internal.Accessible.UpdateProperty(peer.Handle.DangerousGetHandle(), 1, [property], values);
    }
    private static void UpdateSemanticPatterns(Widget peer, DrawingSemanticNode node)
    {
        if (peer is Gtk.Expander disclosure) { disclosure.SetLabel(node.Name); disclosure.SetExpanded(node.ExpansionState == DrawingSemanticExpansionState.Expanded); }
        using var label = new GObject.Value(node.Name); Property(peer, AccessibleProperty.Label, label);
        // Standard AutomationProperties: description (help), key shortcuts, role description (item type), required.
        using (var description = new GObject.Value(node.Automation?.HelpText ?? string.Empty)) Property(peer, AccessibleProperty.Description, description);
        using (var shortcuts = new GObject.Value(node.Automation?.AcceleratorKey ?? node.Automation?.AccessKey ?? string.Empty)) Property(peer, AccessibleProperty.KeyShortcuts, shortcuts);
        using (var roleDescription = new GObject.Value(node.Automation?.ItemType ?? string.Empty)) Property(peer, AccessibleProperty.RoleDescription, roleDescription);
        using (var required = new GObject.Value(node.Automation?.IsRequiredForForm == true)) Property(peer, AccessibleProperty.Required, required);
        if (node.ValueState is { } scalar) { using var readOnlyValue = new GObject.Value(scalar.IsReadOnly); Property(peer, AccessibleProperty.ReadOnly, readOnlyValue); }
        State(peer, AccessibleState.Selected, node.SelectionOwnerId > 0 || node.TableId > 0 && node.RowIndex >= 0 ? node.IsSelected : null);
        State(peer, AccessibleState.Expanded, node.ExpansionState is DrawingSemanticExpansionState.Expanded ? true : node.ExpansionState is DrawingSemanticExpansionState.Collapsed ? false : null);
        if (node.HasSelection) { using var multiple = new GObject.Value(node.CanSelectMultiple); Property(peer, AccessibleProperty.MultiSelectable, multiple); }
        if (node.HierarchyState is { } hierarchy) {
            using var level = new GObject.Value(hierarchy.Level); Property(peer, AccessibleProperty.Level, level);
            using var position = new GObject.Value(hierarchy.PositionInSet); using var size = new GObject.Value(hierarchy.SetSize);
            using var values = GObject.Internal.ValueArray2OwnedHandle.Create([position, size]);
            Gtk.Internal.Accessible.UpdateRelation(peer.Handle.DangerousGetHandle(), 2, [AccessibleRelation.PosInSet, AccessibleRelation.SetSize], values);
        }
        if (node.RangeState is not { } range) return;
        if (peer is Gtk.Range nativeRange) { nativeRange.SetRange(range.Minimum, range.Maximum > range.Minimum ? range.Maximum : range.Minimum + Math.Max(1, Math.Abs(range.Minimum) * .01)); nativeRange.SetIncrements(range.SmallChange, range.LargeChange); if (range.HasValue) nativeRange.SetValue(range.Value); }
        if (peer is ProgressBar progress) progress.SetFraction(range.IsIndeterminate || range.Maximum <= range.Minimum ? 0 : Math.Clamp((range.Value - range.Minimum) / (range.Maximum - range.Minimum), 0, 1));
        using var min = new GObject.Value(range.Minimum); using var max = new GObject.Value(range.Maximum);
        Property(peer, AccessibleProperty.ValueMin, min); Property(peer, AccessibleProperty.ValueMax, max);
        if (range.HasValue && !range.IsIndeterminate) {
            using var now = new GObject.Value(range.Value); Property(peer, AccessibleProperty.ValueNow, now);
        } else Gtk.Internal.Accessible.ResetProperty(peer.Handle.DangerousGetHandle(), AccessibleProperty.ValueNow);
        using var readOnly = new GObject.Value(range.IsReadOnly); Property(peer, AccessibleProperty.ReadOnly, readOnly);

    }
}
