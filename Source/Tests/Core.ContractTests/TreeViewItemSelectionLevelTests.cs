using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TreeViewItemSelectionLevelTests
{
    [TestMethod]
    public void LevelFollowsTheNodesPositionIncludingMoves()
    {
        using var root = new DrawingTreeViewItem { Header = "root", IsExpanded = true };
        using var branch = new DrawingTreeViewItem { Header = "branch", IsExpanded = true };
        using var leaf = new DrawingTreeViewItem { Header = "leaf" };
        branch.Items.Add(leaf); root.Items.Add(branch);
        using var tree = new DrawingTreeView(); tree.Items.Add(root);
        Assert.AreEqual(0, root.Level); Assert.AreEqual(1, branch.Level); Assert.AreEqual(2, leaf.Level, "A subtree built before attachment updates on attach.");
        Assert.IsTrue(tree.TryMoveItem(leaf, null, 1));
        Assert.AreEqual(0, leaf.Level, "Moved to the root.");
        root.Items.Remove(branch); Assert.AreEqual(0, branch.Level);
    }

    [TestMethod]
    public void IsSelectedMirrorsTheTreeAndSelectsWhenSet()
    {
        using var root = new DrawingTreeViewItem { Header = "root", IsExpanded = true };
        using var a = new DrawingTreeViewItem { Header = "a" }; using var b = new DrawingTreeViewItem { Header = "b" };
        root.Items.Add(a); root.Items.Add(b);
        using var tree = new DrawingTreeView(); tree.Items.Add(root);
        var notified = new List<string?>(); a.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        tree.SelectedItem = a;
        Assert.IsTrue(a.IsSelected); Assert.IsFalse(b.IsSelected); CollectionAssert.Contains(notified, nameof(DrawingTreeViewItem.IsSelected));
        b.IsSelected = true;
        Assert.AreSame(b, tree.SelectedItem, "Setting the node selects it in its tree."); Assert.IsFalse(a.IsSelected);
        b.IsSelected = false;
        Assert.IsNull(tree.SelectedItem); Assert.IsFalse(b.IsSelected);
    }

    [TestMethod]
    public void MultipleSelectionFlagsEverySelectedNode()
    {
        using var root = new DrawingTreeViewItem { Header = "root", IsExpanded = true };
        using var a = new DrawingTreeViewItem { Header = "a" }; using var b = new DrawingTreeViewItem { Header = "b" };
        root.Items.Add(a); root.Items.Add(b);
        using var tree = new DrawingTreeView { SelectionMode = SelectionMode.Multiple }; tree.Items.Add(root);
        tree.SelectItem(a); tree.SelectItem(b, toggle: true);
        Assert.IsTrue(a.IsSelected && b.IsSelected);
        a.IsSelected = false;
        CollectionAssert.AreEqual(new object[] { b }, tree.SelectedItems.ToArray()); Assert.IsTrue(b.IsSelected);
    }
}
