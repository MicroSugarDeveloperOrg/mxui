using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingLogicalChildrenContractTests
{
    [TestCategory("Performance")]
    [TestMethod]
    public void WarmEmptyLogicalSnapshotsDoNotAllocateOrHideLaterOwnershipChanges()
    {
        using var presenter = new Presenter(); using var text = new DrawingTextBlock();
        presenter.Children.Add(text);
        _ = presenter.LogicalChildren; _ = text.LogicalChildren;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++)
        { _ = presenter.LogicalChildren; _ = text.LogicalChildren; }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        var empty = presenter.LogicalChildren;
        using var logical = new DrawingTextBlock();
        presenter.LogicalOnlyChildren.Add(logical);
        var owned = presenter.LogicalChildren;
        Assert.AreEqual(0, empty.Count);
        Assert.AreEqual(1, owned.Count); Assert.AreSame(logical, owned[0]);
        presenter.LogicalOnlyChildren.Clear();
        Assert.AreEqual(0, presenter.LogicalChildren.Count);
        Assert.AreEqual(1, owned.Count, "Previously returned logical snapshots remain stable after mutation.");
    }

    private class Node : DrawingPanel
    {
        static Node() { }
        internal static readonly BindableProperty ToneProperty =
            BindableProperty.Create<Node, int>("LogicalOnlyTone", 1, inherits: true);
        internal int Releases;
        protected override void OnReleaseDrawingResources() => Releases++;
    }
    private sealed class Presenter : DrawingControl, IDrawingContainer
    {
        public DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public Presenter() => Children = new(this, DrawingChildRelationship.Visual);
    }

    private sealed class EqualNode : Node
    {
        public override bool Equals(object? obj) => obj is EqualNode;
        public override int GetHashCode() => 1;
    }

    [TestMethod]
    public void LogicalOnlyChild_InheritsButHasNoVisualParentOrVisualLifecycle()
    {
        using var owner = new Node(); using var child = new Node();
        var loaded = 0; var unloaded = 0;
        child.Loaded += (_, _) => loaded++;
        child.Unloaded += (_, _) => unloaded++;
        owner.SetValue(Node.ToneProperty, 7);
        owner.OnLoaded();
        owner.LogicalOnlyChildren.Add(child);
        Assert.AreSame(owner, child.LogicalParent);
        Assert.IsNull(child.VisualParent);
        Assert.AreSame(owner, child.StyleParent);
        Assert.AreEqual(7, child.GetValue(Node.ToneProperty));
        Assert.AreEqual(0, owner.Children.Count);
        Assert.AreEqual(0, loaded);
        owner.LogicalOnlyChildren.Remove(child);
        Assert.IsNull(child.LogicalParent);
        Assert.AreEqual(1, child.GetValue(Node.ToneProperty));
        Assert.AreEqual(0, unloaded);
        Assert.AreEqual(0, child.Releases);
        Assert.IsFalse(child.IsDisposed);
    }

    [TestMethod]
    public void LogicalOwnerAndVisualPresenter_AreIndependent()
    {
        using var owner = new Node(); using var presenter = new Presenter(); using var child = new Node();
        owner.LogicalOnlyChildren.Add(child);
        presenter.Children.Add(child);
        owner.SetValue(Node.ToneProperty, 5);
        Assert.AreSame(owner, child.LogicalParent);
        Assert.AreSame(presenter, child.VisualParent);
        Assert.AreEqual(5, child.GetValue(Node.ToneProperty));
        Assert.AreEqual(0, presenter.LogicalChildren.Count);
        owner.LogicalOnlyChildren.Clear();
        Assert.AreSame(presenter, child.VisualParent);
        Assert.AreEqual(1, presenter.Children.Count);
        Assert.AreEqual(0, child.Releases);
        owner.LogicalOnlyChildren.Add(child);
        presenter.Children.Remove(child);
        Assert.AreSame(owner, child.LogicalParent);
        Assert.IsNull(child.VisualParent);
        Assert.AreEqual(1, owner.LogicalChildren.Count);
    }

    [TestMethod]
    public void AggregateLogicalChildren_ListsOrdinaryThenLogicalOnlyInCollectionOrder()
    {
        using var owner = new Node(); using var a = new Node(); using var b = new Node(); using var c = new Node();
        owner.Children.Add(a); owner.LogicalOnlyChildren.Add(b); owner.LogicalOnlyChildren.Insert(0, c);
        CollectionAssert.AreEqual(new IDrawingElement[] { a, c, b }, owner.LogicalChildren.ToArray());
        owner.LogicalOnlyChildren[0] = new Node();
        Assert.IsNull(c.LogicalParent);
        Assert.AreEqual(3, owner.LogicalChildren.Count);
        owner.LogicalOnlyChildren[0].Dispose();
        Assert.AreEqual(1, owner.LogicalOnlyChildren.Count);
    }

    [TestMethod]
    public void RejectsDuplicateOwnershipCyclesRootsAndDisposedNodes()
    {
        using var owner = new Node(); using var child = new Node(); using var other = new Node();
        owner.LogicalOnlyChildren.Add(child);
        Assert.ThrowsExactly<InvalidOperationException>(() => other.LogicalOnlyChildren.Add(child));
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Children.Add(child));
        Assert.ThrowsExactly<InvalidOperationException>(() => child.LogicalOnlyChildren.Add(owner));
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.LogicalOnlyChildren.Add(owner));
        using var root = new DrawingScene();
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.LogicalOnlyChildren.Add(root));
        other.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => owner.LogicalOnlyChildren.Add(other));
        Assert.AreEqual(1, owner.LogicalOnlyChildren.Count);
    }

    [TestMethod]
    public void ParentNotification_SeesCommittedStateAndCanReparent()
    {
        using var first = new Node(); using var second = new Node(); using var child = new Node();
        child.LogicalParentChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewParent, first)) return;
            Assert.IsTrue(first.LogicalChildren.Any(node => ReferenceEquals(node, child)));
            first.LogicalOnlyChildren.Remove(child);
            second.LogicalOnlyChildren.Add(child);
        };
        first.LogicalOnlyChildren.Add(child);
        Assert.AreSame(second, child.LogicalParent);
        Assert.AreEqual(0, first.LogicalChildren.Count);
        Assert.AreEqual(1, second.LogicalChildren.Count);
    }

    [TestMethod]
    public void ClearWithThrowingObserver_StillDetachesAndNotifiesOtherChildren()
    {
        using var owner = new Node(); using var first = new Node(); using var second = new Node();
        owner.LogicalOnlyChildren.Add(first); owner.LogicalOnlyChildren.Add(second);
        first.LogicalParentChanged += (_, _) => throw new InvalidOperationException("observer");
        var notified = false;
        second.LogicalParentChanged += (_, _) => notified = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.LogicalOnlyChildren.Clear());
        Assert.IsTrue(notified);
        Assert.IsNull(first.LogicalParent); Assert.IsNull(second.LogicalParent);
        Assert.AreEqual(0, owner.LogicalChildren.Count);
    }

    [TestMethod]
    public void OwnerDisposal_ReleasesLogicalOwnershipButNotBorrowedChildPresentation()
    {
        var owner = new Node(); using var child = new Node(); using var presenter = new Presenter();
        owner.LogicalOnlyChildren.Add(child); presenter.Children.Add(child);
        owner.Dispose();
        Assert.IsNull(child.LogicalParent);
        Assert.AreSame(presenter, child.VisualParent);
        Assert.IsFalse(child.IsDisposed);
        Assert.AreEqual(0, child.Releases);
    }

    [TestMethod]
    public void AncestryNotifications_ReachLogicalOnlyDescendants()
    {
        using var parent = new Node(); using var owner = new Node(); using var child = new Node();
        owner.LogicalOnlyChildren.Add(child);
        var changes = 0;
        child.AncestryChanged += (_, _) => changes++;
        parent.Children.Add(owner);
        Assert.AreEqual(1, changes);
        parent.Children.Remove(owner);
        Assert.AreEqual(2, changes);
    }

    [TestMethod]
    public void LogicalMembership_UsesReferenceIdentityNotUserEquality()
    {
        using var owner = new Node(); using var first = new EqualNode(); using var second = new EqualNode();
        owner.LogicalOnlyChildren.Add(first); owner.LogicalOnlyChildren.Add(second);
        Assert.AreEqual(1, owner.LogicalOnlyChildren.IndexOf(second));
        owner.LogicalOnlyChildren.Remove(second);
        Assert.AreSame(first, owner.LogicalOnlyChildren.Single());
        Assert.IsNull(second.LogicalParent);
    }

    [TestMethod]
    public void CrossTreePaths_DoNotRecurseIndefinitelyDuringAncestryNotification()
    {
        using var first = new Presenter(); using var second = new Presenter();
        first.LogicalOnlyChildren.Add(second);
        second.Children.Add(first);
        var firstCount = 0; var secondCount = 0;
        first.AncestryChanged += (_, _) => firstCount++;
        second.AncestryChanged += (_, _) => secondCount++;
        first.OnAncestryChanged();
        Assert.AreEqual(1, firstCount);
        Assert.AreEqual(1, secondCount);
        second.Children.Clear();
        first.LogicalOnlyChildren.Clear();
    }
}
