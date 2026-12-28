using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Batch-scoped contracts. Compiling this file is not execution or device acceptance.</summary>
[TestClass]
public class DrawingOverlayTreeContractTests
{
    [TestMethod]
    public void DecoratorAndBorderShareBorrowedChildOwnership()
    {
        using var child = new DrawingTextBox(); using var border = new DrawingBorder { Child = child };
        Assert.IsInstanceOfType<DrawingDecorator>(border); Assert.AreSame(border, child.VisualParent);
        border.Dispose(); Assert.IsFalse(child.IsDisposed); Assert.IsNull(child.VisualParent); Assert.IsNull(child.LogicalParent);
    }
    [TestMethod]
    public void AdornerDoesNotReparentTargetAndRemovalDoesNotDisposeDecoration()
    {
        using var scene = new DrawingScene(null); using var scope = new DrawingAdornerDecorator();
        using var button = new DrawingButton(); using var adorner = new DrawingAdorner(button); using var decoration = new DrawingBorder();
        scope.Child = button; scene.Children.Add(scope); adorner.Child = decoration; scope.AdornerLayer.Add(adorner);
        scene.Arrange(new Rect(0, 0, 320, 240)); scope.Arrange(new Rect(0, 0, 200, 60)); scene.OnLoaded();
        button.RenderTransform = DrawingTransform.Rotation(0.1); scene.HitTest(new Point(5, 5));
        Assert.AreSame(scope, button.VisualParent); Assert.AreSame(scope.AdornerLayer, DrawingAdornerLayer.GetAdornerLayer(button));
        Assert.AreEqual(1, scope.AdornerLayer.GetAdorners(button).Count);
        Assert.IsTrue(scope.AdornerLayer.Remove(adorner)); Assert.IsFalse(adorner.IsDisposed); Assert.IsNull(adorner.VisualParent);
    }
    [TestMethod]
    public void FlyoutRejectsUnmountedAnchorsAndRestoresFocusOnEscape()
    {
        using var scene = new DrawingScene(null); using var button = new DrawingButton(); using var flyout = new DrawingFlyout { Content = "内容", Placement = PopupPlacement.Right };
        Assert.IsFalse(flyout.ShowAt(button)); scene.Children.Add(button); button.Flyout = flyout;
        using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 320, 240)); button.Arrange(new Rect(280, 80, 40, 32)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        button.Focus(); Assert.IsTrue(flyout.ShowAt(button)); scene.HitTest(new Point(0, 0));
        Assert.IsTrue(flyout.LayoutRect.Right <= 320); scene.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.IsFalse(flyout.IsOpen); Assert.AreSame(button, scene.FocusedElement);
    }
    [TestMethod]
    public void ExplicitTreePreservesExpansionAndTracksObservableChildren()
    {
        using var tree = new DrawingTreeView(); using var root = new DrawingTreeViewItem { Header = "Root", IsExpanded = true };
        using var branch = new DrawingTreeViewItem { Header = "Branch", IsExpanded = true }; using var leaf = new DrawingTreeViewItem { Header = "Leaf" };
        branch.Items.Add(leaf); root.Items.Add(branch); tree.Items.Add(root);
        Assert.AreEqual(3, tree.VisibleItemCount); root.IsExpanded = false; Assert.AreEqual(1, tree.VisibleItemCount);
        root.IsExpanded = true; Assert.AreEqual(3, tree.VisibleItemCount); tree.SelectedItem = leaf;
        root.IsExpanded = false; Assert.AreSame(leaf, tree.SelectedItem);
        branch.Items.Remove(leaf); Assert.IsNull(tree.SelectedItem);
        root.IsExpanded = true; Assert.AreEqual(2, tree.VisibleItemCount);
        tree.Dispose(); Assert.IsFalse(root.IsDisposed); Assert.IsNull(root.LogicalParent);
    }
    [TestMethod]
    public void GeneratedPageUsesStaticTreeDataTemplateAndBrushBasedDefaultThemes()
    {
        using var page = new RenderSampleOverlayTree(4);
        Assert.IsInstanceOfType<DrawingTreeDataTemplate>(page.DataTree.ItemTemplate);
        Assert.AreEqual(3, page.DataTree.VisibleItemCount);
        var roots = (ObservableCollection<RenderSampleTreeNode>)page.DataTree.ItemsSource!;
        page.DataTree.SetIsExpanded(roots[0].Children[0], true); Assert.AreEqual(1003, page.DataTree.VisibleItemCount);
        page.DataTree.SetIsExpanded(roots[0], false); page.DataTree.SetIsExpanded(roots[0], true); Assert.AreEqual(1003, page.DataTree.VisibleItemCount);
    }
}
