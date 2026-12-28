using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DropDownTemplateContractTests
{
    internal static IDrawingTemplate LayoutTemplate(bool alternate) => new DrawingControlTemplate(_ =>
    {
        var items = new DrawingContentPresenter(); var search = new DrawingContentPresenter(); var empty = new DrawingContentPresenter();
        if (alternate)
        {
            var row = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(items); row.Children.Add(search); row.Children.Add(empty);
            return new DrawingBorder { Child = row, Padding = new Thickness(8) };
        }
        var column = new DrawingStack { Spacing = 4 };
        column.Children.Add(search); column.Children.Add(items); column.Children.Add(empty); return column;
    }, context =>
    {
        var alternateRoot = context.Root is DrawingBorder;
        var parts = (DrawingStack)(alternateRoot ? ((DrawingBorder)context.Root).Child! : context.Root);
        context.Bind((DrawingContentPresenter)parts.Children[alternateRoot ? 0 : 1], DrawingContentPresenter.ContentProperty, DrawingDropDownPresenter.ItemsPresenterProperty);
        context.Bind((DrawingContentPresenter)parts.Children[alternateRoot ? 1 : 0], DrawingContentPresenter.ContentProperty, DrawingDropDownPresenter.SearchPresenterProperty);
        context.Bind((DrawingContentPresenter)parts.Children[2], DrawingContentPresenter.ContentProperty, DrawingDropDownPresenter.EmptyPresenterProperty);
    });

    private static void Layout(DrawingScene scene) { scene.OnLoaded(); scene.Measure(1280, 840); scene.Arrange(new Rect(0, 0, 1280, 840)); scene.UpdateLayout(); }
    private static DrawingDropDownPresenter Body(DrawingElement owner) => DrawingTemplatedControl.EnumerateGeneratedTree(owner).OfType<DrawingDropDownPresenter>().Single();

    [TestMethod, DataRow(false), DataRow(true)]
    public void ComboAndAutoCompleteReplaceStructureWithoutReplacingCandidates(bool autoComplete)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using DrawingComboBox combo = autoComplete ? new DrawingAutoCompleteBox() : new DrawingComboBox();
        var source = new ObservableCollection<string> { "Alpha", "Alpine", "Beta" };
        combo.ItemsSource = source; combo.Width = 320; combo.DropDownTemplate = LayoutTemplate(false);
        scene.Children.Add(combo); Layout(scene);
        if (autoComplete) combo.Text = "Al";
        combo.IsDropDownOpen = true; Layout(scene); scene.OnGotFocus(EventArgs.Empty);
        var body = Body(combo); var list = combo.DropDownList; var old = body.TemplateRoot;
        list.SelectedIndex = 1; Assert.IsTrue(list.Focus());
        Assert.AreSame(list, scene.FocusedElement);
        combo.DropDownTemplate = LayoutTemplate(true); Layout(scene);
        Assert.IsTrue(combo.IsDropDownOpen); Assert.IsTrue(old!.IsDisposed);
        Assert.AreSame(list, body.ItemsPresenter); Assert.AreSame(list, combo.DropDownList);
        Assert.IsFalse(list.IsDisposed); Assert.AreEqual(1, list.SelectedIndex);
        Assert.AreSame(list, scene.FocusedElement, "Borrowed functional focus must survive a chrome replacement.");
        DrawingInputRoutedEvents.RaiseKeyDown(list, new KeyEventArgs(Key.Return));
        Assert.AreEqual("Alpine", combo.SelectedItem); Assert.IsFalse(combo.IsDropDownOpen);
        source.Insert(0, "Aardvark"); Assert.AreEqual("Alpine", combo.SelectedItem);
        combo.DropDownTemplate = null; combo.IsDropDownOpen = true; Layout(scene);
        Assert.IsInstanceOfType<DrawingStack>(body.TemplateRoot);
    }

    [TestMethod, DataRow("combo"), DataRow("multi"), DataRow("auto")]
    public void LongCandidateViewportsFollowLivePopupAndRetireWhenSourceShrinks(string picker)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var source = Enumerable.Range(0, 40_000).Select(index => $"Candidate {index:D5}").ToArray();
        using DrawingElement control = picker switch
        {
            "multi" => new DrawingMultiSelect { ItemsSource = source, Width = 520, ItemExtent = 40 },
            "auto" => new DrawingAutoCompleteBox { ItemsSource = source, Width = 420, ItemExtent = 40 },
            _ => new DrawingComboBox { ItemsSource = source, Width = 320, ItemExtent = 40 }
        };
        scene.Content = control;
        Layout(scene);
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(control));

        DrawingPopup popup;
        DrawingListBox list;
        Action shorten;
        if (control is DrawingMultiSelect multi)
        {
            multi.IsDropDownOpen = true;
            popup = multi.DropDownPopup;
            list = multi.DropDownList;
            shorten = () => multi.SearchText = source[^1];
        }
        else
        {
            var combo = (DrawingComboBox)control;
            if (combo.IsEditable) combo.Text = "Candidate";
            else combo.SelectedIndex = source.Length - 1;
            combo.IsDropDownOpen = true;
            popup = combo.DropDownPopup;
            list = combo.DropDownList;
            shorten = () => combo.ItemsSource = source.Take(5).ToArray();
        }
        Layout(scene);
        var scroll = (DrawingScrollViewer)list.Scroll!;
        Assert.IsTrue(scroll.ExtentHeight > 1_000_000, $"Extent {scroll.ExtentHeight}, items {list.SemanticItemCount}, row height {list.ItemExtent}");
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(control));
        var viewport = scroll.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
        Assert.AreSame(scroll.Items, DomNativeControlPolicy.NativeStackScrollItems(viewport, out var listOwner, out _));
        Assert.AreSame(list, listOwner);
        Assert.AreSame(popup, DomNativeControlPolicy.NativePickerListPopup(list));
        Assert.IsTrue(scene.AllowsNativeViewportScroll(popup));
        Assert.IsLessThan(25, scroll.Items!.ItemContainers.Count);
        if (picker == "combo") Assert.AreEqual(scroll.ScrollableExtent, scroll.VerticalOffset, .01);

        shorten();
        Layout(scene);
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(viewport, out _, out _));
        popup.CloseImmediately();
        Assert.IsNull(DomNativeControlPolicy.NativePickerListPopup(list));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void HierarchicalPickerRetainsSearchAndPendingSelectionAcrossStructures(bool cascader)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Root" }; using var child = new DrawingTreeViewItem { Header = "Child" }; root.Items.Add(child);
        using DrawingTreeSelect picker = cascader ? new DrawingCascader() : new DrawingTreeSelect();
        picker.ItemsSource = new[] { root }; picker.DropDownTemplate = LayoutTemplate(false); scene.Children.Add(picker); Layout(scene);
        picker.IsDropDownOpen = true; Layout(scene); scene.OnGotFocus(EventArgs.Empty);
        var body = Body(picker); var functional = body.ItemsPresenter; var search = (DrawingTextBox)body.SearchPresenter!;
        picker.SearchText = "Child"; Assert.IsTrue(search.Focus()); Assert.AreSame(search, scene.FocusedElement); var old = body.TemplateRoot;
        picker.DropDownTemplate = LayoutTemplate(true); Layout(scene);
        Assert.IsTrue(picker.IsDropDownOpen); Assert.IsTrue(old!.IsDisposed);
        Assert.AreSame(functional, body.ItemsPresenter); Assert.AreSame(search, body.SearchPresenter);
        Assert.AreEqual("Child", picker.SearchText); Assert.AreEqual("Child", search.Text); Assert.AreSame(search, scene.FocusedElement);
        picker.SearchText = ""; Layout(scene);
        DrawingElement navigation;
        if (picker is DrawingCascader columns)
        {
            Assert.IsTrue(columns.BrowseItem(0, root)); Assert.IsTrue(columns.BrowseItem(1, child));
            Assert.AreEqual(2, columns.OpenLevelCount);
            navigation = DrawingTemplatedControl.EnumerateGeneratedTree(functional!).OfType<DrawingListBox>().Last();
        }
        else
        {
            var tree = (DrawingTreeView)functional!; tree.SetIsExpanded(root, true); tree.SelectedItem = child; navigation = tree;
        }
        picker.DropDownTemplate = LayoutTemplate(false); Layout(scene);
        Assert.IsNull(picker.SelectedItem, "Browsing remains distinct from committing.");
        DrawingInputRoutedEvents.RaiseKeyDown(navigation, new KeyEventArgs(Key.Enter));
        Assert.AreSame(child, picker.SelectedItem); Assert.IsFalse(picker.IsDropDownOpen);
        picker.Dispose(); Assert.IsFalse(root.IsDisposed); Assert.IsFalse(child.IsDisposed);
    }

    [TestMethod]
    public void LongTreeSelectRestoresItsViewportAndHandsOffFocusWithoutRevealingAnOffscreenSelection()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var branch = new object();
        var rows = Enumerable.Range(1, 34_000).Select(index => "Region " + index).ToArray();
        using var picker = new DrawingTreeSelect
        {
            Width = 250,
            Height = 32,
            ItemsSource = new[] { branch },
            ItemTemplate = new DrawingTreeDataTemplate(item => new DrawingTextBlock { Text = item as string ?? "Branch" },
                item => ReferenceEquals(item, branch) ? rows : null),
            SelectedItem = branch
        };
        scene.Children.Add(picker);
        Layout(scene);
        scene.OnGotFocus(EventArgs.Empty);
        picker.Focus();
        picker.IsDropDownOpen = true;
        Layout(scene);
        var tree = (DrawingTreeView)Body(picker).ItemsPresenter!;
        DrawingScrollViewer Scroll() => (DrawingScrollViewer)tree.TemplateNameScope!
            .Get<DrawingTreeViewPresenter>("PART_ItemsPresenter").Scroll!;
        tree.SetIsExpanded(branch, true);
        Layout(scene);
        var scroll = Scroll();
        var viewport = scroll.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
        Assert.AreSame(scroll.Items, DomNativeControlPolicy.NativeStackScrollItems(viewport, out _, out var popupTree));
        Assert.AreSame(tree, popupTree);
        Assert.IsFalse(scene.AllowsNativeViewportScroll());
        Assert.IsTrue(scene.AllowsNativeViewportScroll(picker.DropDownPopup));
        using (var cover = new DrawingPopup { PlacementTarget = picker, Content = new DrawingTextBlock { Text = "Top" } })
        {
            cover.IsOpen = true;
            Assert.IsFalse(scene.AllowsNativeViewportScroll(picker.DropDownPopup));
            cover.Close();
        }

        tree.SelectedItem = rows[20];
        scroll.ScrollTo(1_060_000.25);
        Layout(scene);
        Assert.AreEqual(1_060_000.25, scroll.VerticalOffset);
        picker.IsDropDownOpen = false;
        Assert.AreSame(picker, scene.FocusedElement);
        Assert.AreSame(branch, picker.SelectedItem);
        picker.IsDropDownOpen = true;
        Layout(scene);
        Assert.AreSame(picker.DropDownSearch, scene.FocusedElement);
        Assert.AreEqual(1_060_000.25, Scroll().VerticalOffset);
        scene.OnKeyDown(new KeyEventArgs(Key.Down));
        Layout(scene);
        Assert.AreSame(tree, scene.FocusedElement);
        Assert.AreEqual(1_060_000.25, Scroll().VerticalOffset);
        Assert.AreNotSame(branch, tree.SelectedItem);
        Assert.AreSame(branch, picker.SelectedItem);

        tree.SetIsExpanded(branch, false);
        picker.IsDropDownOpen = false;
        picker.SelectedItem = rows[^1];
        picker.IsDropDownOpen = true;
        Layout(scene);
        Assert.IsTrue(tree.GetIsExpanded(branch));
        Assert.AreSame(rows[^1], tree.SelectedItem);
        Assert.IsTrue(Scroll().VerticalOffset > 1_000_000);
        Assert.IsTrue(Scroll().Items!.ItemContainers.Count is > 0 and < 30);
    }

    [TestMethod]
    public void TreeSelectKeepsTheBrowsingCandidateWhenLazyChildrenRefreshTheTree()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Root" };
        using var child = new DrawingTreeViewItem { Header = "Child" };
        using var picker = new DrawingTreeSelect
        {
            ItemsSource = new[] { root },
            HasUnloadedChildren = item => ReferenceEquals(item, root),
            LoadChildrenAsync = (_, _) => Task.FromResult<System.Collections.IEnumerable?>(new[] { child })
        };
        scene.Children.Add(picker);
        Layout(scene);
        scene.OnGotFocus(EventArgs.Empty);
        picker.IsDropDownOpen = true;
        Layout(scene);
        var body = Body(picker);
        var tree = (DrawingTreeView)body.ItemsPresenter!;
        DrawingInputRoutedEvents.RaiseKeyDown(body.SearchPresenter!, new KeyEventArgs(Key.Down));
        Assert.AreSame(root, tree.SelectedItem);
        DrawingInputRoutedEvents.RaiseKeyDown(tree, new KeyEventArgs(Key.Right));
        Layout(scene);
        Assert.IsTrue(tree.GetIsExpanded(root));
        Assert.AreSame(root, tree.SelectedItem);
        Assert.IsNull(picker.SelectedItem);
        DrawingInputRoutedEvents.RaiseKeyDown(tree, new KeyEventArgs(Key.Left));
        Assert.IsFalse(tree.GetIsExpanded(root));
        Assert.AreSame(root, tree.SelectedItem);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void TreeSelectReservesSpaceForDeepLabelsAndDisclosureWithoutChangingHierarchy(bool rtl)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Root" };
        var ancestors = new List<DrawingTreeViewItem> { root };
        for (var index = 1; index <= 14; index++)
        {
            var branch = new DrawingTreeViewItem { Header = $"Level {index}" };
            ancestors[index - 1].Items.Add(branch);
            ancestors.Add(branch);
        }
        const string fullLabel = "Long destination with the complete label retained for search, selection and accessibility";
        using var leaf = new DrawingTreeViewItem { Header = fullLabel };
        using var custom = new DrawingTreeViewItem { Header = "Custom header",
            HeaderTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "Custom multiline header", Wrapping = TextLayoutWrapping.Wrap }) };
        ancestors[^1].Items.Add(leaf);
        ancestors[^1].Items.Add(custom);
        using var picker = new DrawingTreeSelect { ItemsSource = new[] { root }, IsLeafSelectionOnly = true,
            FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight };
        scene.Content = picker;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        void Arrange(double width)
        {
            Adaptive.SetViewportWidth(scene, width);
            scene.Measure(width, 680);
            scene.Arrange(new Rect(0, 0, width, 680));
            scene.HitTest(Point.Zero);
        }
        Arrange(360);
        picker.Focus();
        picker.IsDropDownOpen = true;
        Arrange(360);
        var tree = (DrawingTreeView)Body(picker).ItemsPresenter!;
        foreach (var ancestor in ancestors) tree.SetIsExpanded(ancestor, true);
        Arrange(360);
        Assert.AreEqual(17, tree.VisibleItemCount);
        var scroll = (DrawingScrollViewer)tree.TemplateNameScope!.Get<DrawingTreeViewPresenter>("PART_ItemsPresenter").Scroll!;
        static IEnumerable<DrawingTreeViewRow> RowsIn(IDrawingElement visual)
        {
            if (visual is DrawingTreeViewRow row) yield return row;
            else if (visual is IDrawingContainer container)
                foreach (var child in container.Children)
                    if (!child.IsDisposed && ReferenceEquals(child.VisualParent, visual))
                        foreach (var nested in RowsIn(child)) yield return nested;
        }
        DrawingTreeViewRow RealizedRow(object item) => RowsIn(tree).Single(row => ReferenceEquals(row.Row!.Item, item));
        tree.SelectedItem = leaf;
        scroll.ScrollTo(scroll.ScrollableExtent);
        Arrange(360);
        var row = RealizedRow(leaf);
        var branchRow = RealizedRow(ancestors[^1]);
        var label = row.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        var disclosure = branchRow.TemplateNameScope!.Get<DrawingToggleButton>("PART_Expand");
        Assert.AreEqual(16, row.SemanticHierarchyState.Level);
        Assert.AreEqual(fullLabel, row.SemanticName);
        Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, ((DrawingTextBlock)label.PresentedContent!).EffectiveTrimming);
        Assert.IsTrue(label.LayoutRect.Width > 115);
        Assert.IsTrue(disclosure.LayoutRect.Width >= 48);
        var branchBounds = DrawingVisualGeometry.GetBounds(scene, branchRow)!.Value;
        var disclosureBounds = DrawingVisualGeometry.GetBounds(scene, disclosure)!.Value;
        var indent = rtl ? branchBounds.Right - disclosureBounds.Right : disclosureBounds.Left - branchBounds.Left;
        Assert.IsTrue(indent > 45 && indent < 155, $"Disclosure indentation was {indent}.");
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(row));

        tree.SelectedItem = custom;
        tree.ScrollSelectedItemIntoView();
        Arrange(360);
        var customRow = RealizedRow(custom);
        var suppliedLabel = (DrawingTextBlock)customRow.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter").PresentedContent!;
        Assert.AreEqual(TextLayoutWrapping.Wrap, suppliedLabel.EffectiveWrapping);
        Assert.AreEqual(TextLayoutTrimming.None, suppliedLabel.EffectiveTrimming);

        tree.SelectedItem = leaf;
        tree.ScrollSelectedItemIntoView();
        Arrange(1100);
        var wideBranch = RealizedRow(ancestors[^1]);
        branchBounds = DrawingVisualGeometry.GetBounds(scene, wideBranch)!.Value;
        var rowContent = DrawingVisualGeometry.GetBounds(scene, ((DrawingBorder)wideBranch.TemplateRoot!).Child!)!.Value;
        Assert.AreEqual(280d, rtl ? branchBounds.Right - rowContent.Right : rowContent.Left - branchBounds.Left, 1);
        Assert.IsTrue(ReferenceEquals(tree.SelectedItem, leaf));
    }

    [TestMethod]
    public void CascaderDomMapsOwnedLevelsSkipsDisabledItemsAndTracksExternalSelection()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var disabled = new DrawingTreeViewItem { Header = "Disabled", IsEnabled = false };
        using var root = new DrawingTreeViewItem { Header = "Root" };
        using var child = new DrawingTreeViewItem { Header = "Child" };
        root.Items.Add(child);
        using var picker = new DrawingCascader { ItemsSource = new[] { disabled, root } };
        scene.Children.Add(picker);
        Layout(scene);
        scene.OnGotFocus(EventArgs.Empty);
        picker.IsDropDownOpen = true;
        Layout(scene);
        var body = Body(picker);
        Assert.AreSame(picker, DomNativeControlPolicy.NativeTreeSelectTriggerOwner(picker.DropDownButton!));
        Assert.AreSame(picker, DomNativeControlPolicy.NativeTreeSelectPopupOwner(picker.DropDownPopup));
        DrawingListBox[] Levels() => DrawingTemplatedControl.EnumerateGeneratedTree(body.ItemsPresenter!)
            .OfType<DrawingListBox>().ToArray();
        var first = Levels().Single();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(first));
        Assert.IsFalse(first.IsItemEnabled(0));
        Assert.IsFalse(picker.BrowseItem(0, disabled));
        DrawingInputRoutedEvents.RaiseKeyDown(body.SearchPresenter!, new KeyEventArgs(Key.Down));
        Layout(scene);
        Assert.AreSame(root, first.SelectedItem);
        Assert.IsNull(picker.SelectedItem);
        var branch = Levels()[1];
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(branch));
        Assert.AreSame(branch, DomNativeControlPolicy.NativeListBoxOwner((DrawingScrollViewer)branch.Scroll!));
        var option = DrawingTemplatedControl.EnumerateGeneratedTree(branch).OfType<DrawingListBoxItem>().Single();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(option));
        picker.SelectedItem = child;
        Assert.AreSame(child, branch.SelectedItem);
        var popup = picker.DropDownPopup;
        picker.IsDropDownOpen = false;
        Assert.IsNull(DomNativeControlPolicy.NativeTreeSelectPopupOwner(popup));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(first));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CascaderFitsOneLevelInCompactWindowsAndKeepsFocusAndPathWhenWidened(bool rtl)
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Root" };
        using var child = new DrawingTreeViewItem { Header = "Child" };
        using var leaf = new DrawingTreeViewItem { Header = "Leaf" };
        using var forbidden = new DrawingTreeViewItem { Header = "Disabled", IsEnabled = false };
        root.Items.Add(child);
        child.Items.Add(forbidden);
        child.Items.Add(leaf);
        using var picker = new DrawingCascader { AutomationName = "Regions", ItemsSource = new[] { root },
            FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight };
        scene.Children.Add(picker);
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        var width = 390d;
        void Arrange()
        {
            scene.Measure(width, 680);
            scene.Arrange(new Rect(0, 0, width, 680));
            scene.HitTest(Point.Zero);
        }
        Arrange();
        picker.Focus();
        picker.IsDropDownOpen = true;
        Arrange();
        var body = Body(picker);
        DrawingListBox[] VisibleLevels() => DrawingTemplatedControl.EnumerateGeneratedTree(body.ItemsPresenter!)
            .OfType<DrawingListBox>().Where(level => level.IsVisible).ToArray();
        void KeyDown(Key key)
        {
            scene.OnKeyDown(new KeyEventArgs(key));
            scene.OnKeyUp(new KeyEventArgs(key));
            Arrange();
        }

        KeyDown(Key.Down);
        var first = VisibleLevels().Single();
        Assert.AreSame(first, scene.FocusedElement);
        Assert.AreSame(root, first.SelectedItem);
        Assert.IsTrue(first.LayoutRect.Width > 330);
        Assert.IsNull(picker.SelectedItem);
        KeyDown(rtl ? Key.Left : Key.Right);
        var second = VisibleLevels().Single();
        Assert.AreEqual("Root", second.AutomationName);
        Assert.AreSame(second, scene.FocusedElement);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(second));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(first));

        // A browser or assistive-technology invocation of an already selected branch enters it.
        Assert.IsTrue(second.SelectSemanticVirtualItem(0, true, false));
        Arrange();
        var third = VisibleLevels().Single();
        Assert.AreSame(third, scene.FocusedElement);
        Assert.IsFalse(third.IsItemEnabled(0));
        Assert.AreSame(leaf, third.SelectedItem);
        Assert.IsNull(picker.SelectedItem);

        width = 950;
        Arrange();
        CollectionAssert.AreEqual(new[] { first, second, third }, VisibleLevels());
        Assert.AreSame(third, scene.FocusedElement);
        width = 390;
        Arrange();
        Assert.AreSame(third, VisibleLevels().Single());
        Assert.AreSame(third, scene.FocusedElement);

        var back = ((DrawingGrid)body.ItemsPresenter!).Children.OfType<DrawingButton>().Single();
        Assert.IsTrue(back.IsVisible);
        Assert.IsTrue(back.InvokeSemantic());
        Arrange();
        Assert.AreSame(second, VisibleLevels().Single());
        Assert.AreSame(second, scene.FocusedElement);
        Assert.AreSame(child, second.SelectedItem);
        Assert.AreEqual(0, second.SemanticFocusedIndex);
        KeyDown(rtl ? Key.Right : Key.Left);
        Assert.AreSame(first, VisibleLevels().Single());
        Assert.AreSame(root, first.SelectedItem);
        KeyDown(Key.Enter);
        KeyDown(Key.Enter);
        Assert.AreSame(third, VisibleLevels().Single());

        picker.IsDropDownOpen = false;
        Assert.AreSame(picker, scene.FocusedElement);
        picker.IsDropDownOpen = true;
        Arrange();
        Assert.AreSame(third, VisibleLevels().Single());
        KeyDown(Key.Down);
        KeyDown(Key.Enter);
        CollectionAssert.AreEqual(new object[] { root, child, leaf }, picker.SelectedPath.ToArray());
        Assert.IsFalse(picker.IsDropDownOpen);
        Assert.AreSame(picker, scene.FocusedElement);

        picker.IsDropDownOpen = true;
        picker.SearchText = "Leaf";
        Arrange();
        var results = VisibleLevels().Single();
        Assert.AreSame(leaf, results.SelectedItem);
        Assert.IsTrue(results.SelectSemanticVirtualItem(0, true, false));
        Assert.IsFalse(picker.IsDropDownOpen);
        picker.IsDropDownOpen = true;
        picker.SearchText = "";
        Arrange();
        Assert.AreSame(leaf, VisibleLevels().Single().SelectedItem);
    }

    [TestMethod]
    public Task CompactCascaderEntersTheRequestedLazyLevelWhenItsChildrenArrive() => DrawingUiThreadTest.Run(async dispatcher =>
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Remote" };
        using var leaf = new DrawingTreeViewItem { Header = "Loaded" };
        var children = new TaskCompletionSource<System.Collections.IEnumerable?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        using var picker = new DrawingCascader
        {
            Dispatcher = dispatcher,
            ItemsSource = new[] { root },
            HasUnloadedChildren = item => ReferenceEquals(item, root),
            LoadChildrenAsync = (_, _) => { requests++; return children.Task; }
        };
        scene.Children.Add(picker);
        scene.OnLoaded();
        scene.Measure(400, 680);
        scene.Arrange(new Rect(0, 0, 400, 680));
        scene.OnGotFocus(EventArgs.Empty);
        picker.Focus();
        picker.IsDropDownOpen = true;
        scene.HitTest(Point.Zero);
        scene.OnKeyDown(new KeyEventArgs(Key.Down));
        scene.OnKeyUp(new KeyEventArgs(Key.Down));
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        scene.OnKeyUp(new KeyEventArgs(Key.Right));
        Assert.AreEqual(1, picker.OpenLevelCount);
        var pending = picker.ExpandAsync(root);
        await Task.Run(() => children.SetResult(new[] { leaf }));
        Assert.IsTrue(await pending);
        scene.HitTest(Point.Zero);
        Assert.AreEqual(1, requests);
        var active = DrawingTemplatedControl.EnumerateGeneratedTree(Body(picker).ItemsPresenter!)
            .OfType<DrawingListBox>().Single(level => level.IsVisible);
        Assert.AreSame(active, scene.FocusedElement);
        Assert.AreSame(leaf, active.SelectedItem);
        Assert.IsNull(picker.SelectedItem);
    });

    [TestMethod]
    public void CascaderRestoresBothLongColumnsAndKeepsTheBranchWhenMovingFocus()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var branch = "Long branch";
        var children = Enumerable.Range(1, 34_000).Select(index => "Child " + index).ToArray();
        var roots = new[] { branch }.Concat(Enumerable.Range(1, 34_000).Select(index => "Root " + index)).ToArray();
        using var picker = new DrawingCascader
        {
            AutomationName = "Cascader",
            ItemsSource = roots,
            ItemTemplate = new DrawingTreeDataTemplate(item => new DrawingTextBlock { Text = (string)item! },
                item => ReferenceEquals(item, branch) ? children : null)
        };
        scene.Children.Add(picker);
        Layout(scene);
        scene.OnGotFocus(EventArgs.Empty);
        picker.Focus();
        picker.IsDropDownOpen = true;
        Layout(scene);
        var body = Body(picker);
        DrawingListBox Level(string name) => DrawingTemplatedControl.EnumerateGeneratedTree(body.ItemsPresenter!)
            .OfType<DrawingListBox>().Single(level => level.AutomationName == name);
        static DrawingScrollViewer Scroll(DrawingListBox list) => (DrawingScrollViewer)list.Scroll!;
        void KeyDown(Key key)
        {
            scene.OnKeyDown(new KeyEventArgs(key));
            scene.OnKeyUp(new KeyEventArgs(key));
            Layout(scene);
        }

        Assert.IsTrue(picker.BrowseItem(0, branch));
        Layout(scene);
        var first = Level("Cascader");
        var second = Level(branch);
        foreach (var level in new[] { first, second })
        {
            var scroll = Scroll(level);
            var part = scroll.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
            Assert.AreSame(scroll.Items, DomNativeControlPolicy.NativeStackScrollItems(part, out var owner, out _));
            Assert.AreSame(level, owner);
        }
        Assert.IsTrue(picker.BrowseItem(1, children[15]));
        Scroll(first).ScrollTo(749_700.25);
        Scroll(second).ScrollTo(1_060_000.5);
        Layout(scene);
        picker.IsDropDownOpen = false;
        Assert.AreSame(picker, scene.FocusedElement);
        picker.IsDropDownOpen = true;
        Layout(scene);
        Assert.AreSame(picker.DropDownSearch, scene.FocusedElement);
        Assert.AreSame(first, Level("Cascader"));
        Assert.AreSame(second, Level(branch));
        Assert.AreEqual(749_700.25, Scroll(first).VerticalOffset);
        Assert.AreEqual(1_060_000.5, Scroll(second).VerticalOffset);
        Assert.IsNull(picker.SelectedItem);

        KeyDown(Key.Down);
        Assert.AreSame(first, scene.FocusedElement);
        Assert.AreSame(branch, first.SelectedItem);
        Assert.IsGreaterThan(20_000, first.SemanticFocusedIndex);
        KeyDown(Key.Right);
        Assert.AreSame(second, scene.FocusedElement);
        Assert.AreSame(children[15], second.SelectedItem);
        Assert.IsGreaterThan(30_000, second.SemanticFocusedIndex);
        KeyDown(Key.Left);
        Assert.AreSame(first, scene.FocusedElement);
        Assert.AreEqual(749_700.25, Scroll(first).VerticalOffset);
        Assert.AreEqual(1_060_000.5, Scroll(second).VerticalOffset);
        Assert.IsNull(picker.SelectedItem);

        picker.IsDropDownOpen = false;
        picker.SelectedItem = children[^1];
        picker.IsDropDownOpen = true;
        Layout(scene);
        Assert.AreEqual(0, Scroll(first).VerticalOffset);
        Assert.AreEqual(Scroll(second).ScrollableExtent, Scroll(second).VerticalOffset);
        KeyDown(Key.Down);
        Assert.AreSame(first, scene.FocusedElement);
        Assert.AreEqual(0, first.SemanticFocusedIndex);
        KeyDown(Key.Right);
        Assert.AreSame(second, scene.FocusedElement);
        Assert.AreEqual(children.Length - 1, second.SemanticFocusedIndex);

        picker.IsDropDownOpen = false;
        picker.SelectedItem = roots[^1];
        picker.IsDropDownOpen = true;
        Layout(scene);
        Assert.AreEqual(1, picker.OpenLevelCount);
        Assert.AreSame(roots[^1], first.SelectedItem);
        Assert.AreEqual(Scroll(first).ScrollableExtent, Scroll(first).VerticalOffset);
        Assert.IsTrue(second.IsDisposed);

        picker.SearchText = "No matches";
        Layout(scene);
        Assert.AreEqual(0, first.SemanticItemCount);
        Assert.AreEqual(0, Scroll(first).VerticalOffset);
    }

    [TestMethod]
    public void FailedChromeFactoryKeepsActivePartsAndEmptyStateThenCanRecover()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var combo = new DrawingComboBox { DropDownTemplate = LayoutTemplate(false), EmptyContent = "No matches" };
        scene.Children.Add(combo); Layout(scene); combo.IsDropDownOpen = true; Layout(scene);
        var body = Body(combo); var old = body.TemplateRoot;
        Assert.IsTrue(body.EmptyPresenter!.IsVisible); Assert.IsFalse(combo.DropDownList.IsVisible);
        Assert.ThrowsExactly<InvalidOperationException>(() => combo.DropDownTemplate = new DrawingControlTemplate(_ => throw new InvalidOperationException("factory")));
        Assert.AreSame(old, body.TemplateRoot); Assert.IsFalse(old!.IsDisposed); Assert.IsFalse(combo.DropDownList.IsDisposed);
        combo.DropDownTemplate = LayoutTemplate(true); combo.ItemsSource = new[] { "First" }; Layout(scene);
        Assert.IsTrue(combo.DropDownList.IsVisible); Assert.IsFalse(body.EmptyPresenter.IsVisible);
        Assert.AreEqual("No matches", ((DrawingContentControl)body.EmptyPresenter).Content);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void OpenDropdownChromeReplacementHasBoundedCostAndReleasesOldTrees()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var combo = new DrawingComboBox { Width = 320, ItemsSource = Enumerable.Range(0, 80).Select(i => "Option " + i).ToArray(), DropDownTemplate = LayoutTemplate(false) };
        scene.Children.Add(combo); Layout(scene); combo.IsDropDownOpen = true; Layout(scene);
        var body = Body(combo); var list = combo.DropDownList; var first = LayoutTemplate(false); var second = LayoutTemplate(true);
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) { var old = body.TemplateRoot; combo.DropDownTemplate = i % 2 == 0 ? second : first; Layout(scene); Assert.IsTrue(old!.IsDisposed); }
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"Dropdown chrome: 50 live replacements, 80 options, 1280x840 scene, no drawing: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B.");
        Assert.AreSame(list, body.ItemsPresenter); Assert.IsTrue(combo.IsDropDownOpen);
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, bytes);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public Task ChromeReplacementKeepsAnInFlightHierarchyLoad(bool cascader) => DrawingUiThreadTest.Run(async dispatcher =>
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Remote" }; using var child = new DrawingTreeViewItem { Header = "Loaded" };
        var completion = new TaskCompletionSource<System.Collections.IEnumerable?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        using DrawingTreeSelect picker = cascader ? new DrawingCascader() : new DrawingTreeSelect();
        picker.Dispatcher = dispatcher; picker.ItemsSource = new[] { root }; picker.HasUnloadedChildren = item => ReferenceEquals(item, root);
        picker.LoadChildrenAsync = (_, token) => { requests++; return completion.Task; };
        scene.Children.Add(picker); Layout(scene); picker.IsDropDownOpen = true; Layout(scene);
        var body = Body(picker); var search = body.SearchPresenter; var functional = body.ItemsPresenter;
        var pending = picker.ExpandAsync(root); Assert.IsFalse(pending.IsCompleted);
        picker.DropDownTemplate = LayoutTemplate(true); Layout(scene);
        Assert.AreSame(search, body.SearchPresenter); Assert.AreSame(functional, body.ItemsPresenter);
        await Task.Run(() => completion.SetResult(new[] { child }));
        Assert.IsTrue(await pending); Assert.AreEqual(1, requests); Assert.IsTrue(picker.IsDropDownOpen);
        Assert.IsTrue(picker.SelectItem(child)); Assert.AreEqual(2, picker.SelectedPath.Count);
        Assert.AreEqual(0, root.Items.Count, "Loaded explicit nodes remain borrowed.");
    });

    [TestMethod]
    public void RoutedLayoutSwitchKeepsFocusAndTheNextNavigationKey()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var first = new DrawingComboBox { ItemsSource = new[] { "A", "B", "C" }, Width = 240 };
        using var second = new DrawingComboBox { ItemsSource = new[] { "X", "Y" }, Width = 240 };
        var stack = new DrawingStack(); stack.Children.Add(first); stack.Children.Add(second); scene.Children.Add(stack); Layout(scene); scene.OnGotFocus(EventArgs.Empty);
        first.IsDropDownOpen = true; Layout(scene);
        scene.OnKeyDown(new KeyEventArgs(Key.Down)); Assert.AreEqual(0, first.DropDownList.SelectedIndex);
        using var switchKey = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        { if (e.Key.Key == Key.F7) { first.DropDownTemplate = second.DropDownTemplate = LayoutTemplate(true); e.Handled = true; } });
        scene.OnKeyDown(new KeyEventArgs(Key.F7)); Assert.AreSame(first.DropDownList, scene.FocusedElement);
        Assert.IsTrue(first.DropDownList.IsFocused, "The retained leaf must receive GotFocus as well as scene identity restoration.");
        scene.OnKeyDown(new KeyEventArgs(Key.Down)); Assert.AreEqual(1, first.DropDownList.SelectedIndex);
    }

    [TestMethod]
    public void DefaultCascaderMeasuresItsContentInsteadOfFillingTheSceneWidth()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingCascader { Width = 300, ItemsSource = new[] { "A", "B" } };
        scene.Children.Add(picker); Layout(scene); picker.IsDropDownOpen = true; Layout(scene);
        var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single();
        Assert.IsLessThan(800d, popup.LayoutRect.Width, "Content-sized multi-column dropdown must not expand to the 1280-wide scene.");
    }
}
