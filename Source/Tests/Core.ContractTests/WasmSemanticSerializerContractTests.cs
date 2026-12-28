using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class WasmSemanticSerializerContractTests
{
    [TestMethod]
    public void ScalarValueSurvivesParentProjectionCacheUpdatesAndRemovalWithoutBecomingEditorText()
    {
        var serializer = new WasmSemanticSerializer();
        var node = new DrawingSemanticNode(17, 0, DrawingSemanticRole.ComboBox, "地区", true, false, true, new Rect(0, 0, 300, 32))
        { ValueState = new("浙江\t杭州😀", true) };
        var projected = WasmSemanticSerializer.WithParent(node, 9);
        Assert.AreEqual(node.ValueState, projected.ValueState);
        var fields = serializer.Serialize(new[] { projected }, _ => throw new InvalidOperationException("A scalar must not query editor text.")).Split('\t');
        Assert.AreEqual(46, fields.Length); Assert.AreEqual("", fields[9]); Assert.AreEqual("1", fields[43]);
        Assert.AreEqual("浙江\t杭州😀", Uri.UnescapeDataString(fields[44])); Assert.AreEqual("1", fields[45]);
        var updated = new DrawingSemanticNode(17, 9, node.Role, node.Name, true, false, true, node.Bounds) { ValueState = new("", false) };
        var changed = serializer.Serialize(new[] { updated }, _ => null).Split('\t');
        Assert.AreEqual("", changed[44]); Assert.AreEqual("0", changed[45]);
        var removed = new DrawingSemanticNode(17, 9, node.Role, node.Name, true, false, true, node.Bounds);
        Assert.AreEqual(43, serializer.Serialize(new[] { removed }, _ => null).Split('\t').Length);
    }

    [TestMethod]
    public void RetainedRowsKeepWireFormatAndTextSelectionGeometryAndRecycledIdentityStayLive()
    {
        var serializer = new WasmSemanticSerializer();
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var node = new DrawingSemanticNode(7, 2, DrawingSemanticRole.TextBox, "中文\tΩ\n", true, true, true, new Rect(1.5, 2.5, 100, 30));
            var state = new DrawingSemanticTextState("A😀\tB\n", new TextSelection(1, 3), 3, false);
            DrawingSemanticTextState? Read(int id) => id == 7 ? state : null;
            var first = serializer.Serialize(new[] { node }, Read);
            var fields = first.Split('\t');
            Assert.AreEqual(43, fields.Length); Assert.AreEqual("0", fields[23]); Assert.AreEqual("textbox", fields[2]);
            Assert.AreEqual("1", fields[41]); Assert.AreEqual("1", fields[42]);
            Assert.AreEqual("中文\tΩ\n", Uri.UnescapeDataString(fields[3])); Assert.AreEqual("1.5", fields[5]);
            Assert.AreEqual(state.Text, Uri.UnescapeDataString(fields[9]));
            Assert.AreEqual("1", fields[11]); Assert.AreEqual("4", fields[12]); Assert.AreEqual("3", fields[13]);
            Assert.AreEqual(first, serializer.Serialize(new[] { node }, Read));
            state = new("changed", new TextSelection(2, 2), 2, true);
            var changed = serializer.Serialize(new[] { node }, Read).Split('\t');
            Assert.AreEqual("changed", changed[9]); Assert.AreEqual("1", changed[10]); Assert.AreEqual("2", changed[13]);
            state = new("•••••••", new TextSelection(2, 2), 2, true) { IsPassword = true };
            changed = serializer.Serialize(new[] { node }, Read).Split('\t');
            Assert.AreEqual("1", changed[23]); Assert.AreEqual(state.Text, Uri.UnescapeDataString(changed[9]));
            node = new(7, 4, DrawingSemanticRole.Cell, "recycled", false, false, true, new Rect(9, 8, 7, 6), rowIndex: 19999, columnIndex: 27, isSelected: true);
            changed = serializer.Serialize(new[] { node }, Read).Split('\t');
            Assert.AreEqual("4", changed[1]); Assert.AreEqual("gridcell", changed[2]); Assert.AreEqual("9", changed[5]);
            Assert.AreEqual("", changed[9]); Assert.AreEqual("19999", changed[17]); Assert.AreEqual("27", changed[18]); Assert.AreEqual("true", changed[19]);
            Assert.AreEqual(1, serializer.CachedNodeCount);
            Assert.AreEqual("", serializer.Serialize(Array.Empty<DrawingSemanticNode>(), Read)); Assert.AreEqual(0, serializer.CachedNodeCount);
            serializer.Serialize(new[] { node }, Read); serializer.Clear(); Assert.AreEqual(0, serializer.CachedNodeCount);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [TestMethod]
    public void AppendedCellSpansInvalidateCachedMetadataAndPreserveParentAndScalarWireFields()
    {
        var serializer = new WasmSemanticSerializer();
        var cell = new DrawingSemanticNode(7, 2, DrawingSemanticRole.Cell, "merged", true, false, true,
            new Rect(1, 2, 100, 30), rowIndex: 8, columnIndex: 4);
        var initial = serializer.Serialize(new[] { cell }, _ => null).Split('\t');
        Assert.AreEqual(43, initial.Length); Assert.AreEqual("1", initial[41]); Assert.AreEqual("1", initial[42]);
        var merged = cell with { RowSpan = 2, ColumnSpan = 3 };
        var fields = serializer.Serialize(new[] { merged }, _ => null).Split('\t');
        Assert.AreEqual(43, fields.Length); Assert.AreEqual("2", fields[41]); Assert.AreEqual("3", fields[42]);
        CollectionAssert.AreEqual(initial.Take(41).ToArray(), fields.Take(41).ToArray(),
            "Appending span fields must not shift existing semantic or editor columns.");
        var resized = merged with { RowSpan = 4, ColumnSpan = 5 };
        var wire = serializer.Serialize(new[] { resized }, _ => null);
        Assert.AreEqual(new WasmSemanticSerializer().Serialize(new[] { resized }, _ => null), wire);
        fields = wire.Split('\t'); Assert.AreEqual("4", fields[41]); Assert.AreEqual("5", fields[42]);
        var projected = WasmSemanticSerializer.WithParent(resized, 9);
        fields = serializer.Serialize(new[] { projected }, _ => null).Split('\t');
        Assert.AreEqual("9", fields[1]); Assert.AreEqual("8", fields[17]); Assert.AreEqual("4", fields[18]);
        Assert.AreEqual("4", fields[41]); Assert.AreEqual("5", fields[42]);
        var scalar = cell with { ValueState = new DrawingSemanticValueState("值\t😀", true) };
        fields = serializer.Serialize(new[] { scalar }, _ => null).Split('\t');
        Assert.AreEqual(46, fields.Length); Assert.AreEqual("1", fields[41]); Assert.AreEqual("1", fields[42]);
        Assert.AreEqual("1", fields[43]); Assert.AreEqual("值\t😀", Uri.UnescapeDataString(fields[44])); Assert.AreEqual("1", fields[45]);
        Assert.AreEqual(1, serializer.CachedNodeCount);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void StableSnapshotAllocatesOnlyThePayloadAndCacheDoesNotAccumulateRetiredPages()
    {
        var serializer = new WasmSemanticSerializer();
        var nodes = Enumerable.Range(1, 100).Select(id => new DrawingSemanticNode(id, 0, DrawingSemanticRole.Button, "Button " + id, true, false, true, new Rect(0, id, 100, 30))).ToArray();
        static DrawingSemanticTextState? Read(int _) => null;
        var wire = serializer.Serialize(nodes, Read);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 20; frame++) Assert.AreEqual(wire, serializer.Serialize(nodes, Read));
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.IsLessThan((wire.Length * 2L + 8192) * 20, bytes, "Unchanged rows should not repeatedly format 22 fields each.");
        for (var page = 1; page <= 20; page++)
        {
            var next = nodes.Select(n => new DrawingSemanticNode(n.Id + page * 100, 0, n.Role, n.Name, true, false, true, n.Bounds)).ToArray();
            serializer.Serialize(next, Read);
            Assert.AreEqual(next.Length, serializer.CachedNodeCount, "Keep only the latest live snapshot, not prior page rows.");
        }
    }

    [TestMethod]
    public void ScrollingMetadataCacheMatchesFreshSerializationAcrossIdentityAndTextChanges()
    {
        var retained = new WasmSemanticSerializer();
        DrawingSemanticTextState? state = new("中文\t😀", new TextSelection(0, 2), 2, false);
        var variants = new[]
        {
            new DrawingSemanticNode(1, 2, DrawingSemanticRole.TextBox, "编辑\tΩ", true, false, true, new Rect(0, 1.5, 100, 20)),
            new DrawingSemanticNode(1, 2, DrawingSemanticRole.TextBox, "编辑\tΩ", true, false, true, new Rect(0, 2.5, 100, 20)),
            new DrawingSemanticNode(1, 3, DrawingSemanticRole.TextBox, "新名称", false, true, true, new Rect(0, 3.5, 90, 30)),
            new DrawingSemanticNode(1, 3, DrawingSemanticRole.Cell, "cell", true, false, true, new Rect(1, 4, 90, 30), true, 4, 20000, 32, 999, 27, true, 8, true),
            new DrawingSemanticNode(2, 4, DrawingSemanticRole.DataGrid, "table", true, true, true, new Rect(1, 5, 80, 40), false, 7, 10, 5, 3, 2, false, 9, false)
        };
        foreach (var node in variants)
        {
            var fresh = new WasmSemanticSerializer();
            Assert.AreEqual(fresh.Serialize(new[] { node }, _ => state), retained.Serialize(new[] { node }, _ => state));
            state = new("changed\ntext", new TextSelection(1, 3), 1, true);
            Assert.AreEqual(fresh.Serialize(new[] { node }, _ => state), retained.Serialize(new[] { node }, _ => state));
            Assert.AreEqual(1, retained.CachedNodeCount);
        }
        var large = new DrawingSemanticNode(2, 0, DrawingSemanticRole.Button, new string('中', 40000), true, false, true, new Rect(0, 0, 1, 1));
        Assert.AreEqual(new WasmSemanticSerializer().Serialize(new[] { large }, _ => null), retained.Serialize(new[] { large }, _ => null));
        retained.Clear();
        Assert.AreEqual(new WasmSemanticSerializer().Serialize(variants, _ => state), retained.Serialize(variants, _ => state));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void BoundsOnlyScrollAvoidsReformattingAllPeerMetadata()
    {
        static DrawingSemanticNode[] Page(int frame, bool replaceNames) => Enumerable.Range(1, 100).Select(id =>
            new DrawingSemanticNode(id, 0, DrawingSemanticRole.Cell,
                "行 中文 Ω 😀 数据 " + id + (replaceNames ? " frame " + frame : ""), true, false, true,
                new Rect(0, id - frame + .5, 100, 30), rowCount: 20000, columnCount: 32, rowIndex: id, columnIndex: 5)).ToArray();
        // Construct input outside the allocation interval: compare retained
        // geometry-only scroll to real metadata replacement at the same bounds.
        var moved = Enumerable.Range(0, 20).Select(frame => Page(frame, false)).ToArray();
        var changed = Enumerable.Range(0, 20).Select(frame => Page(frame, true)).ToArray();
        static long Measure(DrawingSemanticNode[][] pages)
        {
            var serializer = new WasmSemanticSerializer();
            serializer.Serialize(pages[0], _ => null);
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var page in pages) serializer.Serialize(page, _ => null);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        _ = Measure(moved); _ = Measure(changed); // warm formatting/JIT
        var movingBytes = Measure(moved); var changedBytes = Measure(changed);
        Assert.IsTrue(movingBytes < changedBytes * .7,
            $"Geometry-only scroll allocated {movingBytes} B versus {changedBytes} B with changed metadata.");
    }

    [TestMethod]
    public void DeltaSerializationEmitsMinimalHeaderWhenUnchangedAndTracksIncrementalUpdates()
    {
        var serializer = new WasmSemanticSerializer();
        var n1 = new DrawingSemanticNode(1, 0, DrawingSemanticRole.Button, "确定", true, false, true, new Rect(10, 20, 80, 32));
        var n2 = new DrawingSemanticNode(2, 1, DrawingSemanticRole.CheckBox, "选项", true, false, false, new Rect(10, 60, 120, 24));
        var frame1 = serializer.SerializeDelta(new[] { n1, n2 }, _ => null);
        Assert.IsTrue(frame1.StartsWith("\u0001D\nO=1,2\n", StringComparison.Ordinal), frame1);
        Assert.IsFalse(serializer.HasTextBoxes);

        // Second frame with identical nodes emits only "\u0001D" with near-zero allocation.
        var unchanged = serializer.SerializeDelta(new[] { n1, n2 }, _ => null);
        Assert.AreEqual("\u0001D", unchanged);

        // Changing bounds on node 2 emits only node 2 without re-sending node 1 or O=.
        var n2Moved = new DrawingSemanticNode(2, 1, DrawingSemanticRole.CheckBox, "选项", true, false, false, new Rect(10, 80, 120, 24));
        var movedWire = serializer.SerializeDelta(new[] { n1, n2Moved }, _ => null);
        Assert.IsTrue(movedWire.StartsWith("\u0001D\n2\t", StringComparison.Ordinal), movedWire);
        Assert.IsFalse(movedWire.Contains("\n1\t", StringComparison.Ordinal), movedWire);
        Assert.IsFalse(movedWire.Contains("\nO=", StringComparison.Ordinal), movedWire);

        // Reordering [n2Moved, n1] emits O=2,1 without re-serializing node rows.
        var reorderedWire = serializer.SerializeDelta(new[] { n2Moved, n1 }, _ => null);
        Assert.AreEqual("\u0001D\nO=2,1", reorderedWire);

        // Removing node 1 emits R=1 and adding a TextBox flips HasTextBoxes.
        var tb = new DrawingSemanticNode(3, 0, DrawingSemanticRole.TextBox, "输入", true, false, true, new Rect(0, 0, 100, 30));
        DrawingSemanticTextState? tbState = new("abc", new TextSelection(0, 1), 0, false);
        var removedWire = serializer.SerializeDelta(new[] { n2Moved, tb }, id => id == 3 ? tbState : null);
        Assert.IsTrue(removedWire.Contains("\nR=1", StringComparison.Ordinal), removedWire);
        Assert.IsTrue(removedWire.Contains("\nO=2,3\n3\t", StringComparison.Ordinal), removedWire);
        Assert.IsFalse(removedWire.Contains("\n2\t", StringComparison.Ordinal), removedWire);
        Assert.IsTrue(serializer.HasTextBoxes);
        Assert.AreEqual(2, serializer.CachedNodeCount);

        // Clear resets baseline so next SerializeDelta emits a fresh full baseline.
        serializer.Clear();
        Assert.IsFalse(serializer.HasTextBoxes);
        var resetWire = serializer.SerializeDelta(new[] { n1 }, _ => null);
        Assert.IsTrue(resetWire.StartsWith("\u0001D\nO=1\n1\t", StringComparison.Ordinal), resetWire);
    }
}
