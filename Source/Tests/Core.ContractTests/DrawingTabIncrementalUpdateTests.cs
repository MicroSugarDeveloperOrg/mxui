using System.Collections;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTabIncrementalUpdateTests
{
    private sealed class CountedTabs : DrawingTabControl
    {
        public int Changes, Refreshes;
        protected override void OnItemsChanged() { Changes++; base.OnItemsChanged(); }
        public override void RefreshItems() { Refreshes++; base.RefreshItems(); }
    }
    private sealed class AncestryTab : DrawingTabItem
    {
        public Action? Changed;
        public int AncestryChanges;
        public override void OnAncestryChanged() { AncestryChanges++; base.OnAncestryChanged(); Changed?.Invoke(); }
    }
    private static DrawingTabStripPresenter Strip(DrawingTabControl tabs)
    {
        var resources = AntDesignStyles.CreateResources();
        tabs.Resources.MergedDictionaries.Add(resources);
        Assert.IsTrue(resources.TryFindResource(typeof(DrawingTabControl), out var theme));
        tabs.Theme = (DrawingControlTheme)theme!;
        tabs.ApplyTemplate(); tabs.Arrange(new Rect(0, 0, 400, 140));
        var strip = tabs.TemplateNameScope!.Find<DrawingTabStripPresenter>("PART_TabStrip")!;
        foreach (var header in strip.Children.OfType<DrawingTabHeader>()) header.ApplyTemplate();
        return strip;
    }
    [TestMethod]
    public void ClosingNonselectedTabCommitsOnceAndRetainsHeadersPagesAndLogicalScope()
    {
        using var a = new DrawingTabItem { Header = "A", Content = "page A" };
        using var b = new DrawingTabItem { Header = "B", Content = "page B" };
        using var c = new AncestryTab { Header = "C", Content = "page C" };
        var source = new ObservableCollection<DrawingTabItem> { a, b, c };
        using var tabs = new CountedTabs { ItemsSource = source, IsTabCloseEnabled = true };
        tabs.Select(2); var strip = Strip(tabs); var old = strip.Children.ToArray();
        var template = ((DrawingTabHeader)old[2]).TemplateRoot;
        var logicalChanges = c.AncestryChanges;
        var changes = tabs.Changes; var selection = 0; var content = 0;
        tabs.SelectionChanged += (_, _) => selection++;
        tabs.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(tabs.SelectedContent)) content++; };
        Assert.IsTrue(tabs.CloseTab(0));
        Assert.AreEqual(changes + 1, tabs.Changes); Assert.AreEqual(0, tabs.Refreshes);
        Assert.AreEqual(0, selection); Assert.AreEqual(0, content); Assert.AreEqual(logicalChanges, c.AncestryChanges);
        Assert.AreSame(c, tabs.SelectedItem); Assert.AreEqual(1, tabs.SelectedIndex);
        Assert.AreSame(old[1], strip.Children[0]); Assert.AreSame(old[2], strip.Children[1]);
        Assert.AreSame(template, ((DrawingTabHeader)old[2]).TemplateRoot);
        Assert.IsTrue(old[0].IsDisposed); Assert.IsFalse(a.IsDisposed); Assert.IsNull(a.LogicalParent);
        Assert.AreSame(tabs, c.LogicalParent);
    }
    [TestMethod]
    public void ClosingSelectedTabPublishesOnlyTheFinalNeighborAndThenEmptySelection()
    {
        var source = new ObservableCollection<string> { "A", "B", "C" };
        using var tabs = new CountedTabs { ItemsSource = source, IsTabCloseEnabled = true };
        tabs.Select(1); var selected = new List<object?>(); var contents = new List<object?>();
        tabs.SelectionChanged += (_, _) => selected.Add(tabs.SelectedItem);
        tabs.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(tabs.SelectedContent)) contents.Add(tabs.SelectedContent); };
        Assert.IsTrue(tabs.CloseTab(1));
        CollectionAssert.AreEqual(new object?[] { "C" }, selected); CollectionAssert.AreEqual(selected, contents);
        Assert.IsTrue(tabs.CloseTab(1)); Assert.AreEqual("A", tabs.SelectedItem);
        Assert.IsTrue(tabs.CloseTab(0)); Assert.AreEqual(-1, tabs.SelectedIndex); Assert.IsNull(tabs.SelectedContent);
        Assert.AreEqual(3, selected.Count);
    }
    [TestMethod]
    public void SilentListCloseAndMoveRetainSelectionAndOnlySynchronizeOnce()
    {
        var source = new ArrayList { "A", "B", "C" };
        using var tabs = new CountedTabs { ItemsSource = source, IsTabCloseEnabled = true, IsTabReorderEnabled = true };
        tabs.Select(1); var changes = tabs.Changes; var selections = 0;
        tabs.SelectionChanged += (_, _) => selections++;
        Assert.IsTrue(tabs.MoveTab(1, 0)); Assert.AreEqual("B", tabs.SelectedItem); Assert.AreEqual(0, tabs.SelectedIndex);
        Assert.AreEqual(changes + 1, tabs.Changes); Assert.AreEqual(0, selections);
        Assert.IsTrue(tabs.CloseTab(2)); Assert.AreEqual(changes + 2, tabs.Changes); Assert.AreEqual(0, selections);
    }
    [TestMethod]
    public void ObservableReorderKeepsHeaderIdentityAndDoesNotPublishIntermediateContent()
    {
        var source = new ObservableCollection<string> { "A", "B", "C" };
        using var tabs = new CountedTabs { ItemsSource = source, IsTabReorderEnabled = true };
        tabs.Select(1); var strip = Strip(tabs); var old = strip.Children.ToArray(); var changes = tabs.Changes;
        var events = 0; tabs.SelectionChanged += (_, _) => events++;
        Assert.IsTrue(tabs.MoveTab(1, 2)); Assert.AreEqual(changes + 1, tabs.Changes); Assert.AreEqual(0, events);
        CollectionAssert.AreEqual(new[] { old[0], old[2], old[1] }, strip.Children.ToArray());
        ((DrawingTabHeader)old[2]).OnClick(); Assert.AreEqual("C", tabs.SelectedItem);
    }
    [TestMethod]
    public void DirectCollectionChangesAndHeaderUpdatesKeepOtherTemplatesAlive()
    {
        using var a = new DrawingTabItem { Header = "A", Content = "first" };
        using var b = new DrawingTabItem { Header = "B", Content = "second" };
        using var c = new DrawingTabItem { Header = "C", Content = "third" };
        var source = new ObservableCollection<DrawingTabItem> { a, b };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true };
        var strip = Strip(tabs); var first = (DrawingTabHeader)strip.Children[0]; var root = first.TemplateRoot;
        source.Insert(0, c); Assert.AreSame(first, strip.Children[1]);
        a.Header = "updated"; a.IsEnabled = false; tabs.IsTabCloseEnabled = false;
        Assert.AreSame(first, strip.Children[1]); Assert.AreSame(root, first.TemplateRoot);
        Assert.AreEqual("updated", first.AutomationName); Assert.IsFalse(first.IsEnabled); Assert.IsFalse(first.IsCloseButtonVisible);
        source.Move(1, 2); Assert.AreSame(first, strip.Children[2]); Assert.AreSame(tabs, a.LogicalParent);
        source.Remove(b); Assert.AreSame(first, strip.Children[1]); Assert.AreSame(root, first.TemplateRoot);
    }
    [TestMethod]
    public void DuplicateItemsCloseTheirOwnOccurrenceAndRetainedButtonsUseCurrentIndexes()
    {
        var repeated = new object(); var source = new ObservableCollection<object> { repeated, repeated, new object() };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true };
        var strip = Strip(tabs); var first = (DrawingTabHeader)strip.Children[0]; var third = (DrawingTabHeader)strip.Children[2];
        var second = (DrawingTabHeader)strip.Children[1];
        second.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!.OnClick();
        Assert.AreEqual(2, source.Count); Assert.AreSame(first, strip.Children[0]); Assert.IsTrue(second.IsDisposed);
        third.OnClick(); Assert.AreEqual(1, tabs.SelectedIndex); Assert.AreSame(source[1], tabs.SelectedItem);
        third.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!.OnClick(); Assert.AreEqual(1, source.Count);
    }
    [TestMethod]
    public void RemovingFirstDuplicatePreservesSecondOccurrenceHeaderAndMovingItKeepsItsIdentity()
    {
        var same = new object(); var source = new ObservableCollection<object> { same, same, new object() };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true, IsTabReorderEnabled = true };
        var strip = Strip(tabs); var first = strip.Children[0]; var second = strip.Children[1];
        tabs.CloseTab(0); Assert.IsTrue(first.IsDisposed); Assert.AreSame(second, strip.Children[0]);
        tabs.MoveTab(0, 1); Assert.AreSame(second, strip.Children[1]);
    }
    [TestMethod]
    public void DuplicateSelectionPreservesOccurrenceRatherThanSelectingFirstEqualItem()
    {
        var same = new object(); var source = new ObservableCollection<object> { same, same, same, new object() };
        using var tabs = new DrawingTabControl { ItemsSource = source, IsTabCloseEnabled = true, IsTabReorderEnabled = true };
        tabs.Select(2); tabs.CloseTab(0); Assert.AreEqual(1, tabs.SelectedIndex);
        tabs.MoveTab(1, 0); Assert.AreEqual(0, tabs.SelectedIndex);
        tabs.Select(1); tabs.CloseTab(1); Assert.AreSame(source[1], tabs.SelectedItem); Assert.AreEqual(1, tabs.SelectedIndex);
    }
    [TestMethod]
    public void LogicalRemovalCallbackCanReplaceTheSourceWithoutReattachingStaleTabs()
    {
        using var first = new AncestryTab { Header = "old" };
        using var second = new DrawingTabItem { Header = "retained" };
        using var replacement = new DrawingTabItem { Header = "new" };
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<DrawingTabItem> { first, second }, IsTabCloseEnabled = true };
        var once = false;
        first.Changed = () =>
        {
            if (first.LogicalParent is not null || once) return;
            once = true; tabs.ItemsSource = new ObservableCollection<DrawingTabItem> { replacement };
        };
        tabs.CloseTab(0);
        Assert.AreSame(replacement, tabs.SelectedItem); Assert.AreSame(tabs, replacement.LogicalParent);
        Assert.IsNull(first.LogicalParent); Assert.IsNull(second.LogicalParent);
        first.Changed = null;
    }
    [TestMethod]
    public void ClosingDoesNotDisposeBorrowedPageAndTemplateReplacementDisposesOnlyGeneratedHeaders()
    {
        using var content = new DrawingTextBox { Text = "borrowed" };
        using var first = new DrawingTabItem { Header = "A", Content = content };
        using var second = new DrawingTabItem { Header = "B", Content = "other" };
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<DrawingTabItem> { first, second }, IsTabCloseEnabled = true };
        var strip = Strip(tabs); var secondHeader = strip.Children[1]; var template = tabs.Template;
        tabs.CloseTab(0); Assert.IsFalse(content.IsDisposed); Assert.IsNull(content.VisualParent); Assert.AreSame(first, content.LogicalParent);
        tabs.Template = null; Assert.IsTrue(secondHeader.IsDisposed); Assert.IsFalse(second.IsDisposed);
        tabs.Template = template; Assert.AreEqual("other", tabs.SelectedContent);
    }
    [TestMethod]
    public void CancelOrSourceReplacementDuringClosingDoesNotMutateTheOldSource()
    {
        var old = new ObservableCollection<string> { "A", "B" }; var next = new ObservableCollection<string> { "C" };
        using var tabs = new CountedTabs { ItemsSource = old, IsTabCloseEnabled = true };
        tabs.TabClosing += (_, _) => tabs.ItemsSource = next;
        Assert.IsFalse(tabs.CloseTab(0)); Assert.AreEqual(2, old.Count); Assert.AreEqual("C", tabs.SelectedItem);
    }
    [TestMethod]
    public void RetainedFocusIsNotMovedButClosingFocusedHeaderRestoresToSelection()
    {
        using var scene = new DrawingScene(null);
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<string> { "A", "B", "C" }, IsTabCloseEnabled = true };
        scene.Children.Add(tabs); var strip = Strip(tabs); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var second = (DrawingTabHeader)strip.Children[1]; tabs.Select(1);
        var close = second.TemplateNameScope!.Find<DrawingButton>("PART_CloseButton")!;
        Assert.IsTrue(close.Focus()); Assert.AreSame(close, scene.FocusedElement);
        tabs.CloseTab(2); Assert.AreSame(close, scene.FocusedElement);
        tabs.CloseTab(1); Assert.AreSame(strip.Children[0], scene.FocusedElement);
    }
}
