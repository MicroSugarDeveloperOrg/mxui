using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: TreeView.AutoScrollToSelectedItem scrolls a selection set in code into view.</summary>
[TestClass]
public class P4TreeViewAutoScrollContractTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectedItemSetInCodeIsScrolledIntoView(bool autoScroll)
    {
        using var scene = new DrawingScene();
        var items = Enumerable.Range(0, 200).Select(i => "Item " + i).ToArray();
        using var tree = new DrawingTreeView { ItemsSource = items, Height = 200, AutoScrollToSelectedItem = autoScroll };
        scene.Children.Add(tree); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 300, 200)); tree.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded(); scene.UpdateLayout();
        var viewer = DrawingTemplatedControl.EnumerateGeneratedTree(tree).OfType<DrawingScrollViewer>().First();
        Assert.AreEqual(0, viewer.VerticalOffset);

        tree.SelectedItem = items[150];
        scene.UpdateLayout();
        if (autoScroll) Assert.IsTrue(viewer.VerticalOffset > 0, "The selected row is brought into view.");
        else Assert.AreEqual(0, viewer.VerticalOffset, "AutoScrollToSelectedItem=false leaves the viewport alone.");
    }
}
