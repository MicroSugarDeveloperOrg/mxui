using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingListBoxContractTests
{
    [TestMethod]
    public void AppendRetainsScrolledRowsButInsertionAndReplacementUpdateTheirItems()
    {
        var source = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"row{i}"));
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { ItemsSource = source, Height = 96, ItemExtent = 32 };
        scene.Children.Add(list);
        using var styles = AntDesignStyles.Attach(scene);
        list.Measure(210, 96);
        list.Arrange(new Rect(0, 0, 210, 96));
        var rows = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter").Items!;
        list.SelectedIndex = 50;
        list.ScrollIntoView(50);
        var original = rows.ItemContainers.ToArray();
        Assert.IsTrue(rows.RealizationStart > 0 && original.Length > 0);
        source.Add("last");
        CollectionAssert.AreEqual(original, rows.ItemContainers.ToArray());
        source.Insert(0, "first");
        Assert.AreEqual(51, list.SelectedIndex);
        Assert.AreEqual("row50", list.SelectedItem);
        source[rows.RealizationStart] = "replacement";
        foreach (var row in rows.ItemContainers.Cast<DrawingListBoxItem>())
            Assert.AreSame(source[row.ItemIndex], row.Item);
        list.ScrollIntoView(source.Count - 1);
        Assert.AreEqual("last", rows.ItemContainers.Last().Item);
    }

    [TestMethod]
    public void LargeSelectionDiffRetainsDuplicateNullAndReferenceOccurrenceSemantics()
    {
        var duplicate = new object(); var source = new ObservableCollection<object?>(Enumerable.Repeat<object?>(null, 9).Concat(Enumerable.Repeat<object?>(duplicate, 20)).Concat(new object?[] { 1, 1, 2 }));
        using var list = new DrawingListBox { ItemsSource = source, SelectionMode = SelectionMode.Multiple };
        list.SelectAll(); var changes = new List<SelectionChangedEventArgs>(); list.SelectionChanged += (_, e) => changes.Add(e);
        source.Move(0, 20); Assert.AreEqual(0, changes.Count);
        source.RemoveAt(0); Assert.AreEqual(1, changes.Count); Assert.IsNull(changes[0].RemovedItems.Single());
        source.Remove(duplicate); Assert.AreEqual(2, changes.Count); Assert.AreSame(duplicate, changes[1].RemovedItems.Single());
        source.Remove(1); Assert.AreEqual(3, changes.Count); Assert.AreEqual(1, changes[2].RemovedItems.Single());
        list.ClearSelection(); Assert.AreEqual(0, list.SelectedItems.Count); Assert.AreEqual(source.Count, changes[3].RemovedItems.Count);
    }
    [TestMethod]
    public void DisposingTemplatePresenterBeforeOwnerStillAllowsTemplateRemoval()
    {
        using var list = new DrawingListBox { ItemsSource = new[] { "one", "two" },
            Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingListBoxResources.Create(), typeof(DrawingListBox)), Height = 64 };
        list.Measure(200, 64); list.Arrange(new Rect(0, 0, 200, 64));
        var presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        presenter.Dispose();
        list.Dispose();
        Assert.IsTrue(list.IsDisposed);
        Assert.IsNull(presenter.Items);
    }

    [TestMethod]
    public void CollectionChangesPreserveSelectedOccurrencesAndReportActualRemovedItems()
    {
        var first = new object(); var duplicate = new object(); var last = new object();
        var source = new ObservableCollection<object> { first, duplicate, duplicate, last };
        using var list = new DrawingListBox { ItemsSource = source, SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle };
        list.Select(1); list.Select(2);
        var events = new List<SelectionChangedEventArgs>(); list.SelectionChanged += (_, e) => events.Add(e);
        source.Insert(0, new object());
        CollectionAssert.AreEqual(new[] { 2, 3 }, list.SelectedIndexes.ToArray()); Assert.AreEqual(0, events.Count);
        source.Move(3, 0);
        CollectionAssert.AreEqual(new[] { 0, 3 }, list.SelectedIndexes.ToArray()); Assert.AreEqual(0, events.Count);
        source.RemoveAt(0); Assert.AreEqual(1, list.SelectedItems.Count);
        Assert.AreSame(duplicate, events.Single().RemovedItems.Single());
        source[2] = new object(); Assert.AreEqual(-1, list.SelectedIndex); Assert.AreEqual(2, events.Count);
    }

    [TestMethod]
    public void RangeToggleAlwaysSelectedAndInvalidSelectedItemRemainConsistent()
    {
        using var list = new DrawingListBox { ItemsSource = Enumerable.Range(0, 8).ToArray(), SelectionMode = SelectionMode.Multiple };
        list.Select(2); list.Select(5, extend: true);
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 5 }, list.SelectedIndexes.ToArray());
        list.Select(3, toggle: true);
        CollectionAssert.AreEqual(new[] { 2, 4, 5 }, list.SelectedIndexes.ToArray());
        list.SelectedItem = 99; Assert.AreEqual(-1, list.SelectedIndex); Assert.IsNull(list.SelectedItem);
        list.SelectionMode = SelectionMode.AlwaysSelected; Assert.AreEqual(0, list.SelectedIndex);
        list.ClearSelection(); Assert.AreEqual(0, list.SelectedIndex);
        list.SelectedIndex = 200; Assert.AreEqual(0, list.SelectedIndex);
        list.ItemsSource = Array.Empty<int>(); Assert.AreEqual(-1, list.SelectedIndex);
    }

    [TestMethod]
    public void AntDesignTemplateRealizesBoundedRowsAndSelectionSurvivesScrollingAndTemplateReplacement()
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { ItemsSource = Enumerable.Range(0, 5000).ToArray(), Height = 96, ItemExtent = 32 };
        scene.Children.Add(list); using var styles = AntDesignStyles.Attach(scene);
        list.Measure(210, 96); list.Arrange(new Rect(0, 0, 210, 96));
        var presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        Assert.IsNotNull(presenter.Items); Assert.IsTrue(presenter.Items.ItemContainers.Count <= 5);
        list.SelectedIndex = 4999; list.ScrollIntoView(4999);
        Assert.AreEqual(4999, list.SelectedIndex);
        Assert.IsTrue(presenter.Items.RealizationStart > 4990);
        var selected = presenter.Items.ItemContainers.OfType<DrawingListBoxItem>().Single(item => item.IsSelected);
        Assert.AreEqual(4999, selected.ItemIndex); Assert.IsNotNull(selected.Foreground);
        var old = presenter; list.Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingListBoxResources.Create(), typeof(DrawingListBox));
        Assert.IsTrue(old.IsDisposed); Assert.AreEqual(4999, list.SelectedIndex);
        list.Measure(210, 96); list.Arrange(new Rect(0, 0, 210, 96)); list.ScrollIntoView(4999);
        presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        Assert.IsTrue(presenter.Items!.ItemContainers.OfType<DrawingListBoxItem>().Any(item => item.ItemIndex == 4999 && item.IsSelected));
    }

    [TestMethod]
    public void GeneratedRowsNeverOwnDataEvenWhenDataIsADrawingElement()
    {
        using var data = new DrawingTextBlock { Text = "borrowed" };
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { ItemsSource = new[] { data }, Height = 32 };
        scene.Children.Add(list); using var styles = AntDesignStyles.Attach(scene);
        list.Measure(210, 32); list.Arrange(new Rect(0, 0, 210, 32));
        Assert.IsNull(data.VisualParent); Assert.IsNull(data.LogicalParent);
        list.Dispose(); Assert.IsFalse(data.IsDisposed);
    }

    [TestMethod]
    public void ReentrantSelectionAndMissingItemAmongNullValuesKeepScalarsConsistent()
    {
        using var list = new DrawingListBox { ItemsSource = new object?[] { null, "one", "two" } };
        list.SelectionChanged += (_, _) => { if (list.SelectedIndex == 1) list.Select(2); };
        list.SelectedIndex = 1;
        Assert.AreEqual(2, list.SelectedIndex); Assert.AreEqual("two", list.SelectedItem);
        CollectionAssert.AreEqual(new[] { 2 }, list.SelectedIndexes.ToArray());
        list.SelectedItem = new object();
        Assert.AreEqual(-1, list.SelectedIndex); Assert.IsNull(list.SelectedItem); Assert.AreEqual(0, list.SelectedIndexes.Count);
    }
}
