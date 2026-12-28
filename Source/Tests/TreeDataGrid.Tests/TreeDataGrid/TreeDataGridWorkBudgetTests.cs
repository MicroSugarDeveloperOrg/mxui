using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridWorkBudgetTests
{
    private sealed class Item(int value)
    {
        public int Value { get; } = value;
    }

    [TestMethod]
    public void ColumnConstructionDoesNotRepeatedlyProjectUnconsumedHierarchy()
    {
        var childrenReads = 0;
        var items = Enumerable.Range(0, 10000).Select(value => new Item(value)).ToArray();
        using var source = new DrawingHierarchicalTreeDataGridSource<Item>(items);
        source.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Inner = new DrawingTreeDataGridTextColumn(), ChildrenBinding = new DrawingTreeDataGridBinding<Item, IEnumerable<Item>>(_ =>
        {
            childrenReads++;
            return Array.Empty<Item>();
        }) });
        for (var i = 0; i < 8; i++)
            source.Columns.Add(new DrawingTreeDataGridTextColumn());
        Assert.AreEqual(0, childrenReads, "Constructing columns must not require application batching.");
        Assert.AreEqual(10000, source.Rows.Count);
        Assert.AreEqual(10000, childrenReads);
    }

    [TestMethod]
    public void DefaultSortReadsEachBusinessKeyOncePerSiblingScope()
    {
        var reads = 0;
        using var source = new DrawingFlatTreeDataGridSource<Item>(Enumerable.Range(0, 10000).Reverse().Select(value => new Item(value)).ToArray());
        var column = new DrawingTreeDataGridTextColumn
        {
            Binding = new DrawingTreeDataGridBinding<Item, int>(item =>
            {
                reads++;
                return item.Value;
            })
        };
        source.Columns.Add(column);
        Assert.IsTrue(source.SortBy(column, System.ComponentModel.ListSortDirection.Ascending));
        Assert.AreEqual(10000, reads);
        Assert.AreEqual(0, ((Item)source.Rows[0].Model!).Value);
    }

    [TestMethod]
    public void RetainedSourceDoesNotKeepAnUnreferencedControlAlive()
    {
        using var source = new DrawingFlatTreeDataGridSource<string>(new[] { "a", "b" });
        var weak = Create(source);
        for (var i = 0; i < 3 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.IsFalse(weak.IsAlive, "A normal application must not need to dispose an unreferenced control.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Create(DrawingFlatTreeDataGridSource<string> source)
    {
        var grid = new DrawingTreeDataGrid
        {
            Source = source
        };
        return new(grid);
    }

    [TestMethod]
    public void SelectionReentrancyHasABoundedFailureInsteadOfAStackOverflow()
    {
        using var source = new DrawingFlatTreeDataGridSource<string>(new[] { "a", "b" });
        var selection = source.RowSelection!;
        selection.SelectionChanged += (_, _) => selection.SelectedIndex = selection.SelectedIndex == new DrawingTreeDataGridIndexPath(0) ? 1 : 0;
        Assert.ThrowsExactly<InvalidOperationException>(() => selection.SelectedIndex = 0);
    }

    [TestMethod]
    public void DynamicRowBindingResourcesDoNotRetainTheirAbandonedHost()
    {
        using var source = new DrawingHierarchicalTreeDataGridSource<string>(new[] { "a" });
        var weak = CreateResourceBinding(source);
        for (var i = 0; i < 3 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.IsFalse(weak.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateResourceBinding(DrawingHierarchicalTreeDataGridSource<string> source)
    {
        var grid = new DrawingTreeDataGrid();
        grid.Resources["self"] = grid;
        grid.Resources["fallback"] = false;
        source.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Inner = new DrawingTreeDataGridTextColumn(), HasChildrenBinding = new DrawingTreeDataGridBinding<string, object?>(_ => DrawingTreeDataGridBinding.UnsetValue).WithOptions(new(true, new DrawingBindingDynamicResource("fallback"), false, null), grid) });
        grid.Source = source;
        _ = source.Rows.Count;
        return new(grid);
    }
}
