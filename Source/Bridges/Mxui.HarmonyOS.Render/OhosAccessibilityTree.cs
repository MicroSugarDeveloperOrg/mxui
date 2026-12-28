using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using Role = MicroSugar.Mxui.DrawControls.DrawingSemanticRole;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

// Values from native_interface_accessibility.h
[Flags]
internal enum AccessibilityAction
{
    Click = 0x10, GainFocus = 0x40, ClearFocus = 0x80, Forward = 0x100, Backward = 0x200,
    SelectText = 0x2000, SetText = 0x4000, SetCursor = 0x100000
}

internal enum AccessibilityEvent
{
    Clicked = 1, TextUpdate = 16, ContentUpdate = 0x800, Scrolled = 0x1000,
    Focused = 0x8000, FocusCleared = 0x10000, Announce = 0x10000000
}

internal sealed class OhosAccessibilityTree : IDisposable
{
    internal DrawingSemanticBridge Bridge { get; }
    internal int FocusId { get; private set; }
    internal event Action<AccessibilityEvent, int, string?>? Notify;

    internal OhosAccessibilityTree() =>
        Bridge = new DrawingSemanticBridge(Changed, true, text => Notify?.Invoke(AccessibilityEvent.Announce, 0, text));

    private void Changed()
    {
        // Once queried, update live-region names even when accessibility focus is empty.
        if (_observed && HarmonyOSContext.IsAccessibilityEnabled != false) Bridge.Snapshot();
        if (FocusId != 0 && (!Bridge.TryGetNode(FocusId, out var node) || !node.IsEnabled || node.IsOffscreen))
            ClearFocus();
        Notify?.Invoke(AccessibilityEvent.ContentUpdate, 0, null);
    }

    internal void ClearFocus()
    {
        var previous = FocusId;
        FocusId = 0;
        if (previous != 0) Notify?.Invoke(AccessibilityEvent.FocusCleared, previous, null);
    }

    internal bool Exists(int id) => id == 0 ? Bridge.Root != null : id > 0 && Bridge.TryGetNode(id, out _);

    // ArkUI takes an array of all children. Only advertise presented children so
    // recursive prefetch never materializes every occurrence in a virtual list.
    internal IEnumerable<int> Children(int id)
    {
        var count = Bridge.GetPresentedChildCount(id);
        for (var i = 0; i < count; i++)
            if (Bridge.GetPresentedChild(id, i) is > 0 and var child) yield return child;
    }

    private bool _observed;

    internal IEnumerable<int> FindById(int id, int mode)
    {
        if (!Exists(id)) yield break;
        _observed = true;
        yield return id;
        if (id > 0 && (mode & 1) != 0)
            for (var p = id; p > 0;)
            {
                p = Bridge.GetParent(p);
                yield return p;
            }
        if (id > 0 && (mode & 2) != 0)
            foreach (var sibling in Children(Bridge.GetParent(id)))
                if (sibling != id) yield return sibling;
        if ((mode & 12) == 0) yield break;
        var queue = new Queue<int>();
        queue.Enqueue(id);
        while (queue.TryDequeue(out var parent))
            foreach (var child in Children(parent))
            {
                yield return child;
                if ((mode & 8) != 0) queue.Enqueue(child);
            }
    }

    internal int Focused(int scope, int type)
    {
        var id = type switch
        {
            1 => Bridge.Snapshot().FirstOrDefault(n => n.IsFocused).Id,
            2 => FocusId,
            _ => 0
        };
        if (id == 0 || !Exists(id)) return 0;
        for (var p = id; p > 0; p = Bridge.GetParent(p))
            if (scope == p) return id;
        return scope == 0 ? id : 0;
    }

    // Depth-first traversal in logical order, independent of recycled visual order.
    private IEnumerable<int> Order()
    {
        var stack = new Stack<int>();
        stack.Push(0);
        while (stack.TryPop(out var id))
        {
            yield return id;
            for (var i = Bridge.GetPresentedChildCount(id) - 1; i >= 0; i--)
                stack.Push(Bridge.GetPresentedChild(id, i));
        }
    }

