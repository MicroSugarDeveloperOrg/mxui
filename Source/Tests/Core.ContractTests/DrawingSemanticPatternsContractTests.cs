using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering;
using MicroSugar.Mxui.DrawControls.Styles;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSemanticPatternsContractTests
{
    private static void Layout(DrawingScene scene, DrawingControl control, double width = 320, double height = 240)
    {
        scene.Children.Add(control); scene.OnLoaded(); scene.Measure(width, height); scene.Arrange(new Rect(0, 0, width, height));
        control.Measure(width, height); control.Arrange(new Rect(0, 0, width, height));
    }
    private static DrawingSemanticBridge Bridge(DrawingScene scene) { var bridge = new DrawingSemanticBridge(() => {}, true); bridge.SetRoot(scene); return bridge; }
    [TestMethod]
    public void RangeProjectionRejectsInvalidReadOnlyAndDisabledWrites()
    {
        using var scene = new DrawingScene(null); using var slider = new DrawingSlider { Theme = null, Minimum = 2, Maximum = 12, Value = 5, SmallChange = 2, AutomationName = "volume" };
        Layout(scene, slider); using var bridge = Bridge(scene); var node = bridge.Snapshot().Single();
        Assert.AreEqual(DrawingSemanticRole.Slider, node.Role); Assert.AreEqual(2d, node.RangeState!.Value.SmallChange);
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, 1, 13 }) Assert.IsFalse(bridge.SetRangeValue(node.Id, invalid));
        Assert.AreEqual(5d, slider.Value); Assert.IsTrue(bridge.AdjustRangeValue(node.Id, 1)); Assert.AreEqual(7d, slider.Value);
        Assert.IsTrue(bridge.SetRangeValue(node.Id, 12)); Assert.IsFalse(bridge.AdjustRangeValue(node.Id, 1));
        slider.IsEnabled = false; Assert.IsFalse(bridge.SetRangeValue(node.Id, 7)); slider.IsEnabled = true;
        scene.Children.Remove(slider); Assert.IsFalse(bridge.SetRangeValue(node.Id, 7));
        using var progress = new DrawingProgressBar { Theme = null, Value = 40, IsIndeterminate = true }; scene.Children.Add(progress); progress.Arrange(new Rect(0, 0, 100, 30));
        node = bridge.Snapshot().Single(); Assert.AreEqual(DrawingSemanticRole.ProgressBar, node.Role);
        Assert.IsTrue(node.RangeState!.Value.IsReadOnly); Assert.IsTrue(node.RangeState.Value.IsIndeterminate); Assert.IsFalse(bridge.SetRangeValue(node.Id, 50));
    }
    [TestMethod]
    public void ScrollBarIsMutableAndNullableNumericDoesNotInventZero()
    {
        using var bar = new DrawingScrollBar { Minimum = 0, Maximum = 20 };
        Assert.AreEqual(DrawingSemanticRole.ScrollBar, bar.SemanticRole); Assert.IsFalse(bar.SemanticRangeState.IsReadOnly); Assert.IsTrue(bar.SetSemanticRangeValue(10));
        using var numeric = new DrawingNumericUpDown { Minimum = -10, Maximum = 10, Value = null, Increment = .5m };
        Assert.IsFalse(numeric.SemanticRangeState.HasValue); Assert.IsTrue(numeric.SetSemanticRangeValue(1.5)); Assert.AreEqual(1.5m, numeric.Value);
        numeric.IsReadOnly = true; Assert.IsFalse(numeric.SetSemanticRangeValue(2)); numeric.IsReadOnly = false;
        Assert.IsFalse(numeric.SetSemanticRangeValue(double.MaxValue)); Assert.IsFalse(numeric.SetSemanticRangeValue(double.NaN)); Assert.AreEqual(1.5m, numeric.Value);
    }
    [TestMethod]
    public void ListSelectionUsesLogicalOwnerAndRespectsSingleMultipleAndRequiredModes()
    {
        using var scene = new DrawingScene(null); using var list = new DrawingListBox { ItemsSource = new[] { "a", "b", "c" }, AutomationName = "choices" };
        using var styles = AntDesignStyles.Attach(scene); Layout(scene, list); using var bridge = Bridge(scene);
        var owner = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.List);
        var first = bridge.GetSelectionItem(owner.Id, 0); var second = bridge.GetSelectionItem(owner.Id, 1);
        Assert.IsTrue(first > 0 && second > 0); Assert.IsTrue(bridge.SelectItem(first, true)); Assert.AreEqual(0, list.SelectedIndex);
        Assert.IsFalse(bridge.SelectItem(second, true, true)); Assert.IsTrue(bridge.SelectItem(second, true)); Assert.AreEqual(1, list.SelectedIndex);
        list.SelectionMode = SelectionMode.Multiple; Assert.IsTrue(bridge.SelectItem(first, true, true)); CollectionAssert.AreEquivalent(new[] { 0, 1 }, list.SelectedIndexes.ToArray());
        list.SelectionMode = SelectionMode.AlwaysSelected; first = bridge.GetSelectionItem(owner.Id, list.SelectedIndex);
        Assert.IsFalse(bridge.SelectItem(first, false)); list.IsEnabled = false; Assert.IsFalse(bridge.SelectItem(first, true));
        Assert.AreEqual(owner.Id, bridge.Snapshot().Single(node => node.Id == first).SelectionOwnerId);
    }
    [TestMethod]
    public void TabsExposeHeaderSelectionAndCannotClearRequiredSelection()
    {
        using var scene = new DrawingScene(null); using var tabs = new DrawingTabControl { ItemsSource = new[] { "first", "second" } };
        using var styles = AntDesignStyles.Attach(scene); Layout(scene, tabs); using var bridge = Bridge(scene); var owner = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.Tab);
        Assert.IsTrue(owner.HasSelection); Assert.IsTrue(owner.IsSelectionRequired); Assert.IsFalse(owner.CanSelectMultiple);
        var second = bridge.GetSelectionItem(owner.Id, 1); Assert.IsTrue(second > 0); Assert.IsTrue(bridge.SelectItem(second, true)); Assert.AreEqual(1, tabs.SelectedIndex);
        Assert.AreEqual(DrawingSemanticRole.TabItem, bridge.Snapshot().Single(node => node.Id == second).Role); Assert.IsFalse(bridge.SelectItem(second, false));
    }
    [TestMethod]
    public void ExpanderUsesDisclosureRatherThanCheckedSemanticsAcrossTemplateChanges()
    {
        using var scene = new DrawingScene(null); using var expander = new DrawingExpander { Header = "details" };
        Layout(scene, expander); using var bridge = Bridge(scene); var node = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.Expander);
        Assert.IsFalse(node.IsCheckable); Assert.AreEqual(DrawingSemanticExpansionState.Collapsed, node.ExpansionState);
        Assert.IsTrue(bridge.SetExpanded(node.Id, true)); Assert.IsTrue(bridge.SetExpanded(node.Id, true));
        expander.Template = new DrawingControlTemplate(_ => new DrawingBorder()); expander.Measure(320,240); expander.Arrange(new Rect(0,0,320,240));
        Assert.AreEqual(DrawingSemanticExpansionState.Expanded, bridge.Snapshot().Single(current => current.Id == node.Id && current.Role == DrawingSemanticRole.Expander).ExpansionState);
        expander.IsEnabled = false; Assert.IsFalse(bridge.SetExpanded(node.Id, false)); Assert.IsTrue(expander.IsExpanded);
    }
    [TestMethod]
    public void TreeRowsExposeSelectionAndLeafDisclosureWithoutDuplicateInternalList()
    {
        using var scene = new DrawingScene(null); using var parent = new DrawingTreeViewItem { Header = "parent" }; using var leaf = new DrawingTreeViewItem { Header = "leaf" }; parent.Items.Add(leaf);
        using var tree = new DrawingTreeView(); tree.Items.Add(parent); using var styles = AntDesignStyles.Attach(scene); Layout(scene, tree); using var bridge = Bridge(scene);
        var owner = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.Tree);
        Assert.IsFalse(bridge.Snapshot().Any(node => node.Role == DrawingSemanticRole.List || node.Role == DrawingSemanticRole.ListItem));
        var parentId = bridge.GetSelectionItem(owner.Id, 0); Assert.IsTrue(parentId > 0, "Realized tree row must have a live semantic ID."); Assert.IsTrue(bridge.SetExpanded(parentId, true), "Native expand must update the logical tree.");
        tree.Measure(320,240); tree.Arrange(new Rect(0,0,320,240));
        Assert.IsFalse(bridge.SetExpanded(parentId, false), "Retired row IDs cannot act on a replacement.");
        parentId = bridge.GetSelectionItem(owner.Id, 0);
        var leafId = bridge.GetSelectionItem(owner.Id, 1); Assert.IsTrue(leafId > 0); Assert.AreEqual(DrawingSemanticExpansionState.Leaf, bridge.Snapshot().Single(node => node.Id == leafId).ExpansionState);
        var leafNode = bridge.Snapshot().Single(node => node.Id == leafId);
        Assert.AreEqual(parentId, leafNode.ParentId); Assert.AreEqual(2, leafNode.HierarchyState!.Value.Level); Assert.AreEqual(1, leafNode.HierarchyState.Value.SetSize);
        Assert.IsFalse(bridge.SetExpanded(leafId, true)); Assert.IsTrue(bridge.SelectItem(leafId, true)); Assert.AreSame(leaf, tree.SelectedItem);
    }
    private sealed class SelectionPeer : DrawingPanel, IDrawingSemanticSelectionElement
    {
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.List; public string SemanticName => "owner"; public bool IsSemanticEnabled => true; public bool InvokeSemantic() => false;
        public int SemanticFocusedIndex => -1; public int SemanticItemCount => 10000; public bool SemanticCanSelectMultiple => false; public bool SemanticIsSelectionRequired => false; public IReadOnlyList<int> SemanticSelectedIndexes => Array.Empty<int>();
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
    }
    private sealed class ItemPeer : DrawingControl, IDrawingSemanticSelectionItemElement
    {
        public SelectionPeer? Selection; public int Index, IndexReads, OwnerReads, Actions; public Action? ReadIndex;
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ListItem; public string SemanticName => "row"; public bool IsSemanticEnabled => true;
        public bool InvokeSemantic() { Actions++; return true; } public bool SelectSemantic(bool selected, bool addToSelection = false) { Actions++; return true; }
        public IDrawingSemanticSelectionElement? SemanticSelectionOwner { get { OwnerReads++; return Selection; } }
        public int SemanticItemIndex { get { IndexReads++; ReadIndex?.Invoke(); return Index; } } public bool SemanticIsSelected => false;
    }
    [TestMethod]
    public void RecycledSelectionIdsRetireAndCoordinatesAreReadOnce()
    {
        using var scene = new DrawingScene(null); using var owner = new SelectionPeer(); using var item = new ItemPeer { Selection = owner, Index = 1 };
        scene.Children.Add(owner); owner.Children.Add(item); owner.Arrange(new Rect(0,0,100,100)); item.Arrange(new Rect(0,0,20,20)); using var bridge = Bridge(scene);
        var old = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.ListItem); Assert.AreEqual(1, item.OwnerReads); Assert.AreEqual(1, item.IndexReads);
        item.Index = 9000; item.InvalidateVisual(); var current = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.ListItem);
        Assert.AreNotEqual(old.Id, current.Id); Assert.IsFalse(bridge.SelectItem(old.Id, true)); Assert.IsTrue(bridge.SelectItem(current.Id, true)); Assert.AreEqual(1, item.Actions);
        owner.IsEnabled = false; Assert.IsFalse(bridge.SelectItem(current.Id, true)); Assert.AreEqual(1, item.Actions); owner.IsEnabled = true;
        item.ReadIndex = () => { item.ReadIndex = null; item.Index = 9001; item.InvalidateVisual(); }; item.InvalidateVisual();
        current = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.ListItem); Assert.AreEqual(9001, current.ItemIndex);
    }
    [TestMethod]
    public void WireMetadataCacheRefreshesRangeAndExpansionWithoutMovingBounds()
    {
        var retained = new WasmSemanticSerializer();
        var node = new DrawingSemanticNode(1,0,DrawingSemanticRole.Slider,"value",true,false,true,new Rect(0,0,100,20)) { RangeState = new(0,100,25,1,10,false) };
        var first = retained.Serialize(new[] { node }, _ => null).Split('\t'); Assert.AreEqual(43, first.Length); Assert.AreEqual("25",first[26]);
        node = new DrawingSemanticNode(1,0,DrawingSemanticRole.Slider,"value",true,false,true,new Rect(0,0,100,20)) { RangeState = new(0,100,75,1,10,false), ExpansionState = DrawingSemanticExpansionState.Expanded, HasSelection = true, ItemCount = 100, ItemIndex = 2, SelectionOwnerId = 4 };
        var updated = retained.Serialize(new[] { node }, _ => null); Assert.AreEqual(new WasmSemanticSerializer().Serialize(new[] { node }, _ => null), updated);
        var fields = updated.Split('\t'); Assert.AreEqual("75",fields[26]); Assert.AreEqual("true",fields[30]); Assert.AreEqual("4",fields[31]); Assert.AreEqual("100",fields[33]);
    }
}
