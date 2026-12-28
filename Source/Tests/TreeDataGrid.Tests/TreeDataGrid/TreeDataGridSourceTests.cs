using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridSourceTests
{
    public sealed class Node(string name) : INotifyPropertyChanged
    {
        public string Name { get; set; } = name;
        public ObservableCollection<Node> Children { get; } = new();

        private bool _expanded;
        public bool Expanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value)
                    return;
                _expanded = value;
                PropertyChanged?.Invoke(this, new(nameof(Expanded)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public int SubscriberCount => PropertyChanged?.GetInvocationList().Length ?? 0;

        public void Rename(string name)
        {
            Name = name;
            PropertyChanged?.Invoke(this, new(nameof(Name)));
        }
    }

    private static DrawingHierarchicalTreeDataGridSource<Node> Tree(IEnumerable<Node> roots, bool bindExpansion = false)
    {
        var source = new DrawingHierarchicalTreeDataGridSource<Node>(roots);
        source.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Inner = new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<Node, string>(n => n.Name, (n, v) => n.Name = v, propertyName: nameof(Node.Name)) }, ChildrenBinding = new DrawingTreeDataGridBinding<Node, ObservableCollection<Node>>(n => n.Children, propertyName: nameof(Node.Children)), IsExpandedBinding = bindExpansion ? new DrawingTreeDataGridBinding<Node, bool>(n => n.Expanded, (n, v) => n.Expanded = v, propertyName: nameof(Node.Expanded)) : null });
        return source;
    }

    [TestMethod]
    public void ExpansionBindingChangesOffscreenLogicalRowsAndWritesBack()
    {
        var roots = new ObservableCollection<Node>(Enumerable.Range(0, 200).Select(i => new Node(i.ToString())));
        roots[150].Children.Add(new("child"));
        using var source = Tree(roots, true);
        Assert.AreEqual(200, source.Rows.Count);
        roots[150].Expanded = true;
        Assert.AreEqual(201, source.Rows.Count);
        Assert.AreEqual("child", ((Node)source.Rows[151].Model!).Name);
        source.Collapse(150);
        Assert.IsFalse(roots[150].Expanded);
        Assert.AreEqual(200, source.Rows.Count);
    }

    [TestMethod]
    public void RepeatedModelsKeepDistinctOccurrencesAcrossRootAndChildChanges()
    {
        var repeated = new Node("same");
        repeated.Children.Add(new("child"));
        var roots = new ObservableCollection<Node>
        {
            repeated,
            repeated
        };
        using var source = Tree(roots);
        source.Expand(0);
        source.Expand(1);
        source.RowSelection!.SelectedIndex = new(1, 0);
        roots.Insert(0, new("new"));
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(2, 0), source.RowSelection.SelectedIndex);
        repeated.Children.Insert(0, new("before"));
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(2, 1), source.RowSelection.SelectedIndex);
        Assert.AreEqual("child", source.RowSelection.SelectedItem!.Name);
        Assert.AreEqual(7, source.Rows.Count);
    }

    [TestMethod]
    public void SiblingSortPreservesSourcePathsAndParentAdjacency()
    {
        var a = new Node("b");
        a.Children.Add(new("z"));
        a.Children.Add(new("a"));
        var b = new Node("a");
        using var source = Tree(new[] { a, b });
        source.Expand(0);
        Assert.IsTrue(source.SortBy(source.Columns[0], ListSortDirection.Ascending));
        CollectionAssert.AreEqual(new[] { "a", "b", "a", "z" }, source.Rows.Select(row => ((Node)row.Model!).Name).ToArray());
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(0, 1), source.RowIndexToModelIndex(2));
        source.Filter(n => n.Name != "b");
        Assert.AreEqual(1, source.Rows.Count);
    }

    [TestMethod]
    public void SortedHierarchyKeepsStableTiesAndRewiresBindingsAfterReplacingItems()
    {
        var first = new Node("a");
        var second = new Node("a");
        second.Children.Add(new Node("leaf"));
        using var source = Tree(new[] { first, second }, true);
        var expander = (DrawingTreeDataGridHierarchicalExpanderColumn)source.Columns[0];
        var options = new DrawingBindingValueOptions(false, null, false, null);
        expander.ChildrenBinding = expander.ChildrenBinding!.WithOptions(options);
        expander.IsExpandedBinding = expander.IsExpandedBinding!.WithOptions(
            new DrawingBindingValueOptions(false, null, false, null, mode: MicroSugar.Mxui.Data.BindingMode.TwoWay));
        var inner = (DrawingTreeDataGridTextColumn)expander.Inner!;
        inner.Binding = inner.Binding!.WithOptions(options);
        Assert.IsTrue(source.SortBy(expander, ListSortDirection.Ascending));
        Assert.AreSame(first, source.Rows[0].Model);
        Assert.AreSame(second, source.Rows[1].Model);
        Assert.AreEqual(1, first.SubscriberCount);

        first.Rename("b");
        second.Expanded = true;
        Assert.AreSame(second, source.Rows[0].Model);
        Assert.AreSame(second.Children[0], source.Rows[1].Model);
        Assert.AreSame(first, source.Rows[2].Model);

        var replacement = new Node("new");
        source.Items = new[] { replacement };
        Assert.AreEqual(0, first.SubscriberCount);
        Assert.AreEqual(0, second.SubscriberCount);
        var version = source.Version;
        first.Rename("retired");
        second.Expanded = false;
        Assert.AreEqual(version, source.Version);
        Assert.AreSame(replacement, source.Rows[0].Model);
    }

    [TestMethod]
    public void ReplacingExpanderIsRejectedWithoutDamagingSource()
    {
        using var source = Tree(new[] { new Node("root") });
        var expander = source.Columns[0];
        Assert.ThrowsExactly<InvalidOperationException>(() => source.Columns[0] = new DrawingTreeDataGridTextColumn());
        Assert.AreSame(expander, source.Columns[0]);
        Assert.AreEqual(1, source.Rows.Count);
    }

    [TestMethod]
    public void CycleRejectsProjectionAndCanRecoverAfterModelCorrection()
    {
        var root = new Node("root");
        using var source = Tree(new[] { root });
        source.Expand(0);
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Children.Add(root));
        Assert.AreEqual(1, source.Rows.Count);
        root.Children.Clear();
        Assert.AreEqual(1, source.Rows.Count);
    }

    [TestMethod]
    public void ExpansionCallbackCanReplaceSourceWithoutWritingOldOrNewModel()
    {
        var root = new Node("old");
        root.Children.Add(new("child"));
        var replacement = new Node("new");
        using var source = Tree(new[] { root }, true);
        source.RowExpanding += (_, _) => source.Items = new[]
        {
            replacement
        };
        source.Expand(0);
        Assert.IsFalse(root.Expanded);
        Assert.IsFalse(replacement.Expanded);
        Assert.AreSame(replacement, source.Rows[0].Model);
    }

    [TestMethod]
    public void SelectionCanDisposeBorrowedSourceDuringNotification()
    {
        var source = new DrawingFlatTreeDataGridSource<Node>(new[] { new Node("a"), new Node("b") });
        source.RowSelection!.SelectionChanged += (_, _) => source.Dispose();
        source.RowSelection.Select(0);
        Assert.IsTrue(source.IsDisposed);
        Assert.AreEqual(0, source.Rows.Count);
    }

    [TestMethod]
    public void BatchAndCellRectanglePublishOnceAndDoNotLeakSnapshots()
    {
        using var source = new DrawingFlatTreeDataGridSource<Node>(new[] { new Node("a"), new Node("b"), new Node("c") });
        source.Columns.Add(new DrawingTreeDataGridTextColumn());
        source.Columns.Add(new DrawingTreeDataGridTextColumn());
        var selection = source.RowSelection!;
        selection.SingleSelect = false;
        var events = 0;
        selection.SelectionChanged += (_, _) => events++;
        using (selection.BatchUpdate())
        {
            selection.Select(0);
            selection.Select(2);
        }

        Assert.AreEqual(1, events);
        var old = selection.SelectedIndexes;
        selection.Clear();
        Assert.AreEqual(2, old.Count);
        var cells = new DrawingTreeDataGridCellSelectionModel<Node>(source)
        {
            SingleSelect = false
        };
        source.Selection = cells;
        cells.SetSelectedRange(new(0, 0), 2, 2);
        Assert.AreEqual(4, cells.Count);
        Assert.IsTrue(cells.IsSelected(1, 1));
    }
}
