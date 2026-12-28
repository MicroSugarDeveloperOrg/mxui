using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingRootContractTests
{
    private sealed class Presenter : DrawingControl, IDrawingContainer
    {
        public DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public Presenter() => Children = new(this, DrawingChildRelationship.Visual);
    }

    [TestMethod]
    public void DisposingUnrootedPresenterPreservesItsBorrowedChildsIndependentLogicalRoot()
    {
        using var root = new DrawingScene(); using var child = new DrawingButton();
        var presenter = new Presenter();
        root.LogicalOnlyChildren.Add(child); root.OnLoaded();
        presenter.Children.Add(child);
        Assert.IsNull(presenter.VisualRoot); Assert.IsNull(presenter.LogicalRoot);
        Assert.IsNull(child.VisualRoot); Assert.AreSame(root, child.LogicalRoot);
        var changes = 0; child.LogicalRootChanged += (_, _) => changes++;
        presenter.Dispose();
        Assert.AreEqual(0, changes); Assert.AreSame(root, child.LogicalRoot);
        Assert.IsNull(child.VisualParent); Assert.IsFalse(child.IsDisposed);
        root.OnUnloaded(); Assert.AreEqual(1, changes); Assert.IsNull(child.LogicalRoot);
    }

    [TestMethod]
    public void MountAndUnmount_CommitEntireSubtreeBeforeNotificationsAndAreIdempotent()
    {
        using var root = new DrawingScene(); using var child = new DrawingPanel(); using var leaf = new DrawingButton();
        root.Children.Add(child); child.Children.Add(leaf);
        Assert.IsNull(child.VisualRoot);
        var changes = new List<(IDrawingRoot?, IDrawingRoot?)>();
        child.VisualRootChanged += (_, e) =>
        {
            Assert.AreSame(e.NewRoot, leaf.VisualRoot);
            Assert.AreSame(e.NewRoot, leaf.LogicalRoot);
            changes.Add((e.OldRoot, e.NewRoot));
        };
        root.OnLoaded(); root.OnLoaded();
        Assert.AreSame(root, root.VisualRoot);
        Assert.AreSame(root, child.VisualRoot);
        Assert.AreSame(root, child.LogicalRoot);
        Assert.AreEqual(1, changes.Count);
        root.OnUnloaded(); root.OnUnloaded();
        Assert.IsNull(child.VisualRoot);
        Assert.IsNull(child.LogicalRoot);
        Assert.AreEqual(2, changes.Count);
        Assert.AreSame(root, changes[1].Item1);
        Assert.IsNull(changes[1].Item2);
    }

    [TestMethod]
    public void LogicalOnlyContent_GetsLogicalRootWithoutVisualLoaded()
    {
        using var root = new DrawingScene(); using var child = new DrawingButton();
        root.LogicalOnlyChildren.Add(child);
        var loaded = 0; var logicalChanges = 0;
        child.Loaded += (_, _) => loaded++;
        child.LogicalRootChanged += (_, _) => logicalChanges++;
        root.OnLoaded();
        Assert.AreSame(root, child.LogicalRoot);
        Assert.IsNull(child.VisualRoot);
        Assert.AreEqual(0, loaded);
        root.OnUnloaded();
        Assert.IsNull(child.LogicalRoot);
        Assert.AreEqual(2, logicalChanges);
    }

    [TestMethod]
    public void SeparateOwners_CanHaveDifferentMountedRoots()
    {
        using var logicalRoot = new DrawingScene(); using var visualRoot = new DrawingScene();
        using var presenter = new Presenter(); using var child = new DrawingButton();
        visualRoot.Children.Add(presenter); logicalRoot.LogicalOnlyChildren.Add(child); presenter.Children.Add(child);
        logicalRoot.OnLoaded(); visualRoot.OnLoaded();
        Assert.AreSame(logicalRoot, child.LogicalRoot);
        Assert.AreSame(visualRoot, child.VisualRoot);
        logicalRoot.OnUnloaded();
        Assert.IsNull(child.LogicalRoot);
        Assert.AreSame(visualRoot, child.VisualRoot);
        presenter.Children.Remove(child);
        Assert.IsNull(child.VisualRoot);
    }

    [TestMethod]
    public void DetachedTemplateDependent_TracksRootWithoutBeingInAChildCollection()
    {
        using var root = new DrawingScene(); using var owner = new DrawingButton(); using var template = new DrawingButton();
        root.Children.Add(owner);
        DrawingTree.SetTemplatedParent(template, owner);
        var changes = 0;
        template.LogicalRootChanged += (_, _) => changes++;
        root.OnLoaded();
        Assert.AreSame(root, template.LogicalRoot);
        Assert.IsNull(template.VisualRoot);
        root.OnUnloaded();
        Assert.IsNull(template.LogicalRoot);
        Assert.AreEqual(2, changes);
        DrawingTree.SetTemplatedParent(template, null);
        root.OnLoaded();
        Assert.IsNull(template.LogicalRoot);
    }

    [TestMethod]
    public void ReparentDuringRootNotification_DoesNotSendStaleRootToLeaf()
    {
        using var first = new DrawingScene(); using var second = new DrawingScene();
        using var child = new DrawingPanel(); using var leaf = new DrawingButton();
        second.OnLoaded(); first.Children.Add(child); child.Children.Add(leaf);
        var roots = new List<IDrawingRoot?>();
        leaf.VisualRootChanged += (_, e) => roots.Add(e.NewRoot);
        child.VisualRootChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewRoot, first)) return;
            first.Children.Remove(child); second.Children.Add(child);
        };
        first.OnLoaded();
        Assert.AreSame(second, leaf.VisualRoot);
        Assert.IsFalse(roots.Any(root => ReferenceEquals(root, first)));
        Assert.AreSame(second, roots.Last());
    }

    [TestMethod]
    public void ThrowingRootObserver_DoesNotSkipOtherObserversSiblingsOrLoaded()
    {
        using var root = new DrawingScene(); using var first = new DrawingButton(); using var second = new DrawingButton();
        root.Children.Add(first); root.Children.Add(second);
        var otherObserver = false; var sibling = false; var loaded = false;
        first.VisualRootChanged += (_, e) => { if (e.NewRoot is not null) throw new InvalidOperationException("observer"); };
        first.VisualRootChanged += (_, _) => otherObserver = true;
        second.VisualRootChanged += (_, _) => sibling = true;
        second.Loaded += (_, _) => loaded = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => root.OnLoaded());
        Assert.IsTrue(otherObserver); Assert.IsTrue(sibling); Assert.IsTrue(loaded);
        Assert.AreSame(root, second.VisualRoot);
    }

    [TestMethod]
    public void DisposeDuringMount_DetachesAndDoesNotLoadDisposedNode()
    {
        using var root = new DrawingScene(); var child = new DrawingButton();
        root.Children.Add(child);
        var loaded = false;
        child.Loaded += (_, _) => loaded = true;
        child.VisualRootChanged += (_, e) => { if (e.NewRoot is not null) child.Dispose(); };
        root.OnLoaded();
        Assert.IsTrue(child.IsDisposed);
        Assert.IsNull(child.VisualRoot);
        Assert.IsNull(child.LogicalRoot);
        Assert.IsFalse(loaded);
        Assert.AreEqual(0, root.Children.Count);
    }

    [TestMethod]
    public void Clear_CommitsSiblingRootsBeforeFirstDetachCallback()
    {
        using var root = new DrawingScene(); using var first = new DrawingButton(); using var second = new DrawingButton();
        root.Children.Add(first); root.Children.Add(second); root.OnLoaded();
        first.VisualRootChanged += (_, e) =>
        {
            if (e.NewRoot is null) Assert.IsNull(second.VisualRoot);
        };
        root.Children.Clear();
        Assert.IsNull(first.VisualRoot); Assert.IsNull(second.VisualRoot);
    }
}
