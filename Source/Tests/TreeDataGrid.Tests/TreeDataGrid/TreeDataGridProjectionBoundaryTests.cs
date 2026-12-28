using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridProjectionBoundaryTests
{
    private sealed class Node : INotifyPropertyChanged
    {
        private string _name = "root";
        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }

        private IEnumerable<Node> _children = Array.Empty<Node>();
        public IEnumerable<Node> Children
        {
            get
            {
                Reads++;
                return _children;
            }

            set
            {
                _children = value;
                PropertyChanged?.Invoke(this, new(nameof(Children)));
            }
        }

        public bool Hint { get; set; }

        public int Reads;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static DrawingHierarchicalTreeDataGridSource<Node> Tree(Node root, bool hint = false)
    {
        var result = new DrawingHierarchicalTreeDataGridSource<Node>(root);
        result.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Inner = new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<Node, string>(node => node.Name) }, ChildrenBinding = new DrawingTreeDataGridBinding<Node, IEnumerable<Node>>(node => node.Children, propertyName: nameof(Node.Children)), HasChildrenBinding = hint ? new DrawingTreeDataGridBinding<Node, bool>(node => node.Hint) : null });
        return result;
    }

    [TestMethod]
    public void LazyHintDoesNotReadChildrenUntilTheNodeIsExpanded()
    {
        var root = new Node
        {
            Children = new[]
            {
                new Node()
            },
            Hint = true
        };
        using var source = Tree(root, true);
        Assert.AreEqual(1, source.Rows.Count);
        Assert.AreEqual(0, root.Reads);
        source.Expand(0);
        Assert.AreEqual(2, source.Rows.Count);
    }

    [TestMethod]
    public void ReplacingChildrenInvalidatesOldDescendantStateAndSelection()
    {
        var old = new Node
        {
            Children = new[]
            {
                new Node()
            }
        };
        var root = new Node
        {
            Children = new[]
            {
                old
            }
        };
        using var source = Tree(root);
        source.Expand(0);
        source.Expand(new(0, 0));
        source.RowSelection!.SelectedIndex = new(0, 0, 0);
        root.Children = new[]
        {
            new Node()
        };
        Assert.AreEqual(0, source.RowSelection.Count);
        Assert.IsFalse(source.IsExpanded(new(0, 0)));
        Assert.AreEqual(2, source.Rows.Count);
    }

    private sealed class SingleUse(IEnumerable<Node> values) : IEnumerable<Node>
    {
        private int _calls;
        public IEnumerator<Node> GetEnumerator()
        {
            Assert.AreEqual(1, ++_calls, "A non-indexed child sequence must be snapshotted once.");
            return values.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [TestMethod]
    public void NonIndexedChildrenAreSnapshottedOnceForProjectionAndPathLookup()
    {
        var child = new Node();
        var root = new Node
        {
            Children = new SingleUse(new[] { child })
        };
        using var source = Tree(root);
        Assert.AreEqual(1, source.Rows.Count);
        source.Expand(0);
        Assert.AreEqual(2, source.Rows.Count);
        Assert.IsTrue(source.TryGetModelAt(new(0, 0), out var found));
        Assert.AreSame(child, found);
        source.Collapse(0);
        source.Expand(0);
        Assert.AreEqual(2, source.Rows.Count);
    }

    [TestMethod]
    public void OffscreenSortKeyChangesReorderTheSourceWithoutVisualObservation()
    {
        var a = new Node
        {
            Name = "a"
        };
        var b = new Node
        {
            Name = "b"
        };
        using var source = new DrawingFlatTreeDataGridSource<Node>(new[] { a, b });
        source.Columns.Add(new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<Node, string>(node => node.Name, propertyName: nameof(Node.Name)) });
        source.SortBy(source.Columns[0], ListSortDirection.Ascending);
        b.Name = "0";
        Assert.AreSame(b, source.Rows[0].Model);
    }

    [TestMethod]
    public async Task AsyncExpansionRejectsStaleResultsAfterRootReplacement()
    {
        TestAppContext.EnsureInitialized();
        var root = new Node
        {
            Hint = true
        };
        using var source = Tree(root, true);
        _ = source.Rows.Count;
        var pending = new TaskCompletionSource<IEnumerable?>();
        source.LoadChildrenAsync = (_, _) => pending.Task;
        var loading = source.ExpandAsync(0);
        source.Items = new[]
        {
            new Node()
        };
        pending.SetResult(new[] { new Node() });
        Assert.IsFalse(await loading);
        Assert.AreEqual(1, source.Rows.Count);
        Assert.IsFalse(source.IsLoading);
    }

    [TestMethod]
    public async Task CollapsingALoadingNodeCancelsAndRejectsItsLateResult()
    {
        TestAppContext.EnsureInitialized();
        using var source = Tree(new Node { Hint = true }, true);
        _ = source.Rows.Count;
        var pending = new TaskCompletionSource<IEnumerable?>();
        source.LoadChildrenAsync = (_, _) => pending.Task;
        var loading = source.ExpandAsync(0);
        Assert.IsTrue(source.IsLoading);
        source.Collapse(0);
        Assert.IsFalse(source.IsLoading);
        pending.SetResult(new[] { new Node() });
        Assert.IsFalse(await loading);
        Assert.IsFalse(source.IsExpanded(0));
        Assert.AreEqual(1, source.Rows.Count);
    }
}
