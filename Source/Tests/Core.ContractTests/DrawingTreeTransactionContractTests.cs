using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTreeTransactionContractTests
{
    [TestMethod]
    public void RootCallbackReparentsVisualChild_SkipsStaleAdditionNotification()
    {
        using var first = new DrawingScene(); using var second = new DrawingScene();
        using var child = new DrawingButton();
        first.OnLoaded(); second.OnLoaded();
        var additions = new List<IDrawingElement?>();
        child.VisualParentChanged += (_, e) =>
        {
            if (e.NewParent is not null) additions.Add(e.NewParent);
        };
        child.VisualRootChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewRoot, first)) return;
            first.Children.Remove(child);
            second.Children.Add(child);
        };

        first.Children.Add(child);

        Assert.AreSame(second, child.VisualParent);
        CollectionAssert.AreEqual(new IDrawingElement?[] { second }, additions);
    }

    [TestMethod]
    public void RootCallbackReattachesSameVisualParent_SkipsOldGeneration()
    {
        using var root = new DrawingScene(); using var child = new DrawingButton();
        root.OnLoaded(); root.Children.Add(child);
        var removals = 0;
        child.VisualParentChanged += (_, e) =>
        {
            if (e.NewParent is null) removals++;
        };
        var once = true;
        child.VisualRootChanged += (_, e) =>
        {
            if (e.NewRoot is not null || !once) return;
            once = false;
            root.Children.Add(child);
        };

        root.Children.Remove(child);

        Assert.AreSame(root, child.VisualParent);
        Assert.AreSame(root, child.VisualRoot);
        Assert.AreEqual(0, removals);
    }

    [TestMethod]
    public void RootCallbackReparentsLogicalOnlyChild_SkipsStaleAdditionNotification()
    {
        using var first = new DrawingScene(); using var second = new DrawingScene();
        using var child = new DrawingButton();
        first.OnLoaded(); second.OnLoaded();
        var additions = new List<IDrawingElement?>();
        child.LogicalParentChanged += (_, e) =>
        {
            if (e.NewParent is not null) additions.Add(e.NewParent);
        };
        child.LogicalRootChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.NewRoot, first)) return;
            first.LogicalOnlyChildren.Remove(child);
            second.LogicalOnlyChildren.Add(child);
        };

        first.LogicalOnlyChildren.Add(child);

        Assert.AreSame(second, child.LogicalParent);
        CollectionAssert.AreEqual(new IDrawingElement?[] { second }, additions);
    }

    [TestMethod]
    public void RootCallbackReplacesTemplateParent_SkipsStaleTemplateNotification()
    {
        using var root = new DrawingScene(); using var first = new DrawingButton();
        using var second = new DrawingButton(); using var child = new DrawingButton();
        root.Children.Add(first); root.Children.Add(second); root.OnLoaded();
        var parents = new List<IDrawingElement?>();
        child.TemplatedParentChanged += (_, e) => parents.Add(e.NewParent);
        child.LogicalRootChanged += (_, e) =>
        {
            if (ReferenceEquals(e.NewRoot, root) && ReferenceEquals(child.TemplatedParent, first))
                DrawingTree.SetTemplatedParent(child, second);
        };

        DrawingTree.SetTemplatedParent(child, first);

        Assert.AreSame(second, child.TemplatedParent);
        CollectionAssert.AreEqual(new IDrawingElement?[] { second }, parents);
    }

    [TestMethod]
    public void TwoPhaseRootCommit_ExposesAllSiblingRootsBeforeFirstCallback()
    {
        using var root = new DrawingScene(); using var first = new DrawingButton();
        using var second = new DrawingButton();
        root.Children.Add(first); root.Children.Add(second);
        first.VisualRootChanged += (_, e) =>
        {
            Assert.AreSame(e.NewRoot, second.VisualRoot);
            Assert.AreSame(e.NewRoot, second.LogicalRoot);
        };

        root.OnLoaded(); root.OnUnloaded();
    }
}
