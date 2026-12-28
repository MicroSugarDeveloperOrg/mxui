using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private sealed record PickerModel(string Name, PickerModel[] Children);
    private sealed class IndependentPickerTreePresenter : DrawingElement, IDrawingTreeViewPresenter
    {
        public IDrawingItemsViewport? ItemsViewport => null;
        public IDisposable Attach(IDrawingTreeViewPresentationContext context) => new Attachment();
        public void Synchronize() { }
        public void SynchronizeSelection() { }
        public void ScrollIntoView(int visibleIndex) { }
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int visibleIndex) => null;
        private sealed class Attachment : IDisposable { public void Dispose() { } }
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void CascaderKeyboardUsesLogicalColumnsSkipsDisabledAndCancelsPendingSelection(bool rtl)
    {
        using var fixture = new InputRasterFixture(); fixture.Scene.AnimationsEnabled = false;
        var disabledRoot = new DrawingTreeViewItem { Header = "禁用地区", IsEnabled = false };
        var root = new DrawingTreeViewItem { Header = "浙江" };
        var disabled = new DrawingTreeViewItem { Header = "禁用城市", IsEnabled = false };
        var city = new DrawingTreeViewItem { Header = "杭州" }; var other = new DrawingTreeViewItem { Header = "宁波" };
        root.Items.Add(disabled); root.Items.Add(city); root.Items.Add(other);
        var picker = new DrawingCascader { AutomationName = "地区", ItemsSource = new[] { disabledRoot, root }, Width = 320,
            FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight };
        fixture.Scene.Content = picker; fixture.Paint(); picker.Focus();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.F4)); fixture.Paint();
        Assert.IsTrue(picker.IsDropDownOpen);
        Assert.IsInstanceOfType<DrawingTextBox>(fixture.Scene.FocusedElement);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); fixture.Paint();
        var first = (DrawingListBox)fixture.Scene.FocusedElement!;
        Assert.AreSame(root, first.SelectedItem); Assert.IsNull(picker.SelectedItem);
        fixture.Scene.OnKeyDown(new KeyEventArgs(rtl ? Key.Left : Key.Right)); fixture.Paint();
        var second = (DrawingListBox)fixture.Scene.FocusedElement!;
        Assert.AreNotSame(first, second); Assert.AreSame(city, second.SelectedItem);
        Assert.AreEqual("浙江", second.AutomationName);
        Assert.IsTrue(second.TryGetSemanticVirtualItem(1, out var semantic)); Assert.AreEqual("杭州", semantic.Name);
        fixture.Scene.OnKeyDown(new KeyEventArgs(rtl ? Key.Right : Key.Left)); Assert.AreSame(first, fixture.Scene.FocusedElement);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Enter)); Assert.AreSame(second, fixture.Scene.FocusedElement);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Enter)); fixture.Paint();
        Assert.AreSame(city, picker.SelectedItem); Assert.IsFalse(picker.IsDropDownOpen); Assert.AreSame(picker, fixture.Scene.FocusedElement);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.F4)); fixture.Paint();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); fixture.Paint();
        fixture.Scene.OnKeyDown(new KeyEventArgs(rtl ? Key.Left : Key.Right)); fixture.Paint();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); fixture.Paint();
        Assert.AreSame(other, ((DrawingListBox)fixture.Scene.FocusedElement!).SelectedItem);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Escape)); fixture.Paint();
        Assert.AreSame(city, picker.SelectedItem); Assert.IsFalse(picker.IsDropDownOpen);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.F4)); fixture.Paint();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); fixture.Paint();
        fixture.Scene.OnKeyDown(new KeyEventArgs(rtl ? Key.Left : Key.Right)); fixture.Paint();
        Assert.AreSame(city, ((DrawingListBox)fixture.Scene.FocusedElement!).SelectedItem, "Reopening restores the committed path, not the cancelled browse cursor.");
    }

    [TestMethod]
    public void TreePickerNamesPlainModelsAndKeyboardFocusDoesNotDependOnAListTemplate()
    {
        using var fixture = new InputRasterFixture(); fixture.Scene.AnimationsEnabled = false;
        var model = new PickerModel("杭州", Array.Empty<PickerModel>());
        var picker = new DrawingTreeSelect { AutomationName = "地区树", Width = 300, ItemsSource = new[] { model },
            DisplayMember = item => ((PickerModel)item!).Name,
            ItemTemplate = new DrawingTreeDataTemplate(item => new DrawingTextBlock { Text = ((PickerModel)item!).Name }, item => ((PickerModel)item!).Children) };
        fixture.Scene.Content = picker; fixture.Paint(); picker.Focus();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.F4)); fixture.Paint();
        var search = (DrawingTextBox)fixture.Scene.FocusedElement!;
        var popupTree = SelectWalk(picker.LogicalChildren.OfType<DrawingPopup>().Single()).OfType<DrawingTreeView>().Single();
        popupTree.Template = new DrawingControlTemplate(_ => new IndependentPickerTreePresenter { Height = 160, Width = 260 },
            context => context.RegisterName("PART_ItemsPresenter", context.Root));
        fixture.Paint();
        Assert.IsFalse(SelectWalk(popupTree).OfType<DrawingListBox>().Any());
        search.OnTextComposition(new TextCompositionEventArgs("中"));
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down) { IsComposing = true }); Assert.AreSame(search, fixture.Scene.FocusedElement);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); Assert.AreSame(search, fixture.Scene.FocusedElement);
        search.OnTextComposition(new TextCompositionEventArgs(""));
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down)); fixture.Paint();
        var tree = (DrawingTreeView)fixture.Scene.FocusedElement!;
        Assert.AreSame(model, tree.SelectedItem); Assert.IsNull(picker.SelectedItem);
        Assert.IsTrue(tree.TryGetSemanticVirtualItem(0, out var semantic)); Assert.AreEqual("杭州", semantic.Name);
        picker.AutomationName = "新的地区树"; Assert.AreEqual("新的地区树", tree.AutomationName);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Enter)); fixture.Paint();
        Assert.AreSame(model, picker.SelectedItem); Assert.AreEqual("新的地区树", picker.SemanticName);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.F4)); fixture.Paint();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Down, ModifierKeys.Alt)); fixture.Paint();
        Assert.IsFalse(picker.IsDropDownOpen); Assert.AreSame(picker, fixture.Scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void TreePickerPopupTracksAnchorWidthWhileOpenDespiteLongLabels(bool rtl)
    {
        using var fixture = new InputRasterFixture();
        var picker = new DrawingTreeSelect { Width = 320, Margin = new Thickness(140, 20, 0, 0),
            FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight,
            ItemsSource = new[] { new DrawingTreeViewItem { Header = new string('宽', 200) } } };
        fixture.Scene.Content = picker; fixture.Paint(); picker.IsDropDownOpen = true; fixture.Paint();
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        var anchor = DrawingSemanticTree.GetBounds(fixture.Scene, picker)!.Value;
        Assert.IsTrue(popup.MatchTargetWidth); Assert.AreEqual(anchor.Width, popup.LayoutRect.Width, .01);
        Assert.AreEqual(anchor.Left, popup.LayoutRect.Left, .01);
        picker.Width = 480; fixture.Paint(); anchor = DrawingSemanticTree.GetBounds(fixture.Scene, picker)!.Value;
        Assert.AreEqual(anchor.Width, popup.LayoutRect.Width, .01); Assert.AreEqual(anchor.Left, popup.LayoutRect.Left, .01);
    }

    [TestMethod]
    public void CascaderKeepsIndependentMultiColumnPopupWidth()
    {
        using var fixture = new InputRasterFixture();
        var picker = new DrawingCascader { Width = 320, ItemsSource = new[] { new DrawingTreeViewItem { Header = "杭州" } } };
        fixture.Scene.Content = picker; fixture.Paint(); picker.IsDropDownOpen = true; fixture.Paint();
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        Assert.IsFalse(popup.MatchTargetWidth); Assert.IsTrue(popup.LayoutRect.Width > picker.LayoutRect.Width);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void TreePickerEnterCommitsSelectableParentWithoutChangingExpansion(bool independentTemplate)
    {
        using var fixture = new InputRasterFixture();
        var parent = new PickerModel("浙江", [new PickerModel("杭州", [])]);
        var picker = new DrawingTreeSelect { AutomationName = "地区", Width = 320, ItemsSource = new[] { parent },
            DisplayMember = item => ((PickerModel)item!).Name,
            ItemTemplate = new DrawingTreeDataTemplate(item => new DrawingTextBlock { Text = ((PickerModel)item!).Name }, item => ((PickerModel)item!).Children) };
        fixture.Scene.Content = picker; fixture.Paint(); picker.Focus();
        fixture.Scene.OnKeyDown(new(Key.F4)); fixture.Paint();
        var tree = SelectWalk(picker.LogicalChildren.OfType<DrawingPopup>().Single()).OfType<DrawingTreeView>().Single();
        if (independentTemplate)
            tree.Template = new DrawingControlTemplate(_ => new IndependentPickerTreePresenter { Height = 160, Width = 260 },
                context => context.RegisterName("PART_ItemsPresenter", context.Root));
        fixture.Scene.OnKeyDown(new(Key.Down)); fixture.Paint();
        Assert.AreSame(parent, tree.SelectedItem); Assert.IsFalse(tree.GetIsExpanded(parent));
        if (!independentTemplate) Assert.AreEqual("浙江", SelectWalk(tree).OfType<DrawingTreeViewRow>().First().SemanticName);
        fixture.Scene.OnKeyDown(new(Key.Enter)); fixture.Paint();
        Assert.AreSame(parent, picker.SelectedItem); Assert.IsFalse(picker.IsDropDownOpen);
        Assert.IsFalse(tree.GetIsExpanded(parent)); Assert.AreSame(picker, fixture.Scene.FocusedElement);
        Assert.AreEqual(new DrawingSemanticValueState("浙江", true), picker.SemanticValueState);
    }

    [TestMethod]
    public void LeafOnlyPickerEnterExpandsParentAndIgnoresRepeatsAndComposition()
    {
        using var fixture = new InputRasterFixture();
        var parent = new DrawingTreeViewItem { Header = "浙江" }; var leaf = new DrawingTreeViewItem { Header = "杭州" }; parent.Items.Add(leaf);
        var picker = new DrawingTreeSelect { IsLeafSelectionOnly = true, Width = 320, ItemsSource = new[] { parent } };
        fixture.Scene.Content = picker; fixture.Paint(); picker.Focus(); fixture.Scene.OnKeyDown(new(Key.F4)); fixture.Paint();
        fixture.Scene.OnKeyDown(new(Key.Down)); fixture.Paint();
        var tree = (DrawingTreeView)fixture.Scene.FocusedElement!;
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Enter) { IsComposing = true }); Assert.IsFalse(tree.GetIsExpanded(parent));
        fixture.Scene.OnKeyDown(new(Key.Enter, ModifierKeys.Alt)); Assert.IsFalse(tree.GetIsExpanded(parent));
        fixture.Scene.OnKeyDown(new(Key.Enter)); fixture.Paint();
        Assert.IsTrue(tree.GetIsExpanded(parent)); Assert.IsTrue(picker.IsDropDownOpen); Assert.IsNull(picker.SelectedItem);
        fixture.Scene.OnKeyDown(new KeyEventArgs(Key.Enter, isRepeat: true)); Assert.IsTrue(tree.GetIsExpanded(parent));
        fixture.Scene.OnKeyDown(new(Key.Down)); fixture.Scene.OnKeyDown(new(Key.Enter)); fixture.Paint();
        Assert.AreSame(leaf, picker.SelectedItem); Assert.IsFalse(picker.IsDropDownOpen);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void PickerSemanticCandidateSelectionCommitsThroughTheOwningControl(bool cascader)
    {
        using var fixture = new InputRasterFixture();
        var leaf = new DrawingTreeViewItem { Header = "杭州" };
        DrawingTreeSelect picker = cascader ? new DrawingCascader() : new DrawingTreeSelect();
        picker.ItemsSource = new[] { leaf }; picker.Width = 320; picker.AutomationName = "地区";
        fixture.Scene.Content = picker; fixture.Paint(); picker.IsDropDownOpen = true; fixture.Paint();
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        var source = cascader ? (IDrawingSemanticVirtualSelection)SelectWalk(popup).OfType<DrawingListBox>().Single() : SelectWalk(popup).OfType<DrawingTreeView>().Single();
        Assert.AreEqual("杭州", source.GetSemanticItem(0)!.SemanticName);
        Assert.IsTrue(source.SelectSemanticVirtualItem(0, true, false)); fixture.Paint();
        Assert.AreSame(leaf, picker.SelectedItem); Assert.IsFalse(picker.IsDropDownOpen);
        Assert.AreEqual("地区", picker.SemanticName); Assert.AreEqual("杭州", picker.SemanticValueState.Value);
        Assert.IsFalse(picker.SetSemanticValue("任意文本"));
        picker.SelectedItem = null; Assert.AreEqual("", picker.SemanticValueState.Value);
    }

    [TestMethod]
    public void HierarchicalPickerNativePeerKeepsAccessibleNameWhenSelectionChanges() => WorkbenchSta(() =>
    {
        using var form = new System.Windows.Forms.Form { ClientSize = new System.Drawing.Size(800, 600) };
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var leaf = new DrawingTreeViewItem { Header = "杭州" };
        var picker = new DrawingCascader { AutomationName = "地区选择", ItemsSource = new[] { leaf }, Width = 320 };
        scene.Content = picker;
        using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 800, 600));
        form.Show(); System.Windows.Forms.Application.DoEvents(); form.Refresh();
        var root = form.Controls[0].AccessibilityObject;
        var peer = root.GetChild(0)!; Assert.AreEqual("地区选择", peer.Name);
        Assert.AreEqual("", peer.Value); Assert.IsTrue(peer.State.HasFlag(System.Windows.Forms.AccessibleStates.ReadOnly));
        Assert.AreEqual(System.Windows.Forms.AccessibleRole.ComboBox, peer.Role);
        Assert.IsFalse(string.IsNullOrEmpty(peer.DefaultAction));
        peer.DoDefaultAction(); System.Windows.Forms.Application.DoEvents(); form.Refresh();
        Assert.IsTrue(picker.IsDropDownOpen);
        Assert.IsTrue(picker.SelectItem(leaf)); Assert.AreEqual("地区选择", peer.Name); Assert.AreEqual("杭州", peer.Value);
        peer.Value = "不能按自由文本修改"; Assert.AreSame(leaf, picker.SelectedItem);
        picker.AutomationName = "目的地"; Assert.AreEqual("目的地", peer.Name);
        picker.IsEnabled = false; Assert.IsFalse(picker.SetSemanticExpanded(false));
        form.Close();
    });
}
