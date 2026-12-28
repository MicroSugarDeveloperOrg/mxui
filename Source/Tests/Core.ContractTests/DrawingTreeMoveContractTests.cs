using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTreeMoveContractTests
{
    private sealed class Node : DrawingPanel
    {
        static Node() { }
        internal static readonly BindableProperty ToneProperty =
            BindableProperty.Create<Node, int>("MoveInheritedTone", 1, inherits: true);
    }

    private sealed class Presenter : DrawingControl, IDrawingContainer
    {
        public DrawingElementCollection Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public Presenter() => Children = new(this, DrawingChildRelationship.Visual);
    }

    private sealed class RejectingNode : DrawingPanel, IDrawingElement
    {
        internal IDrawingElement? RejectVisualOwner;
        internal IDrawingElement? RejectLogicalOwner;
        IDrawingElement? IDrawingElement.VisualParent =>
            ReferenceEquals(DrawingTree.GetVisualParent(this), RejectVisualOwner)
                ? null : DrawingTree.GetVisualParent(this);
        IDrawingElement? IDrawingElement.LogicalParent =>
            ReferenceEquals(DrawingTree.GetLogicalParent(this), RejectLogicalOwner)
                ? null : DrawingTree.GetLogicalParent(this);
    }

    [TestMethod]
    public void CrossCollectionMoveInvalidatesBothWarmSnapshotsBeforeNotifications()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var child = new DrawingButton { Theme = null };
        first.Children.Add(child);
        var oldSource = first.Children.GetSnapshot();
        var oldSourcePaint = first.Children.GetPaintOrder();
        var oldDestination = second.Children.GetSnapshot();
        second.Children.GetPaintOrder();
        child.VisualParentChanged += (_, args) =>
        {
            if (!ReferenceEquals(args.NewParent, second)) return;
            Assert.AreEqual(0, first.Children.GetSnapshot().Length);
            Assert.AreEqual(0, first.Children.GetPaintOrder().Length);
            Assert.AreSame(child, second.Children.GetSnapshot().Single());
            Assert.AreSame(child, second.Children.GetPaintOrder().Single());
        };
        DrawingTree.MoveVisual(child, second.Children, 0);
        Assert.AreSame(child, oldSource.Single(), "Snapshots already in use remain stable.");
        Assert.AreSame(child, oldSourcePaint.Single());
        Assert.AreEqual(0, oldDestination.Length);
    }

    [TestMethod]
    public void VisualMove_CommitsBothCollectionsAndBothRootsBeforeParentNotification()
    {
        using var firstRoot = new DrawingScene(); using var secondRoot = new DrawingScene();
        using var first = new Node(); using var second = new Node(); using var child = new Node();
        firstRoot.Children.Add(first); secondRoot.Children.Add(second);
        first.Children.Add(child);
        firstRoot.OnLoaded(); secondRoot.OnLoaded();
        var parentEvents = 0;
        child.VisualParentChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewParent, second)) return;
            parentEvents++;
            Assert.AreSame(first, e.OldParent); Assert.AreSame(second, e.NewParent);
            Assert.AreEqual(0, first.Children.Count);
            Assert.AreSame(child, second.Children.Single());
            Assert.AreSame(secondRoot, child.VisualRoot);
            Assert.AreSame(secondRoot, child.LogicalRoot);
        };
        var loaded = 0; var unloaded = 0;
        child.Loaded += (_, _) => loaded++;
        child.Unloaded += (_, _) => unloaded++;

        DrawingTree.MoveVisual(child, second.Children, 0);

        Assert.AreEqual(1, parentEvents);
        Assert.AreEqual(1, loaded); Assert.AreEqual(1, unloaded);
        Assert.AreSame(second, child.VisualParent);
        Assert.AreSame(second, child.LogicalParent);
    }

    [TestMethod]
    public void VisualMoveWithinSameRoot_DoesNotReloadChild()
    {
        using var root = new DrawingScene(); using var first = new DrawingPanel();
        using var second = new DrawingPanel(); using var child = new DrawingButton();
        root.Children.Add(first); root.Children.Add(second); first.Children.Add(child);
        root.OnLoaded();
        var loaded = 0; var unloaded = 0;
        child.Loaded += (_, _) => loaded++;
        child.Unloaded += (_, _) => unloaded++;

        DrawingTree.MoveVisual(child, second.Children, 0);

        Assert.AreSame(root, child.VisualRoot);
        Assert.AreEqual(0, loaded); Assert.AreEqual(0, unloaded);
        Assert.AreEqual(0, first.Children.Count);
        Assert.AreEqual(1, second.Children.Count);
    }

    [TestMethod]
    public void VisualOnlyMove_PreservesIndependentLogicalOwner()
    {
        using var owner = new Node(); using var first = new Presenter();
        using var second = new Presenter(); using var child = new Node();
        owner.LogicalOnlyChildren.Add(child); first.Children.Add(child);
        owner.SetValue(Node.ToneProperty, 7);

        DrawingTree.MoveVisual(child, second.Children, 0);

        Assert.AreSame(owner, child.LogicalParent);
        Assert.AreSame(second, child.VisualParent);
        Assert.AreEqual(7, child.GetValue(Node.ToneProperty));
    }

    [TestMethod]
    public void LogicalMove_PreservesVisualPresentationAndUpdatesInheritance()
    {
        using var first = new Node(); using var second = new Node();
        using var presenter = new Presenter(); using var child = new Node();
        first.SetValue(Node.ToneProperty, 3); second.SetValue(Node.ToneProperty, 9);
        first.LogicalOnlyChildren.Add(child); presenter.Children.Add(child);
        var changes = new List<(IDrawingElement?, IDrawingElement?)>();
        child.LogicalParentChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewParent, second)) return;
            Assert.AreEqual(0, first.LogicalOnlyChildren.Count);
            Assert.AreSame(child, second.LogicalOnlyChildren.Single());
            Assert.AreEqual(9, child.GetValue(Node.ToneProperty));
            changes.Add((e.OldParent, e.NewParent));
        };

        DrawingTree.MoveLogical(child, second.LogicalOnlyChildren, 0);

        Assert.AreSame(presenter, child.VisualParent);
        Assert.AreEqual(1, presenter.Children.Count);
        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual((first, second), changes.Single());
    }

    [TestMethod]
    public void InvalidMove_LeavesBothCollectionsAndLinksUntouched()
    {
        using var first = new DrawingPanel(); using var second = new DrawingPanel();
        using var otherOwner = new DrawingPanel(); using var child = new DrawingButton();
        first.Children.Add(child);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTree.MoveVisual(child, second.Children, 2));
        Assert.AreSame(first, child.VisualParent);
        Assert.AreSame(first, child.LogicalParent);
        Assert.AreEqual(1, first.Children.Count); Assert.AreEqual(0, second.Children.Count);

        using var presenter = new Presenter(); using var foreign = new DrawingButton();
        otherOwner.LogicalOnlyChildren.Add(foreign); presenter.Children.Add(foreign);
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingTree.MoveVisual(foreign, second.Children, 0));
        Assert.AreSame(presenter, foreign.VisualParent);
        Assert.AreSame(otherOwner, foreign.LogicalParent);
    }

    [TestMethod]
    public void ReorderWithinCollection_PreservesParentAndRaisesNoParentEvent()
    {
        using var owner = new DrawingPanel(); using var first = new DrawingButton();
        using var second = new DrawingButton(); using var third = new DrawingButton();
        owner.Children.Add(first); owner.Children.Add(second); owner.Children.Add(third);
        var notifications = 0;
        first.VisualParentChanged += (_, _) => notifications++;
        DrawingTree.MoveVisual(first, owner.Children, 2);
        CollectionAssert.AreEqual(new IDrawingElement[] { second, third, first }, owner.Children.ToArray());
        Assert.AreEqual(0, notifications);
        using var logical = new DrawingPanel(); using var a = new DrawingButton(); using var b = new DrawingButton();
        logical.LogicalOnlyChildren.Add(a); logical.LogicalOnlyChildren.Add(b);
        DrawingTree.MoveLogical(a, logical.LogicalOnlyChildren, 1);
        CollectionAssert.AreEqual(new IDrawingElement[] { b, a }, logical.LogicalOnlyChildren.ToArray());
    }

    [TestMethod]
    public void ReentrantRootCallback_SkipsStaleMoveParentNotification()
    {
        using var firstRoot = new DrawingScene(); using var secondRoot = new DrawingScene();
        using var thirdRoot = new DrawingScene(); using var child = new DrawingButton();
        firstRoot.Children.Add(child);
        firstRoot.OnLoaded(); secondRoot.OnLoaded(); thirdRoot.OnLoaded();
        var additions = new List<IDrawingElement?>();
        child.VisualParentChanged += (_, e) => { if (e.NewParent is not null) additions.Add(e.NewParent); };
        child.VisualRootChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewRoot, secondRoot)) return;
            DrawingTree.MoveVisual(child, thirdRoot.Children, 0);
        };

        DrawingTree.MoveVisual(child, secondRoot.Children, 0);

        Assert.AreSame(thirdRoot, child.VisualParent);
        CollectionAssert.AreEqual(new IDrawingElement?[] { thirdRoot }, additions);
    }

    [TestMethod]
    public void VisualDestinationRejectsChild_RestoresOriginalIndexLinksAndSubscriptions()
    {
        using var source = new DrawingPanel(); using var destination = new DrawingPanel();
        using var before = new DrawingButton(); using var child = new RejectingNode();
        using var after = new DrawingButton();
        source.Children.Add(before); source.Children.Add(child); source.Children.Add(after);
        child.RejectVisualOwner = destination;
        var transitions = 0;
        child.VisualParentChanged += (_, _) => transitions++;

        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingTree.MoveVisual(child, destination.Children, 0));

        CollectionAssert.AreEqual(new IDrawingElement[] { before, child, after }, source.Children.ToArray());
        Assert.AreEqual(0, destination.Children.Count);
        Assert.AreSame(source, child.VisualParent);
        Assert.AreSame(source, child.LogicalParent);
        Assert.AreEqual(0, transitions);
        destination.Children.Add(new DrawingButton()); // structural guard was released
    }

    [TestMethod]
    public void LogicalDestinationRejectsChild_RestoresOwnershipAndVisualPresentation()
    {
        using var source = new DrawingPanel(); using var destination = new DrawingPanel();
        using var presenter = new Presenter(); using var child = new RejectingNode();
        source.LogicalOnlyChildren.Add(child); presenter.Children.Add(child);
        child.RejectLogicalOwner = destination;
        var transitions = 0;
        child.LogicalParentChanged += (_, _) => transitions++;

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingTree.MoveLogical(child, destination.LogicalOnlyChildren, 0));

        Assert.AreSame(source, child.LogicalParent);
        Assert.AreSame(presenter, child.VisualParent);
        Assert.AreEqual(1, source.LogicalOnlyChildren.Count);
        Assert.AreEqual(0, destination.LogicalOnlyChildren.Count);
        Assert.AreEqual(0, transitions);
    }

    [TestMethod]
    public void MovingFromOrdinaryContainerToVisualPresenter_ReleasesOldLogicalOwnership()
    {
        using var owner = new Node(); using var presenter = new Presenter(); using var child = new Node();
        owner.SetValue(Node.ToneProperty, 7);
        owner.Children.Add(child);
        Assert.AreEqual(7, child.GetValue(Node.ToneProperty));

        DrawingTree.MoveVisual(child, presenter.Children, 0);

        Assert.IsNull(child.LogicalParent);
        Assert.AreSame(presenter, child.VisualParent);
        Assert.AreEqual(1, child.GetValue(Node.ToneProperty));
        Assert.AreEqual(0, owner.LogicalChildren.Count);
    }

    [TestMethod]
    public void RootCallbackMovesLogicalChildAgain_SkipsIntermediateParentNotification()
    {
        using var first = new DrawingScene(); using var second = new DrawingScene();
        using var third = new DrawingScene(); using var child = new DrawingButton();
        first.LogicalOnlyChildren.Add(child);
        first.OnLoaded(); second.OnLoaded(); third.OnLoaded();
        var additions = new List<IDrawingElement?>();
        child.LogicalParentChanged += (_, e) => { if (e.NewParent is not null) additions.Add(e.NewParent); };
        child.LogicalRootChanged += (_, e) =>
        {
            if (ReferenceEquals(e.NewRoot, second))
                DrawingTree.MoveLogical(child, third.LogicalOnlyChildren, 0);
        };

        DrawingTree.MoveLogical(child, second.LogicalOnlyChildren, 0);

        Assert.AreSame(third, child.LogicalParent);
        CollectionAssert.AreEqual(new IDrawingElement?[] { third }, additions);
    }
}
