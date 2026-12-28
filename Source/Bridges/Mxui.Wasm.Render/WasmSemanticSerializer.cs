using System.Globalization;
using System.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

/// <summary>Retains wire rows for the current live snapshot, not drawing elements or historical pages.</summary>
internal sealed class WasmSemanticSerializer
{
    private sealed class Entry
    {
        internal DrawingSemanticNode Node;
        internal DrawingSemanticTextState? Text;
        internal string Row = "";
        internal string Prefix = "", Suffix = "";
        internal ulong Stamp;
    }
    private readonly Dictionary<int, Entry> _rows = new();
    private readonly List<int> _removed = new();
    private readonly List<int> _order = new();
    private StringBuilder _buffer = new();
    private StringBuilder _deltaBuffer = new();
    private readonly StringBuilder _rowBuffer = new();
    private ulong _stamp;
    private bool _hasDeltaBaseline;
    private bool _hasTextBoxes;
    internal int CachedNodeCount => _rows.Count;
    internal bool HasTextBoxes => _hasTextBoxes;

    private bool UpdateEntry(DrawingSemanticNode node, DrawingSemanticTextState? text, out Entry entry)
    {
        if (!_rows.TryGetValue(node.Id, out entry!))
            _rows.Add(node.Id, entry = new Entry());
        var changed = entry.Stamp == 0 || !entry.Node.Equals(node) || !Nullable.Equals(entry.Text, text);
        if (changed)
        {
            // Scrolling changes most peer bounds while their metadata stays
            // stable. Avoid escaping names and formatting all 22 fields again.
            if (entry.Stamp == 0 || !Metadata(entry.Node).Equals(Metadata(node)) || !Nullable.Equals(entry.Text, text))
            { entry.Prefix = Prefix(node); entry.Suffix = Suffix(node, text); }
            _rowBuffer.Clear();
            _rowBuffer.Append(entry.Prefix)
                .Append(node.Bounds.X.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(node.Bounds.Y.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(node.Bounds.Width.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(node.Bounds.Height.ToString("R", CultureInfo.InvariantCulture)).Append(entry.Suffix);
            entry.Row = _rowBuffer.ToString(); entry.Node = node; entry.Text = text;
            if (_rowBuffer.Capacity > 32768) { _rowBuffer.Clear(); _rowBuffer.Capacity = 32768; }
        }
        entry.Stamp = _stamp;
        return changed;
    }

    internal string Serialize(IReadOnlyList<DrawingSemanticNode> nodes, Func<int, DrawingSemanticTextState?> readText)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Semantics.Serialize", nameof(WasmSemanticSerializer));
        _hasDeltaBaseline = false; _order.Clear();
        if (++_stamp == 0) { _rows.Clear(); _stamp = 1; }
        _buffer.Clear();
        var hasTextBoxes = false;
        foreach (var node in nodes)
        {
            // Text is read even when the semantic node geometry/name is unchanged:
            // selection, caret, readonly and composing edits are independent inputs.
            var text = node.Role == DrawingSemanticRole.TextBox ? readText(node.Id) : null;
            if (node.Role == DrawingSemanticRole.TextBox) hasTextBoxes = true;
            UpdateEntry(node, text, out var entry);
            if (_buffer.Length > 0) _buffer.Append('\n');
            _buffer.Append(entry.Row);
        }
        _hasTextBoxes = hasTextBoxes;
        _removed.Clear();
        foreach (var pair in _rows) if (pair.Value.Stamp != _stamp) _removed.Add(pair.Key);
        foreach (var id in _removed) _rows.Remove(id);
        _removed.Clear();
        var result = _buffer.ToString();
        // Large pages must not permanently enlarge the host's scratch buffer.
        if (_buffer.Capacity > 32768) _buffer = new StringBuilder();
        return result;
    }

    internal string SerializeDelta(IReadOnlyList<DrawingSemanticNode> nodes, Func<int, DrawingSemanticTextState?> readText)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Semantics.Serialize", nameof(WasmSemanticSerializer));
        if (++_stamp == 0) { _rows.Clear(); _order.Clear(); _hasDeltaBaseline = false; _stamp = 1; }
        _buffer.Clear();
        var hasTextBoxes = false;
        var orderChanged = !_hasDeltaBaseline || nodes.Count != _order.Count;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (!orderChanged && _order[i] != node.Id) orderChanged = true;
            var text = node.Role == DrawingSemanticRole.TextBox ? readText(node.Id) : null;
            if (node.Role == DrawingSemanticRole.TextBox) hasTextBoxes = true;
            if (UpdateEntry(node, text, out var entry))
            {
                if (_buffer.Length > 0) _buffer.Append('\n');
                _buffer.Append(entry.Row);
            }
        }
        _hasTextBoxes = hasTextBoxes;
        _removed.Clear();
        foreach (var pair in _rows) if (pair.Value.Stamp != _stamp) _removed.Add(pair.Key);
        foreach (var id in _removed) _rows.Remove(id);
        if (_hasDeltaBaseline && !orderChanged && _removed.Count == 0 && _buffer.Length == 0)
            return "\u0001D";
        _hasDeltaBaseline = true;
        _order.Clear();
        for (var i = 0; i < nodes.Count; i++) _order.Add(nodes[i].Id);
        _deltaBuffer.Clear();
        _deltaBuffer.Append("\u0001D");
        if (_removed.Count > 0)
        {
            _deltaBuffer.Append("\nR=");
            for (var i = 0; i < _removed.Count; i++)
            {
                if (i > 0) _deltaBuffer.Append(',');
                _deltaBuffer.Append(_removed[i].ToString(CultureInfo.InvariantCulture));
            }
        }
        if (orderChanged)
        {
            _deltaBuffer.Append("\nO=");
            for (var i = 0; i < _order.Count; i++)
            {
                if (i > 0) _deltaBuffer.Append(',');
                _deltaBuffer.Append(_order[i].ToString(CultureInfo.InvariantCulture));
            }
        }
        if (_buffer.Length > 0)
            _deltaBuffer.Append('\n').Append(_buffer);
        _removed.Clear();
        var result = _deltaBuffer.ToString();
        if (_buffer.Capacity > 32768) _buffer = new StringBuilder();
        if (_deltaBuffer.Capacity > 32768) _deltaBuffer = new StringBuilder();
        return result;
    }

