using System.Diagnostics;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed class DetachedTemplateTraversalWorkTests
{
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate()
    { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    private class Bridge : BindableObject
    {
        private BindableObject? _parent;
        internal void Capture() => PrepareInheritanceChange();
        internal void Reparent(BindableObject? parent)
        { PrepareInheritanceChange(); _parent = parent; RefreshInheritanceParent(); }
        protected override BindableObject? GetInheritedParent() => _parent;
    }
    private sealed class Node : Bridge
    {
        static Node() { }
        internal static readonly BindableProperty Tone = BindableProperty.Create<Node, int>(
            "DetachedTraversalTone", 1, inherits: true);
    }
    private sealed class AddedOwner : Bridge { }

    [TestMethod]
    public void LateRegistrationNotifiesAttachedOwnersAcrossABridgeAndRespectsLocalValues()
    {
        var root = new Node();
        var child = new Node(); child.Reparent(root);
        var bridge = new Bridge(); bridge.Reparent(child);
        var leaf = new Node(); leaf.Reparent(bridge);
        var observed = new List<(BindableObject Owner, int Before, int After)>();
        var late = BindableProperty.Create<Node, int>("Late" + Guid.NewGuid().ToString("N"), 17,
            inherits: true, propertyChanged: (owner, before, after) => observed.Add((owner, before, after)));

        root.SetValue(late, 29);
        CollectionAssert.AreEqual(new (BindableObject, int, int)[]
            { (root, 17, 29), (child, 17, 29), (leaf, 17, 29) }, observed);
        child.SetValue(late, 31);
        observed.Clear();
        root.SetValue(late, 37);
        Assert.AreEqual(1, observed.Count);
        Assert.AreEqual(31, leaf.GetValue(late));
        child.ClearValue(late);
        Assert.AreEqual(37, leaf.GetValue(late));
        Assert.AreEqual(((BindableObject)leaf, 31, 37), observed[^1]);
    }

    [TestMethod]
    public void OwnerSnapshotsTrackLateRegistrationAndAddOwnerWithoutChangingGlobalIdentity()
    {
        _ = Node.Tone;
        var first = BindableProperty.GetInheritableProperties(typeof(Node));
        Assert.AreSame(first, BindableProperty.GetInheritableProperties(typeof(Node)));
        Assert.IsTrue(first.All(property => property.IsValidOwner(typeof(Node))));
        var child = new Node(); child.Capture();
        var late = BindableProperty.Create<Node, int>("DetachedLate" + Guid.NewGuid().ToString("N"), 17, inherits: true);
        var second = BindableProperty.GetInheritableProperties(typeof(Node));
        Assert.AreNotSame(first, second); Assert.IsFalse(first.Contains(late)); Assert.IsTrue(second.Contains(late));
        child.Capture(); var parent = new Node(); parent.SetValue(late, 29); child.Reparent(parent);
        Assert.AreEqual(29, child.GetValue(late)); child.Reparent(null); Assert.AreEqual(17, child.GetValue(late));
        var other = new AddedOwner(); other.Capture();
        var beforeOwner = BindableProperty.GetInheritableProperties(typeof(AddedOwner));
        var global = BindableProperty.GetInheritableProperties();
        late.AddOwner<AddedOwner, int>(23);
        Assert.AreSame(global, BindableProperty.GetInheritableProperties());
        Assert.AreNotSame(beforeOwner, BindableProperty.GetInheritableProperties(typeof(AddedOwner)));
        other.Capture(); var otherParent = new AddedOwner(); otherParent.SetValue(late, 31);
        other.Reparent(otherParent); Assert.AreEqual(31, other.GetValue(late));
        other.Reparent(null); Assert.AreEqual(23, other.GetValue(late));
    }

    [TestMethod]
    public void UnsupportedIntermediateOwnerStillForwardsInheritedChangesToItsDescendants()
    {
        var first = new Node(); first.SetValue(Node.Tone, 3);
        var second = new Node(); second.SetValue(Node.Tone, 7);
        var bridge = new Bridge(); bridge.Reparent(first);
        var leaf = new Node(); leaf.Reparent(bridge);
        Assert.AreEqual(3, leaf.GetValue(Node.Tone));
        bridge.Reparent(second); Assert.AreEqual(7, leaf.GetValue(Node.Tone));
        second.SetValue(Node.Tone, 11); Assert.AreEqual(11, leaf.GetValue(Node.Tone));
        leaf.Capture(); leaf.Capture(); leaf.Reparent(null); Assert.AreEqual(1, leaf.GetValue(Node.Tone));
    }

    private static DrawingPanel Tree(out List<DrawingElement> nodes)
    {
        var root = new DrawingPanel { Theme = null }; nodes = [root];
        var parent = root;
        for (var index = 0; index < 6; index++)
        {
            var border = new DrawingBorder { Theme = null };
            var panel = new DrawingPanel { Theme = null };
            parent.Children.Add(border); border.Child = panel;
            Assert.AreEqual(1, border.LogicalChildren.Count, "One logical/visual child must have one identity.");
            Assert.AreSame(((DrawingElementCollection)border.Children).GetSnapshotView(), border.LogicalChildren);
            nodes.Add(border); nodes.Add(panel); parent = panel;
        }
        return root;
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedSmallSubtreeNotificationsKeepEveryCallbackAndBoundTemporaryAllocation()
    {
        using var root = Tree(out var nodes);
        using var styles = DrawingStyles.BeginUpdate();
        var counts = new int[nodes.Count];
        for (var index = 0; index < nodes.Count; index++)
        { var slot = index; nodes[index].AncestryChanged += (_, _) => counts[slot]++; }
        for (var warm = 0; warm < 20; warm++) root.OnAncestryChanged();
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (var pass = 0; pass < 1000; pass++) root.OnAncestryChanged();
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"1000 detached 13-node ancestry passes: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
        Assert.IsTrue(counts.All(count => count == 1020));
        Assert.IsTrue(allocated < 1500000, "Small decorator trees must reuse snapshots and notification scratch.");
        var node = new Node(); CaptureRepeatedly(node, 1);
        allocated = GC.GetAllocatedBytesForCurrentThread(); clock.Restart();
        CaptureRepeatedly(node, 10000);
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"10000 complete inheritance preparations: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
        Assert.IsTrue(allocated <= 128);
    }

    private sealed class CrossedPanel : DrawingPanel
    {
        internal IReadOnlyList<IDrawingElement> Logical = [];
        public override IReadOnlyList<IDrawingElement> LogicalChildren => Logical;
    }

    // Compile the loop on warmup so an OSR transition in the harness cannot
    // charge JIT work to PrepareInheritanceChange during the allocation sample.
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void CaptureRepeatedly(Node node, int iterations)
    {
        for (var pass = 0; pass < iterations; pass++) node.Capture();
    }

    [TestMethod]
    public void ForeignDuplicateEdgesAndThrowingObserversStillSettleAndReleaseScratch()
    {
        using var root = new CrossedPanel { Theme = null };
        using var child = new DrawingPanel { Theme = null }; root.Children.Add(child);
        root.Logical = [child, child];
        var visits = 0; var later = 0;
        child.AncestryChanged += (_, _) => visits++;
        EventHandler failure = (_, _) => throw new InvalidOperationException("observer");
        root.AncestryChanged += failure; root.AncestryChanged += (_, _) => later++;
        Assert.ThrowsExactly<InvalidOperationException>(root.OnAncestryChanged);
        Assert.AreEqual(1, visits); Assert.AreEqual(1, later);
        root.AncestryChanged -= failure;
        root.OnAncestryChanged(); Assert.AreEqual(2, visits); Assert.AreEqual(2, later);
        var references = NotifyTemporaryTree();
        for (var pass = 0; pass < 3; pass++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsTrue(references.All(reference => !reference.IsAlive), "Reused scratch must not own any previous nodes.");
        var parent = new Node();
        var detached = NotifyThenDetach(parent);
        for (var pass = 0; pass < 3; pass++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(detached.IsAlive, "An invalidated subscriber snapshot must not retain a detached child.");
        GC.KeepAlive(parent);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] NotifyTemporaryTree()
    {
        var root = Tree(out var nodes); root.OnAncestryChanged();
        return nodes.Select(node => new WeakReference(node)).ToArray();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference NotifyThenDetach(Node parent)
    {
        var child = new Node(); child.Reparent(parent);
        parent.SetValue(Node.Tone, 4); // Populate the parent's subscriber snapshot.
        child.Reparent(null);
        return new WeakReference(child);
    }
}
