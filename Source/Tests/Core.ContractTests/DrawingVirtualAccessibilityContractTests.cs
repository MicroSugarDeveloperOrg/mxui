using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingVirtualAccessibilityContractTests
{
    [TestMethod]
    public void NativeIndexedQueriesAndTextSearchKeepOffscreenItemsLogical()
    {
        using var scene = new DrawingScene(null);
        var source = new ObservableCollection<string>(Enumerable.Range(0, 10000).Select(index => "item " + index));
        using var list = new DrawingListBox { Theme = null, ItemsSource = source };
        scene.Children.Add(list); list.Arrange(new Rect(0, 0, 100, 100));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var owner = bridge.Snapshot().Single(); var visible = bridge.Snapshot().Count;
        Assert.AreEqual(10000, bridge.GetNativeChildCount(owner.Id));
        var last = bridge.GetNativeChild(owner.Id, 9999);
        Assert.AreEqual(9999, bridge.GetNativeChildIndex(owner.Id, last));
        Assert.AreEqual(0, bridge.GetNativeChild(owner.Id, -1));
        Assert.AreEqual(0, bridge.GetNativeChild(owner.Id, 10000));
        CollectionAssert.AreEqual(new[] { last }, bridge.FindByText(owner.Id, "ITEM 9999"));
        Assert.AreEqual(2, bridge.FindByText(owner.Id, "item", maximumResults: 2).Length);
        CollectionAssert.AreEqual(Array.Empty<int>(), bridge.FindByText(owner.Id, "item 9999", maximumVisited: 5));
        Assert.AreEqual(visible, bridge.Snapshot().Count, "Native queries do not create drawing controls.");
        source.RemoveAt(0);
        Assert.AreEqual(-1, bridge.GetNativeChildIndex(owner.Id, last));
        Assert.IsFalse(bridge.TryGetNode(last, out _));
    }

    [TestMethod]
    public void NativeSearchRejectsResultsWhenNameGetterRetiresRoot()
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { Theme = null, ItemsSource = new[] { "one", "two" } };
        scene.Children.Add(list); list.Arrange(new Rect(0, 0, 100, 100));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var owner = bridge.Snapshot().Single();
        list.SemanticItemNameSelector = item => { scene.Children.Remove(list); return item as string; };
        CollectionAssert.AreEqual(Array.Empty<int>(), bridge.FindByText(owner.Id, "one"));
    }
    [TestMethod]
    public void OffscreenQuerySelectionAndEnumerationDoNotRealizeTemplatesOrMoveViewport()
    {
        using var scene = new DrawingScene(null);
        var source = new ObservableCollection<string>(Enumerable.Range(0, 10000).Select(index => "item " + index));
        using var list = new DrawingListBox { ItemsSource = source, SelectionMode = SelectionMode.Multiple };
        using var styles = AntDesignStyles.Attach(scene); scene.Children.Add(list); scene.OnLoaded();
        scene.Measure(300, 180); scene.Arrange(new Rect(0,0,300,180));
        list.Measure(300,180); list.Arrange(new Rect(0,0,300,180));
        using var bridge = new DrawingSemanticBridge(() => {}); bridge.SetRoot(scene);
        var owner = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.List);
        var visible = bridge.Snapshot().Count;
        var id = bridge.GetVirtualSelectionItem(owner.Id, 9999);
        Assert.IsTrue(id > 0); Assert.IsTrue(bridge.TryGetNode(id, out var item)); Assert.IsTrue(item.IsVirtual);
        Assert.AreEqual("item 9999", item.Name); Assert.IsTrue(item.Bounds.IsEmpty);
        Assert.AreEqual(0,bridge.GetChildCount(id), "A plain virtual item must not enumerate the owner as its own children.");
        var children = bridge.GetChildren(owner.Id);
        Assert.AreEqual(10000,children.Count(child => bridge.TryGetNode(child,out var node) && node.SelectionOwnerId == owner.Id));
        Assert.IsTrue(children.All(child => bridge.GetParent(child) == owner.Id));
        foreach (var realized in bridge.Snapshot().Where(node => node.SelectionOwnerId == owner.Id))
        {
            Assert.AreEqual(owner.Id,bridge.GetParent(realized.Id));
            Assert.IsFalse(bridge.GetChildren(realized.ParentId).Contains(realized.Id) && realized.ParentId != owner.Id,
                "Template wrappers must not enumerate an item that belongs to the logical native owner.");
        }
        CollectionAssert.AreEqual(Array.Empty<int>(),bridge.GetChildren(id));
        Assert.IsTrue(bridge.SelectItem(id, true)); CollectionAssert.AreEqual(new[] {9999}, list.SelectedIndexes.ToArray());
        CollectionAssert.AreEqual(new[] {id}, bridge.GetSelection(owner.Id)); Assert.AreEqual(visible, bridge.Snapshot().Count);
        Assert.AreEqual(id, bridge.FindItem(owner.Id, name: "item 9999"));
        list.InvalidateVisual(); Assert.AreEqual(id, bridge.GetVirtualSelectionItem(owner.Id, 9999));
        source.RemoveAt(0); Assert.IsFalse(bridge.SelectItem(id, true), "Source mutations retire occurrence IDs.");
        Assert.IsTrue(bridge.SetSelectionAll(owner.Id, true)); Assert.AreEqual(9999, list.SelectedIndexes.Count);
        Assert.IsTrue(bridge.SetSelectionAll(owner.Id, false)); Assert.AreEqual(0, list.SelectedIndexes.Count);
    }
    [TestMethod]
    public void CollapsedLoadedTreeSelectionsRemainQueryableWithoutExpansionOrLoading()
    {
        using var scene = new DrawingScene(null); using var parent = new DrawingTreeViewItem {Header="parent"};
        using var leaf = new DrawingTreeViewItem {Header="leaf"}; parent.Items.Add(leaf);
        using var tree = new DrawingTreeView { SelectionMode=SelectionMode.Multiple }; tree.Items.Add(parent);
        using var styles=AntDesignStyles.Attach(scene); scene.Children.Add(tree); scene.OnLoaded(); scene.Measure(300,180); scene.Arrange(new Rect(0,0,300,180));
        tree.Measure(300,180); tree.Arrange(new Rect(0,0,300,180));
        using var bridge=new DrawingSemanticBridge(() => {}); bridge.SetRoot(scene);
        var owner=bridge.Snapshot().Single(node=>node.Role==DrawingSemanticRole.Tree);
        var leafId=bridge.GetVirtualSelectionItem(owner.Id,1);
        var parentId=bridge.GetVirtualSelectionItem(owner.Id,0);
        CollectionAssert.Contains(bridge.GetChildren(owner.Id),parentId);
        Assert.AreEqual(owner.Id,bridge.GetParent(parentId));
        Assert.AreEqual(parentId,bridge.GetParent(leafId));
        CollectionAssert.AreEqual(new[]{leafId},bridge.GetChildren(parentId));
        CollectionAssert.AreEqual(Array.Empty<int>(),bridge.GetChildren(leafId));
        Assert.IsFalse(parent.IsExpanded, "Native child enumeration must not expand the tree.");
        Assert.IsTrue(bridge.SelectItem(leafId,true)); Assert.IsFalse(parent.IsExpanded); Assert.AreEqual(1,tree.VisibleItemCount);
        var selected=bridge.GetSelection(owner.Id); CollectionAssert.AreEqual(new[]{leafId},selected);
        Assert.IsTrue(bridge.TryGetNode(leafId,out var node)); Assert.AreEqual(2,node.HierarchyState!.Value.Level);
        Assert.IsFalse(bridge.SetExpanded(leafId,true)); Assert.IsTrue(bridge.Realize(leafId)); Assert.IsTrue(parent.IsExpanded);
    }
    [TestMethod]
    public void LogicalTreeEnumerationPreservesIndependentHeaderInputs()
    {
        using var scene = new DrawingScene(null);
        using var action = new DrawingButton { Content = "header action" };
        using var parent = new DrawingTreeViewItem { Header = action };
        using var leaf = new DrawingTreeViewItem { Header = "leaf" };
        parent.Items.Add(leaf);
        using var tree = new DrawingTreeView(); tree.Items.Add(parent);
        using var styles = AntDesignStyles.Attach(scene); scene.Children.Add(tree); scene.OnLoaded();
        scene.Measure(300,180); scene.Arrange(new Rect(0,0,300,180));
        tree.Measure(300,180); tree.Arrange(new Rect(0,0,300,180));
        using var bridge = new DrawingSemanticBridge(() => {}); bridge.SetRoot(scene);
        var snapshot = bridge.Snapshot();
        var owner = snapshot.Single(node => node.Role == DrawingSemanticRole.Tree);
        var parentId = bridge.GetVirtualSelectionItem(owner.Id,0);
        var leafId = bridge.GetVirtualSelectionItem(owner.Id,1);
        var button = snapshot.Single(node => node.Role == DrawingSemanticRole.Button && node.Name == "header action");
        Assert.AreEqual(parentId,button.ParentId);
        var children = bridge.GetChildren(parentId);
        CollectionAssert.Contains(children,leafId);
        CollectionAssert.Contains(children,button.Id);
        Assert.AreEqual(children.Length,children.Distinct().Count());
        Assert.AreEqual(children.Length, bridge.GetNativeChildCount(parentId));
        for (var i = 0; i < children.Length; i++) CollectionAssert.Contains(children, bridge.GetNativeChild(parentId, i));
        Assert.AreEqual(0, bridge.GetNativeChild(parentId, children.Length), "Independent header inputs must appear only once.");
        Assert.IsFalse(parent.IsExpanded);
    }
    [TestMethod]
    public void RootMutationDuringLogicalChildQueryDoesNotPublishRetiredIds()
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { Theme = null, ItemsSource = new[]{"one","two"} };
        var retire = false;
        list.SemanticItemNameSelector = value => {
            if (retire) { retire = false; scene.Children.Remove(list); }
            return value as string;
        };
        scene.Children.Add(list); list.Arrange(new Rect(0,0,100,100));
        using var bridge = new DrawingSemanticBridge(() => {}); bridge.SetRoot(scene);
        var owner = bridge.Snapshot().Single();
        var id = bridge.GetVirtualSelectionItem(owner.Id,0);
        retire = true;
        CollectionAssert.AreEqual(Array.Empty<int>(),bridge.GetChildren(owner.Id));
        Assert.IsFalse(bridge.TryGetNode(id,out _));
    }
    [TestMethod]
    public void ScrollSemanticsValidateBothAxesBeforeChangingAnything()
    {
        using var scroll=new DrawingScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Auto }; using var content=new DrawingBorder {MinWidth=1000,MinHeight=1000};
        scroll.Content=content; scroll.Measure(200,100); scroll.Arrange(new Rect(0,0,200,100));
        Assert.IsTrue(scroll.SetSemanticScrollPercent(50,50)); var before=(scroll.HorizontalOffset,scroll.VerticalOffset);
        Assert.IsFalse(scroll.SetSemanticScrollPercent(30,double.NaN)); Assert.AreEqual(before,(scroll.HorizontalOffset,scroll.VerticalOffset));
        Assert.IsTrue(scroll.ScrollSemantic(DrawingSemanticScrollAmount.None,DrawingSemanticScrollAmount.LargeIncrement));
        Assert.AreEqual(before.Item1,scroll.HorizontalOffset); Assert.IsTrue(scroll.VerticalOffset>before.Item2);
    }
    [TestMethod]
    public void DisabledAndRequiredSourcesRejectVirtualSelectionWrites()
    {
        using var scene=new DrawingScene(null); using var list=new DrawingListBox {Theme=null,ItemsSource=new[]{"one","two"},SelectionMode=SelectionMode.AlwaysSelected};
        scene.Children.Add(list); list.Arrange(new Rect(0,0,100,100)); using var bridge=new DrawingSemanticBridge(()=>{}); bridge.SetRoot(scene);
        var owner=bridge.Snapshot().Single(); var id=bridge.GetVirtualSelectionItem(owner.Id,0);
        Assert.IsFalse(bridge.SelectItem(id,false)); Assert.IsFalse(bridge.SetSelectionAll(owner.Id,false));
        list.IsEnabled=false; Assert.IsFalse(bridge.SelectItem(id,true));
        scene.Children.Remove(list); Assert.IsFalse(bridge.TryGetNode(id,out _)); Assert.IsFalse(bridge.Realize(id));
        CollectionAssert.AreEqual(Array.Empty<int>(),bridge.GetChildren(owner.Id));
        CollectionAssert.AreEqual(Array.Empty<int>(),bridge.GetChildren(id));
    }
}