    internal int Next(int id, int direction)
    {
        if (!Exists(id)) return 0;
        var origin = Bridge.TryGetNode(id, out var current) ? current.Bounds : default;
        var best = 0;
        var score = double.PositiveInfinity;
        var after = false;
        foreach (var candidate in Order())
        {
            if (candidate == id)
            {
                if (direction == 32 && id != 0) return best;
                after = true;
                continue;
            }
            if (candidate == 0 || !Bridge.TryGetNode(candidate, out var node) || node.IsOffscreen ||
                !node.IsEnabled || (!node.IsFocusable && node.Role == Role.Group && string.IsNullOrEmpty(node.Name))) continue;
            if (direction == 16)
            {
                if (after) return candidate;
                continue;
            }
            if (direction == 32) { best = candidate; continue; }
            var rect = node.Bounds;
            double dx = (rect.Left + rect.Right - origin.Left - origin.Right) / 2;
            double dy = (rect.Top + rect.Bottom - origin.Top - origin.Bottom) / 2;
            var primary = direction switch { 1 => -dy, 2 => dy, 4 => -dx, 8 => dx, _ => 0 };
            if (primary <= 0) continue;
            var cross = direction is 1 or 2 ? dx : dy;
            var distance = primary * primary + 4 * cross * cross;
            if (distance < score) { best = candidate; score = distance; }
        }
        return best;
    }

    internal AccessibilityAction Actions(in DrawingSemanticNode node)
    {
        if (node.Id <= 0 || !node.IsEnabled) return 0;
        var result = node.Id == FocusId ? AccessibilityAction.ClearFocus : AccessibilityAction.GainFocus;
        if (node.IsCheckable || node.Role is Role.Button or Role.TextBox or Role.ColumnHeader or Role.ComboBox
            or Role.ListItem or Role.TreeItem or Role.TabItem or Role.Row or Role.Cell or Role.Expander)
            result |= AccessibilityAction.Click;
        if (node.RangeState is { IsReadOnly: false, IsIndeterminate: false } ||
            Bridge.TryGetScrollState(node.Id, out var scroll) && (scroll.VerticallyScrollable || scroll.HorizontallyScrollable))
            result |= AccessibilityAction.Forward | AccessibilityAction.Backward;
        if (Bridge.TryGetTextState(node.Id, out var text))
        {
            result |= AccessibilityAction.SelectText | AccessibilityAction.SetCursor;
            if (!text.IsReadOnly) result |= AccessibilityAction.SetText;
        }
        else if (node.ValueState is { IsReadOnly: false } ||
            node.Role == Role.Cell && Bridge.TryGetTableCellValue(node.Id, out _, out var readOnly) && !readOnly)
            result |= AccessibilityAction.SetText;
        return result;
    }

    internal bool Execute(int id, AccessibilityAction action, string? value = null, int start = -1, int end = -1)
    {
        if (!Bridge.TryGetNode(id, out var node) || (Actions(node) & action) == 0) return false;
        AccessibilityEvent kind;
        switch (action)
        {
            case AccessibilityAction.GainFocus:
                if (node.IsVirtual && !Bridge.Realize(id)) return false;
                ClearFocus();
                FocusId = id;
                kind = AccessibilityEvent.Focused;
                break;
            case AccessibilityAction.ClearFocus:
                ClearFocus();
                return true;
            case AccessibilityAction.Click:
                if (node.Role == Role.TextBox ? !Bridge.Focus(id) : !Bridge.Invoke(id)) return false;
                kind = AccessibilityEvent.Clicked;
                break;
            case AccessibilityAction.Forward:
            case AccessibilityAction.Backward:
                var forward = action == AccessibilityAction.Forward;
                if (node.RangeState != null)
                {
                    if (!Bridge.AdjustRangeValue(id, forward ? 1 : -1)) return false;
                }
                else
                {
                    var amount = forward ? DrawingSemanticScrollAmount.LargeIncrement : DrawingSemanticScrollAmount.LargeDecrement;
                    if (!Bridge.TryGetScrollState(id, out var scroll) ||
                        !(scroll.VerticallyScrollable ? Bridge.Scroll(id, DrawingSemanticScrollAmount.None, amount) :
                            Bridge.Scroll(id, amount, DrawingSemanticScrollAmount.None))) return false;
                }
                kind = AccessibilityEvent.Scrolled;
                break;
            case AccessibilityAction.SetText:
                if (value == null) return false;
                var success = Bridge.TryGetTextState(id, out _) ? Bridge.SetText(id, value) :
                    node.ValueState != null ? Bridge.SetValue(id, value) : Bridge.SetTableCellValue(id, value);
                if (!success) return false;
                kind = AccessibilityEvent.TextUpdate;
                break;
            case AccessibilityAction.SelectText:
            case AccessibilityAction.SetCursor:
                if (action == AccessibilityAction.SetCursor) end = start;
                if (!Bridge.TryGetTextState(id, out var text) || start < 0 || end < 0 ||
                    start > text.Text.Length || end > text.Text.Length || !Bridge.SetSelection(id, start, end)) return false;
                kind = AccessibilityEvent.TextUpdate;
                break;
            default: return false;
        }
        Notify?.Invoke(kind, id, null);
        return true;
    }

    public void Dispose()
    {
        Notify = null;
        Bridge.Dispose();
    }
}
