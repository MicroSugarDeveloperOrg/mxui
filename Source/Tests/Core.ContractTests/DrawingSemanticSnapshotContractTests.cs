using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSemanticSnapshotContractTests
{
    private sealed class Peer : DrawingElement, IDrawingSemanticElement
    {
        public Action? ReadName;
        public int Reads;
        public string Label = "peer";
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Button;
        public string SemanticName { get { Reads++; ReadName?.Invoke(); return Label; } }
        public bool IsSemanticEnabled => true;
        public bool InvokeSemantic() => !IsDisposed;
    }

    private sealed class ForeignChildren : Collection<IDrawingElement>, IDrawingElementCollection { }

    private sealed class TablePeer : DrawingPanel, IDrawingSemanticTableElement
    {
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.DataGrid;
        public string SemanticName => "table";
        public bool IsSemanticEnabled => true;
        public bool InvokeSemantic() => true;
        public int SemanticRowCount => 20;
        public int SemanticColumnCount => 4;
        public bool SemanticCanSelectMultiple => true;
        public IDrawingSemanticTableCellElement? GetSemanticCell(int row, int column) => null;
    }

    private sealed class TablePartPeer : DrawingElement, IDrawingSemanticTablePartElement
    {
        public TablePeer? Table;
        public int Row, Column, TableReads, RowReads, ColumnReads;
        public Action? ReadRow;
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Cell;
        public string SemanticName => "part";
        public bool IsSemanticEnabled => true;
        public bool InvokeSemantic() => true;
        public IDrawingSemanticTableElement? SemanticTable { get { TableReads++; return Table; } }
        public int SemanticRowIndex { get { RowReads++; ReadRow?.Invoke(); return Row; } }
        public int SemanticColumnIndex { get { ColumnReads++; return Column; } }
        public bool SemanticIsSelected => true;
        public bool SelectSemantic(bool selected, bool addToSelection = false) => true;
    }

    [TestMethod]
    public void TableProjectionReadsCoordinatesOnceAndRetiresRecycledIdentities()
    {
        using var scene = new DrawingScene(null);
        using var first = new TablePeer(); using var second = new TablePeer();
        using var part = new TablePartPeer { Table = first, Row = 2, Column = 1 };
        scene.Children.Add(first); scene.Children.Add(second); first.Children.Add(part);
        first.Arrange(new Rect(0, 0, 300, 300)); second.Arrange(new Rect(300, 0, 300, 300));
        part.Arrange(new Rect(0, 0, 20, 20));
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
        var original = bridge.Snapshot().Single(node => node.Name == "part");
        Assert.AreEqual(1, part.TableReads); Assert.AreEqual(1, part.RowReads); Assert.AreEqual(1, part.ColumnReads);
        Assert.AreEqual(2, original.RowIndex); Assert.AreEqual(1, original.ColumnIndex);
        Assert.AreEqual(bridge.Snapshot().Single(node => node.Name == "table" && node.Bounds.X == 0).Id, original.TableId);
        Assert.IsTrue(original.IsSelected);

        foreach (var change in new Action[] { () => part.Row++, () => part.Column++, () => part.Table = second })
        {
            change(); part.InvalidateVisual();
            part.TableReads = part.RowReads = part.ColumnReads = 0;
            var current = bridge.Snapshot().Single(node => node.Name == "part");
            Assert.AreEqual(1, part.TableReads); Assert.AreEqual(1, part.RowReads); Assert.AreEqual(1, part.ColumnReads);
            Assert.AreEqual(part.Row, current.RowIndex); Assert.AreEqual(part.Column, current.ColumnIndex);
            Assert.AreNotEqual(original.Id, current.Id);
            Assert.IsFalse(bridge.Invoke(original.Id));
            Assert.IsTrue(bridge.Invoke(current.Id));
            original = current;
        }
        Assert.AreEqual(bridge.Snapshot().Single(node => node.Name == "table" && node.Bounds.X == 300).Id, original.TableId);
    }

    [TestMethod]
    public void TableGetterMutationRestartsWithOneCoherentLogicalIdentity()
    {
        using var scene = new DrawingScene(null); using var table = new TablePeer();
        using var part = new TablePartPeer { Table = table, Row = 2, Column = 1 };
        scene.Children.Add(table); table.Children.Add(part);
        table.Arrange(new Rect(0, 0, 100, 100)); part.Arrange(new Rect(0, 0, 20, 20));
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
        var oldId = bridge.Snapshot().Single(node => node.Name == "part").Id;
        part.ReadRow = () => { part.ReadRow = null; part.Row = 8; part.Column = 3; part.InvalidateVisual(); };
        part.InvalidateVisual();
        var current = bridge.Snapshot().Single(node => node.Name == "part");
        Assert.AreEqual(8, current.RowIndex); Assert.AreEqual(3, current.ColumnIndex);
        Assert.AreNotEqual(oldId, current.Id); Assert.IsFalse(bridge.Invoke(oldId));
        Assert.IsTrue(bridge.Invoke(current.Id));
    }

    [TestMethod]
    public void ChildSnapshotContractCachesMembershipAndCopiesForeignCollections()
    {
        using var panel = new DrawingPanel(); using var first = new Peer(); using var second = new Peer();
        panel.Children.Add(first);
        var old = DrawingChildSnapshots.Get(panel.Children);
        Assert.AreSame(old, DrawingChildSnapshots.Get(panel.Children));
        panel.Children.Add(second);
        CollectionAssert.AreEqual(new IDrawingElement[] { first }, old);
        CollectionAssert.AreEqual(new IDrawingElement[] { first, second }, DrawingChildSnapshots.Get(panel.Children));
        panel.Children.Remove(first);
        CollectionAssert.AreEqual(new IDrawingElement[] { second }, DrawingChildSnapshots.Get(panel.Children));
        var foreign = new ForeignChildren { first };
        var copied = DrawingChildSnapshots.Get(foreign);
        foreign.Clear();
        CollectionAssert.AreEqual(new IDrawingElement[] { first }, copied);
        Assert.AreEqual(0, DrawingChildSnapshots.Get(foreign).Length);
    }

    [TestMethod]
    public void GetterMutationRestartsWithoutPublishingRemovedPeers()
    {
        using var scene = new DrawingScene(null);
        using var first = new Peer { Label = "first" }; using var removed = new Peer { Label = "removed" };
        using var added = new Peer { Label = "added" };
        scene.Children.Add(first); scene.Children.Add(removed);
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
        var old = bridge.Snapshot(); var staleId = old.Single(node => node.Name == "removed").Id;
        first.ReadName = () =>
        {
            first.ReadName = null;
            Assert.AreEqual(0, bridge.Snapshot().Count, "A nested read must not see a half-built candidate.");
            scene.Children.Remove(removed); scene.Children.Add(added);
        };
        first.InvalidateVisual();
        var current = bridge.Snapshot();
        CollectionAssert.AreEqual(new[] { "first", "added" }, current.Select(node => node.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "first", "removed" }, old.Select(node => node.Name).ToArray());
        Assert.IsFalse(bridge.Invoke(staleId));
        Assert.AreEqual(0, removed.Reads - 1, "The removed sibling is not read in the invalidated pass.");
    }

    [TestMethod]
    public void GetterRootReplacementCannotPublishTheRetiredRoot()
    {
        using var first = new DrawingScene(null); using var second = new DrawingScene(null);
        using var oldPeer = new Peer { Label = "old" }; using var newPeer = new Peer { Label = "new" };
        first.Children.Add(oldPeer); second.Children.Add(newPeer);
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(first);
        var oldId = bridge.Snapshot().Single().Id;
        oldPeer.ReadName = () => { oldPeer.ReadName = null; bridge.SetRoot(second); };
        oldPeer.InvalidateVisual();
        Assert.AreEqual("new", bridge.Snapshot().Single().Name);
        Assert.IsFalse(bridge.Invoke(oldId));
        Assert.AreSame(second, bridge.Root);
        Assert.IsTrue(bridge.HasPendingUpdates, "A root change during a projection must publish again after the build.");
    }

    [TestMethod]
    public void FailedGetterDoesNotRetainPartialCandidateOrBlockLaterSnapshot()
    {
        using var scene = new DrawingScene(null); using var peer = new Peer();
        scene.Children.Add(peer);
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
        peer.ReadName = () => throw new InvalidOperationException("name probe");
        Assert.ThrowsExactly<InvalidOperationException>(() => bridge.Snapshot());
        peer.ReadName = null;
        var node = bridge.Snapshot().Single();
        Assert.IsTrue(bridge.Invoke(node.Id));
        scene.Children.Remove(peer);
        Assert.IsFalse(bridge.Invoke(node.Id));
    }

    [TestMethod]
    public void AlwaysInvalidatingGetterHasBoundedWorkAndRemainsDirty()
    {
        using var scene = new DrawingScene(null); using var peer = new Peer();
        scene.Children.Add(peer);
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
        peer.ReadName = peer.InvalidateVisual;
        Assert.AreEqual(0, bridge.Snapshot().Count);
        Assert.AreEqual(3, peer.Reads);
        Assert.IsTrue(bridge.HasPendingUpdates);
        peer.ReadName = null;
        Assert.AreEqual(1, bridge.Snapshot().Count);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmSnapshotRebuildAllocatesOnlyOneSizedNodeBuffer()
    {
        using var scene = new DrawingScene(null);
        var peers = Enumerable.Range(0, 64).Select(_ => new Peer()).ToArray();
        try
        {
            foreach (var peer in peers) scene.Children.Add(peer);
            using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true); bridge.SetRoot(scene);
            bridge.Snapshot();
            for (var i = 0; i < 10; i++) { scene.InvalidateVisual(); bridge.Snapshot(); }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) { scene.InvalidateVisual(); bridge.Snapshot(); }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"Semantic snapshot 64 peers / 100 rebuilds: {allocated:N0} B");
            // Nodes remain immutable for platform readers. The sized result buffer
            // is allowed at the current node struct size; per-peer factory delegates and boxed child enumerators are not.
            Assert.IsTrue(allocated <= 100L * (64 * System.Runtime.CompilerServices.Unsafe.SizeOf<DrawingSemanticNode>() + 512), $"Unexpected transient snapshot allocation: {allocated}");
        }
        finally { scene.Children.Clear(); foreach (var peer in peers) peer.Dispose(); }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmLifecycleBroadcastAvoidsPerChildCapturedCallbacks()
    {
        using var panel = new DrawingPanel();
        var peers = Enumerable.Range(0, 256).Select(_ => new Peer()).ToArray();
        try
        {
            foreach (var peer in peers) panel.Children.Add(peer);
            for (var i = 0; i < 10; i++) { panel.OnLoaded(); panel.OnUnloaded(); }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) { panel.OnLoaded(); panel.OnUnloaded(); }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"Lifecycle broadcast 256 children / 100 mount-unmount pairs: {allocated:N0} B");
            Assert.IsTrue(allocated < 1_800_000, $"Unexpected per-child lifecycle allocation: {allocated}");
        }
        finally { panel.Children.Clear(); foreach (var peer in peers) peer.Dispose(); }
    }
}
