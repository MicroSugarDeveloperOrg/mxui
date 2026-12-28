using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DisplayMemberContractTests
{
    private sealed class Row : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private string _label = "";
        private Row? _child;
        public string Label { get => _label; set { _label = value; PropertyChanged?.Invoke(this, new(nameof(Label))); } }
        public Row? Child { get => _child; set { _child = value; PropertyChanged?.Invoke(this, new(nameof(Child))); } }
    }

    private static DrawingStyleBinding Path() => DrawingStyleBinding.DataContext(null,
        new DrawingBindingPathSegment(typeof(Row), static o => ((Row)o).Child, nameof(Row.Child)),
        new DrawingBindingPathSegment(typeof(Row), static o => ((Row)o).Label, nameof(Row.Label)));

    [TestMethod]
    public void AutoCompleteFiltersOnProjectedTextAndPreservesTheSource()
    {
        var match = new Row { Child = new Row { Label = "London" } };
        using var box = new DrawingAutoCompleteBox
        {
            DisplayMemberBinding = Path(),
            ItemsSource = new[] { new Row { Child = new Row { Label = "Berlin" } }, match },
            Text = "Lon"
        };
        Assert.AreEqual(1, box.Suggestions.Count);
        Assert.AreSame(match, box.Suggestions[0]);
        Assert.IsFalse(box.IsDropDownOpen);
        Assert.AreEqual(-1, box.SelectedIndex);
    }

    [TestMethod]
    public void RecyclingRebindsProjectedLabelsWithoutObservingPreviousRows()
    {
        var old = new Row { Child = new Row { Label = "Red" } };
        var next = new Row { Child = new Row { Label = "Blue" } };
        using var host = new DrawingItemsControl { DisplayMemberBinding = Path(), ContainerRecycleLimit = 4 };
        host.SetRealizationWindow(0, 1);
        host.ItemsSource = new[] { old, next };
        host.ItemContainers[0].ApplyTemplate();
        host.SetRealizationWindow(1, 1);
        var cell = host.ItemContainers.Single();
        cell.ApplyTemplate();
        old.Child.Label = "Stale";
        Assert.AreSame(next, cell.Item);
        Assert.AreEqual("Blue", ((DrawingTextBlock)cell.TemplateRoot!).Text);
        next.Child.Label = "Navy";
        Assert.AreEqual("Navy", ((DrawingTextBlock)cell.TemplateRoot!).Text);
    }

    [TestMethod]
    public void ProjectionObservesReplacementWithoutChangingItemIdentity()
    {
        var child = new Row { Label = "Old" };
        var item = new Row { Child = child };
        using var host = new DrawingItemsControl { DisplayMemberBinding = Path(), ItemsSource = new[] { item, item } };
        var labels = host.ItemContainers.Select(c =>
        {
            c.ApplyTemplate();
            Assert.AreSame(item, c.Item);
            return (DrawingTextBlock)c.TemplateRoot!;
        }).ToArray();
        Assert.AreEqual("Old", labels[0].Text);
        item.Child = new Row { Label = "New" };
        child.Label = "Stale";
        Assert.AreEqual("New", labels[1].Text);
        item.Child.Label = "Updated";
        Assert.AreEqual("Updated", labels[0].Text);
        Assert.Throws<InvalidOperationException>(() => host.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock()));
        using var list = new DrawingListBox { ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock()) };
        Assert.Throws<InvalidOperationException>(() => list.DisplayMemberBinding = Path());
    }

    [TestMethod]
    public void SelectionAndEditorUseItemTextAndKeepTheOriginalSelection()
    {
        var item = new Row { Child = new Row { Label = "Item" } };
        using var box = new DrawingComboBox { IsEditable = true, DisplayMemberBinding = Path(), ItemsSource = new[] { item } };
        box.SelectedIndex = 0;
        Assert.AreSame(item, box.SelectedItem);
        Assert.AreEqual("Item", box.Text);
        Assert.AreEqual("Item", box.SelectionBoxItem);
        item.Child = new Row { Label = "Changed" };
        Assert.AreEqual("Changed", box.SelectionBoxItem);
        Assert.AreEqual("Changed", box.Text);
        Assert.AreSame(item, box.SelectedItem);
    }

    [TestMethod]
    public void AlternationTracksTheDataIndexAcrossRealizationAndMoves()
    {
        var items = new ObservableCollection<int>(Enumerable.Range(0, 40));
        using var host = new DrawingItemsControl { AlternationCount = 3, ContainerRecycleLimit = 10 };
        host.SetRealizationWindow(10, 4);
        host.ItemsSource = items;
        int[] Values() => host.ItemContainers.Select(DrawingItemsControl.GetAlternationIndex).ToArray();
        CollectionAssert.AreEqual(new[] { 1, 2, 0, 1 }, Values());
        Assert.IsTrue(DrawingStyleSelector.NthChild(0, 11).Matches(host.ItemContainers[0]));
        Assert.IsTrue(DrawingStyleSelector.NthLastChild(0, 30).Matches(host.ItemContainers[0]));
        host.SetRealizationWindow(21, 3);
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, Values());
        host.SetRealizationIndexes(new[] { 2, 12, 19 });
        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, Values());
        host.AlternationCount = 0;
        CollectionAssert.AreEqual(new[] { 0, 0, 0 }, Values());
        using var view = new DrawingItemsControl { ItemsSource = items, AlternationCount = 3 };
        var first = view.ItemContainers[0];
        items.Move(0, 4);
        Assert.AreSame(first, view.ItemContainers[4]);
        Assert.AreEqual(1, DrawingItemsControl.GetAlternationIndex(first));
        items.Insert(0, 99);
        Assert.AreEqual(2, DrawingItemsControl.GetAlternationIndex(first));
        items.RemoveAt(0);
        Assert.AreEqual(1, DrawingItemsControl.GetAlternationIndex(first));
        view.AlternationCount = 1;
        Assert.AreEqual(0, DrawingItemsControl.GetAlternationIndex(first));
        items.Clear();
        Assert.AreEqual(0, view.ItemContainers.Count);
    }

    [TestMethod]
    public void AlternationStartsAgainInEachSetOfSiblings()
    {
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        var root = new Row();
        var tree = new DrawingTreeView
        {
            Height = 300, ItemExtent = 32, AlternationCount = 3,
            ChildrenSelector = item => ReferenceEquals(root, item) ? new[] { new Row(), new Row() } : null,
            ItemsSource = new[] { root, new Row() }
        };
        tree.SetIsExpanded(root, true);
        scene.Content = tree;
        scene.OnLoaded();
        scene.Measure(600, 500);
        scene.Arrange(new Rect(0, 0, 600, 500));
        scene.UpdateLayout();
        static IEnumerable<IDrawingElement> Visuals(IDrawingElement element)
        {
            yield return element;
            if (element is IDrawingContainer container)
                foreach (var child in container.Children)
                    if (!child.IsDisposed && ReferenceEquals(child.VisualParent, element))
                        foreach (var descendant in Visuals(child)) yield return descendant;
        }
        var rows = Visuals(tree).OfType<DrawingTreeViewRow>().OrderBy(r => r.Row!.Index).ToArray();
        CollectionAssert.AreEqual(new[] { 0, 0, 1, 1 }, rows.Select(DrawingItemsControl.GetAlternationIndex).ToArray());
    }
}