    internal void Clear()
    {
        _rows.Clear(); _removed.Clear(); _order.Clear();
        _hasDeltaBaseline = false; _hasTextBoxes = false;
        _buffer = new StringBuilder(); _deltaBuffer = new StringBuilder();
        _rowBuffer.Clear(); _rowBuffer.Capacity = 16;
    }

    internal static DrawingSemanticNode WithParent(DrawingSemanticNode node, int parentId) => new(node.Id, parentId, node.Role,
        node.Name, node.IsEnabled, node.IsFocused, node.IsFocusable, node.Bounds, node.IsChecked, node.SelectionGroupId,
        node.RowCount, node.ColumnCount, node.RowIndex, node.ColumnIndex, node.IsSelected, node.TableId, node.CanSelectMultiple) {
        RowSpan = node.RowSpan, ColumnSpan = node.ColumnSpan, HierarchyState = node.HierarchyState, RangeState = node.RangeState, ValueState = node.ValueState, ExpansionState = node.ExpansionState,
        HasSelection = node.HasSelection, SelectionOwnerId = node.SelectionOwnerId, ItemCount = node.ItemCount,
        ItemIndex = node.ItemIndex, IsSelectionRequired = node.IsSelectionRequired, IsVirtual = node.IsVirtual, HasVirtualItems = node.HasVirtualItems };

    private static DrawingSemanticNode Metadata(DrawingSemanticNode node) => new(node.Id, node.ParentId, node.Role,
        node.Name, node.IsEnabled, node.IsFocused, node.IsFocusable, Rect.Zero, node.IsChecked, node.SelectionGroupId,
        node.RowCount, node.ColumnCount, node.RowIndex, node.ColumnIndex, node.IsSelected, node.TableId, node.CanSelectMultiple) { RowSpan = node.RowSpan, ColumnSpan = node.ColumnSpan, HierarchyState = node.HierarchyState, RangeState = node.RangeState, ValueState = node.ValueState, ExpansionState = node.ExpansionState,
        HasSelection = node.HasSelection, SelectionOwnerId = node.SelectionOwnerId, ItemCount = node.ItemCount,
        ItemIndex = node.ItemIndex, IsSelectionRequired = node.IsSelectionRequired, IsVirtual = node.IsVirtual, HasVirtualItems = node.HasVirtualItems };

    private static string Prefix(DrawingSemanticNode node)
    {
        return string.Join("\t", new[]
        {
            node.Id.ToString(CultureInfo.InvariantCulture), node.ParentId.ToString(CultureInfo.InvariantCulture),
            node.Role switch
            {
                DrawingSemanticRole.Group => "group",
                DrawingSemanticRole.Slider => "slider", DrawingSemanticRole.ScrollBar => "scrollbar",
                DrawingSemanticRole.ProgressBar => "progressbar", DrawingSemanticRole.SpinButton => "spinbutton",
                DrawingSemanticRole.List => "listbox", DrawingSemanticRole.ListItem => "option",
                DrawingSemanticRole.ComboBox => "combobox", DrawingSemanticRole.ScrollViewer => "region",
                DrawingSemanticRole.Tree => "tree", DrawingSemanticRole.TreeItem => "treeitem",
                DrawingSemanticRole.Tab => "tablist", DrawingSemanticRole.TabItem => "tab", DrawingSemanticRole.Expander => "expander",
                DrawingSemanticRole.Image => "image", DrawingSemanticRole.TextBox => "textbox",
                DrawingSemanticRole.CheckBox => "checkbox", DrawingSemanticRole.RadioButton => "radio",
                DrawingSemanticRole.ToggleButton => "togglebutton", DrawingSemanticRole.DataGrid => "grid", DrawingSemanticRole.TreeGrid => "treegrid",
                DrawingSemanticRole.Row => "row", DrawingSemanticRole.Cell => "gridcell",
                DrawingSemanticRole.ColumnHeader => "columnheader", _ => "button"
            },
            Uri.EscapeDataString(node.Name), node.IsEnabled ? "1" : "0"
        }) + "\t";
    }

