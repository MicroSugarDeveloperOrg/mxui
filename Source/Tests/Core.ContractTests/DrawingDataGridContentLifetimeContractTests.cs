using MicroSugar.Mxui.DrawControls;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridContentLifetimeContractTests
{
    private sealed class PartOwner : DrawingTemplatedControl
    {
        public DrawingTextBlock Part { get; } = new();
        public int Removals;
        public bool FailRemoval;
        public PartOwner()
        {
            Theme = null;
            Template = new DrawingControlTemplate(_ => Part, context => context.RegisterName("PART_Probe", Part));
        }
        protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs args)
        {
            Removals++;
            Assert.IsTrue(IsDisposed, "Factory-owned content must retire before its ancestry is withdrawn.");
            Assert.IsFalse(Part.IsDisposed, "A nested control must receive its own live template parts.");
            Assert.AreSame(Part, args.NameScope.Find("PART_Probe"));
            Assert.IsTrue(TryFindResource("owned-accent", out var value));
            Assert.AreEqual("accent", value);
            if (FailRemoval) throw new InvalidOperationException("Third-party cleanup failed");
        }
    }

    private sealed class ContentTree
    {
        public DrawingPanel Root { get; } = new();
        public DrawingPanel Nested { get; } = new();
        public PartOwner Owner { get; } = new();
        public DrawingTextBlock Peer { get; } = new();
        public DrawingPanel Borrowed { get; } = new();
        public DrawingContentPresenter Presenter { get; }
        public ContentTree(bool failRemoval = false)
        {
            Owner.FailRemoval = failRemoval;
            Presenter = new DrawingContentPresenter { Content = Borrowed };
            Nested.Children.Add(Owner); Nested.Children.Add(Peer); Nested.Children.Add(Presenter);
            Root.Children.Add(Nested);
            Root.VisualParentChanged += (_, args) =>
            {
                if (args.NewParent is null && args.OldParent is not null)
                    Assert.IsTrue(Root.IsDisposed, "Do not detach a still-live owned tree before retiring it.");
            };
        }
        public void AssertRetired()
        {
            Assert.IsTrue(Root.IsDisposed); Assert.IsTrue(Nested.IsDisposed); Assert.IsTrue(Owner.IsDisposed); Assert.IsTrue(Owner.Part.IsDisposed);
            Assert.IsTrue(Peer.IsDisposed); Assert.IsTrue(Presenter.IsDisposed); Assert.AreEqual(1, Owner.Removals);
            Assert.IsFalse(Borrowed.IsDisposed); Assert.IsNull(Borrowed.VisualParent); Assert.IsNull(Borrowed.LogicalParent);
            Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
            Borrowed.Dispose();
        }
    }

    [TestMethod]
    [DataRow("cell")]
    [DataRow("details")]
    [DataRow("editor")]
    public void GeneratedContentRetiresAttachedWithoutDestroyingNestedPartsOrBorrowedChildren(string kind)
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2);
        var grid = mounted.Grid; grid.Resources["owned-accent"] = "accent";
        var tree = new ContentTree();
        var template = new DrawingDataTemplate(_ => tree.Root);
        if (kind == "cell")
        {
            grid.Columns[0].CellTemplate = template;
            Assert.AreSame(tree.Root, mounted.Part.FindCell(0, 0)!.Content);
            grid.Columns[0].CellTemplate = null;
        }
        else if (kind == "details")
        {
            grid.RowDetailsTemplate = template; grid.SetRowDetailsExpanded(0, true);
            Assert.IsNotNull(tree.Root.VisualParent);
            grid.SetRowDetailsExpanded(0, false);
        }
        else
        {
            grid.Columns[0].CellEditingTemplate = template; grid.Select(0);
            Assert.IsTrue(grid.BeginEdit()); Assert.AreSame(tree.Root, mounted.Part.FindCell(0, 0)!.Content);
            grid.CancelEdit(); Assert.IsFalse(grid.IsEditing); Assert.IsFalse(mounted.Part.FindCell(0, 0)!.IsEditing);
        }
        tree.AssertRetired();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DirectTemplatedContentRootRetiresItsOwnPartsEvenWhenCleanupThrows(bool failRemoval)
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2);
        var grid = mounted.Grid; grid.Resources["owned-accent"] = "accent";
        var root = new PartOwner { FailRemoval = failRemoval };
        grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ => root);
        Assert.AreSame(root, mounted.Part.FindCell(0, 0)!.Content);
        if (failRemoval) Assert.Throws<InvalidOperationException>(() => grid.Columns[0].CellTemplate = null);
        else grid.Columns[0].CellTemplate = null;
        Assert.IsTrue(root.IsDisposed); Assert.IsTrue(root.Part.IsDisposed); Assert.AreEqual(1, root.Removals);
        Assert.IsNull(root.VisualParent); Assert.IsNull(root.LogicalParent);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    [TestMethod]
    public void ThrowingGeneratedCleanupStillRetiresEveryRowCellAndGridPart()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" }, new Row { Name = "B" } }, 2);
        var grid = mounted.Grid; grid.Resources["owned-accent"] = "accent";
        var trees = new List<ContentTree>();
        grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ =>
        {
            var tree = new ContentTree(trees.Count == 0); trees.Add(tree); return tree.Root;
        });
        var parts = DrawingTemplatedControl.EnumerateGeneratedTree(grid).ToArray();
        var failure = Assert.Throws<InvalidOperationException>(grid.Dispose);
        Assert.AreEqual("Third-party cleanup failed", failure.Message);
        Assert.IsTrue(parts.All(part => part.IsDisposed)); Assert.AreEqual(0, mounted.Scene.Children.Count);
        Assert.AreEqual(2, trees.Count);
        foreach (var tree in trees) tree.AssertRetired();
    }

    [TestMethod]
    public void ThrowingEditorCleanupDoesNotLeaveTheGridInCancelingOrEditingState()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2);
        var grid = mounted.Grid; grid.Resources["owned-accent"] = "accent";
        var tree = new ContentTree(failRemoval: true);
        grid.Columns[0].CellEditingTemplate = new DrawingDataTemplate(_ => tree.Root); grid.Select(0);
        Assert.IsTrue(grid.BeginEdit());
        Assert.Throws<InvalidOperationException>(grid.CancelEdit);
        Assert.IsFalse(grid.IsEditing); Assert.IsFalse(mounted.Part.FindCell(0, 0)!.IsEditing); tree.AssertRetired();
        grid.Columns[0].CellEditingTemplate = null;
        Assert.IsTrue(grid.BeginEdit()); grid.CancelEdit(); Assert.IsFalse(grid.IsEditing);
    }
}