    private static string Suffix(DrawingSemanticNode node, DrawingSemanticTextState? text)
    {
        var state = text.GetValueOrDefault(); var hasText = text.HasValue;
        var suffix = "\t" + string.Join("\t", new[]
        {
            Uri.EscapeDataString(hasText ? state.Text : string.Empty), hasText && state.IsReadOnly ? "1" : "0",
            hasText ? state.Selection.Start.ToString(CultureInfo.InvariantCulture) : "0",
            hasText ? state.Selection.End.ToString(CultureInfo.InvariantCulture) : "0",
            hasText ? state.Caret.ToString(CultureInfo.InvariantCulture) : "0",
            node.IsChecked is null ? "mixed" : node.IsChecked == true ? "true" : "false",
            node.RowCount.ToString(CultureInfo.InvariantCulture), node.ColumnCount.ToString(CultureInfo.InvariantCulture),
            node.RowIndex.ToString(CultureInfo.InvariantCulture), node.ColumnIndex.ToString(CultureInfo.InvariantCulture),
            node.IsSelected ? "true" : "false", node.IsFocused ? "1" : "0", node.CanSelectMultiple ? "true" : "false", hasText && state.AcceptsReturn ? "1" : "0", hasText && state.IsPassword ? "1" : "0",
            node.RangeState?.Minimum.ToString("R", CultureInfo.InvariantCulture) ?? "",
            node.RangeState?.Maximum.ToString("R", CultureInfo.InvariantCulture) ?? "",
            node.RangeState?.Value.ToString("R", CultureInfo.InvariantCulture) ?? "",
            node.RangeState?.SmallChange.ToString("R", CultureInfo.InvariantCulture) ?? "",
            node.RangeState?.IsReadOnly == true ? "1" : "0",
            node.RangeState is { HasValue: true, IsIndeterminate: false } ? "1" : "0",
            node.ExpansionState is DrawingSemanticExpansionState.Expanded ? "true" : node.ExpansionState is DrawingSemanticExpansionState.Collapsed ? "false" : "",
            node.SelectionOwnerId.ToString(CultureInfo.InvariantCulture), node.ItemIndex.ToString(CultureInfo.InvariantCulture),
            node.ItemCount.ToString(CultureInfo.InvariantCulture), node.HasSelection ? "1" : "0", node.IsSelectionRequired ? "1" : "0",
            node.HierarchyState?.Level.ToString(CultureInfo.InvariantCulture) ?? "",
            node.HierarchyState?.PositionInSet.ToString(CultureInfo.InvariantCulture) ?? "",
            node.HierarchyState?.SetSize.ToString(CultureInfo.InvariantCulture) ?? "", node.IsVirtual ? "1" : "0", node.HasVirtualItems ? "1" : "0", node.RowSpan.ToString(CultureInfo.InvariantCulture), node.ColumnSpan.ToString(CultureInfo.InvariantCulture)
        });
        // Append optional scalar fields without shifting the existing editor/range wire format.
        var withScalar = node.ValueState is { } scalar ? suffix + "\t1\t" + Uri.EscapeDataString(scalar.Value) + "\t" + (scalar.IsReadOnly ? "1" : "0") : suffix;
        // Standard AutomationProperties: one trailing field marked with '@' (escaped text never starts with it), query-encoded.
        return node.Automation is { } automation ? withScalar + "\t@" + AutomationQuery(automation) : withScalar;
    }
    private static string AutomationQuery(DrawingSemanticAutomationInfo automation)
    {
        var pairs = new List<string>();
        void Add(string key, string? value) { if (!string.IsNullOrEmpty(value)) pairs.Add(key + "=" + Uri.EscapeDataString(value)); }
        Add("help", automation.HelpText); Add("id", automation.AutomationId); Add("accel", automation.AcceleratorKey); Add("access", automation.AccessKey);
        Add("type", automation.ItemType); Add("status", automation.ItemStatus);
        if (automation.IsRequiredForForm) Add("required", "1");
        if (automation.LabeledById > 0) Add("label", automation.LabeledById.ToString(CultureInfo.InvariantCulture));
        if (automation.HeadingLevel > 0) Add("heading", automation.HeadingLevel.ToString(CultureInfo.InvariantCulture));
        if (automation.LandmarkType is { } landmark) Add("landmark", landmark.ToString().ToLowerInvariant());
        if (automation.IsColumnHeader) Add("header", "column"); else if (automation.IsRowHeader) Add("header", "row");
        return string.Join("&", pairs);
    }
}
