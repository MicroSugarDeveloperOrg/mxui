using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DataGrid.Spans.Tests;

public sealed partial class SpanTests
{
    private sealed class DeclarationModel : INotifyPropertyChanged
    {
        private IEnumerable<DrawingDataGridMerge>? _merges;
        private IEnumerable<DrawingDataGridGroupDescription>? _groups;
        private IEnumerable<int>? _details;
        public IEnumerable<DrawingDataGridMerge>? Merges { get => _merges; set { _merges = value; Changed(nameof(Merges)); } }
        public IEnumerable<DrawingDataGridGroupDescription>? Groups { get => _groups; set { _groups = value; Changed(nameof(Groups)); } }
        public IEnumerable<int>? Details { get => _details; set { _details = value; Changed(nameof(Details)); } }
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    }
    private static void BindDeclarations(DrawingDataGrid grid, DeclarationModel model)
    {
        // Deliberately put merges first, as MXAML attribute order is not an initialization contract.
        grid.SetBinding(DrawingDataGrid.MergedCellsSourceProperty, TypedBinding.Create(model, value => value.Merges, nameof(DeclarationModel.Merges)));
        grid.SetBinding(DrawingDataGrid.ExpandedRowDetailsSourceProperty, TypedBinding.Create(model, value => value.Details,
            nameof(DeclarationModel.Details), static (value, rows) => value.Details = rows));
        grid.SetBinding(DrawingDataGrid.GroupDescriptionsSourceProperty, TypedBinding.Create(model, value => value.Groups, nameof(DeclarationModel.Groups)));
    }
    private static DrawingDataGridGroupDescription LocalGroup() => new(
        new DrawingDataGridValueAccessor<Item, string>(item => item.C), "Group");

    [TestMethod]
    public void BoundDeclarationsApplyGroupsDetailsAndMergesInOrder()
    {
        var (grid, part, items) = Create(6); using var owner = grid;
        for (var row = 0; row < items.Length; row++) items[row].C = row < 3 ? "first" : "second";
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock());
        var merge = new DrawingDataGridMerge(0, 0, 5, 1);
        var model = new DeclarationModel { Merges = new[] { merge }, Groups = new[] { LocalGroup() }, Details = new[] { 0 } };
        BindDeclarations(grid, model); Layout(grid);
        Assert.AreEqual(2, grid.Groups.Count);
        Assert.IsTrue(grid.IsRowDetailsExpanded(0));
        Assert.AreSame(merge, grid.MergedCells.Single());
        Assert.AreEqual(3, grid.GetMergeFragments(merge).Count);
        Assert.AreEqual(3, part.RealizedMergedCells.Count);
        Assert.AreEqual(1, part.RealizedMergedCells.Count(cell => cell.IsSemanticVisible));
    }

    [TestMethod]
    public void DeclarationsWaitForSourceAndColumnsWithoutRequiringApplicationInitialization()
    {
        using var grid = new DrawingDataGrid { Theme = null };
        var merge = new DrawingDataGridMerge(0, 0, 2, 1);
        grid.MergedCellsSource = new[] { merge };
        grid.ExpandedRowDetailsSource = new[] { 1 };
        Layout(grid); Assert.AreEqual(0, grid.MergedCells.Count);
        grid.ItemsSource = new[] { new Item(), new Item() };
        Layout(grid); Assert.AreEqual(0, grid.MergedCells.Count);
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "A", Width = GridLength.Pixels(120) });
        Layout(grid);
        Assert.AreSame(merge, grid.MergedCells.Single()); Assert.IsTrue(grid.IsRowDetailsExpanded(1));
    }

    [TestMethod]
    public void ObservableMergeReplacementValidatesAtomicallyAndDetachesOldSource()
    {
        var (grid, _, _) = Create(6); using var owner = grid;
        var first = new DrawingDataGridMerge(0, 0, 2, 1);
        var old = new ObservableCollection<DrawingDataGridMerge> { first };
        var model = new DeclarationModel { Merges = old };
        BindDeclarations(grid, model); Layout(grid);
        old.Add(new DrawingDataGridMerge(3, 0, 2, 1)); Layout(grid);
        Assert.AreEqual(2, grid.MergedCells.Count);
        old.Add(new DrawingDataGridMerge(0, 0, 1, 2));
        Assert.ThrowsExactly<ArgumentException>(() => Layout(grid));
        Assert.AreEqual(2, grid.MergedCells.Count, "A rejected declaration must preserve the committed snapshot.");
        old.RemoveAt(2); Layout(grid);
        var current = new ObservableCollection<DrawingDataGridMerge> { first };
        model.Merges = current; Layout(grid);
        grid.SortBy(grid.Columns[0]); Layout(grid); Assert.AreEqual(0, grid.MergedCells.Count);
        old.Clear(); Layout(grid); Assert.AreEqual(0, grid.MergedCells.Count, "A retired source must not reactivate positional merges.");
        current.Add(new DrawingDataGridMerge(3, 0, 2, 1)); Layout(grid);
        Assert.AreEqual(2, grid.MergedCells.Count);
    }

    [TestMethod]
    public void ObservableGroupingAndDetailRowsUpdateWithoutVisualTreeCalls()
    {
        var (grid, _, items) = Create(6); using var owner = grid;
        for (var row = 0; row < items.Length; row++) items[row].C = row < 3 ? "first" : "second";
        var groups = new ObservableCollection<DrawingDataGridGroupDescription>();
        var details = new ObservableCollection<int>();
        var model = new DeclarationModel { Groups = groups, Details = details };
        BindDeclarations(grid, model); Layout(grid);
        groups.Add(LocalGroup()); details.Add(2); Layout(grid);
        Assert.AreEqual(2, grid.Groups.Count); Assert.IsTrue(grid.IsRowDetailsExpanded(2));
        details.Clear(); Layout(grid); Assert.IsFalse(grid.IsRowDetailsExpanded(2));
        groups.Clear(); Layout(grid); Assert.AreEqual(0, grid.Groups.Count);
    }

    [TestMethod]
    public void UserDetailChangesWriteBackSnapshotAndPreserveTheInputCollection()
    {
        var (grid, _, _) = Create(6); using var owner = grid;
        var original = new ObservableCollection<int> { 1 };
        var model = new DeclarationModel { Details = original };
        BindDeclarations(grid, model); Layout(grid);
        grid.SetRowDetailsExpanded(3, true);
        CollectionAssert.AreEqual(new[] { 1, 3 }, model.Details!.ToArray());
        CollectionAssert.AreEqual(new[] { 1 }, original.ToArray());
        grid.SetRowDetailsExpanded(1, false); Layout(grid);
        CollectionAssert.AreEqual(new[] { 3 }, model.Details!.ToArray());
        original.Add(0); Layout(grid);
        Assert.IsFalse(grid.IsRowDetailsExpanded(0), "The previous input collection is detached after a state snapshot is published.");
    }

    [TestMethod]
    public void PagedGroupingMustUseProviderMetadataRatherThanLocalDeclarations()
    {
        var (grid, _, _) = Create(6); using var owner = grid;
        var source = new ManualPages(6); grid.ItemsSource = source;
        grid.GroupDescriptionsSource = new[] { LocalGroup() };
        Assert.ThrowsExactly<InvalidOperationException>(() => Layout(grid));
        grid.GroupDescriptionsSource = Array.Empty<DrawingDataGridGroupDescription>();
        grid.PageGrouping = new(source, new[] { new DrawingDataGridPageGroup("all", 0, 6) });
        grid.MergedCellsSource = new[] { new DrawingDataGridMerge(0, 0, 3, 1) };
        Layout(grid);
        Assert.AreEqual(1, grid.Groups.Count); Assert.AreEqual(1, grid.MergedCells.Count);
    }

    private sealed class ObservedDeclarations<T>(params T[] values) : IEnumerable<T>, System.Collections.Specialized.INotifyCollectionChanged
    {
        private System.Collections.Specialized.NotifyCollectionChangedEventHandler? _handlers;
        public int SubscriberCount => _handlers?.GetInvocationList().Length ?? 0;
        public event System.Collections.Specialized.NotifyCollectionChangedEventHandler? CollectionChanged
        { add => _handlers += value; remove => _handlers -= value; }
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)values).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        public void NotifyReset() => _handlers?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
    }

    [TestMethod]
    public void SourceReplacementAndDisposalReleaseAllDeclarationSubscriptions()
    {
        var (grid, _, _) = Create(6);
        var merges = new ObservedDeclarations<DrawingDataGridMerge>(new DrawingDataGridMerge(0, 0, 2, 1));
        var groups = new ObservedDeclarations<DrawingDataGridGroupDescription>();
        var details = new ObservedDeclarations<int>(1);
        grid.MergedCellsSource = merges; grid.GroupDescriptionsSource = groups; grid.ExpandedRowDetailsSource = details;
        Layout(grid);
        Assert.AreEqual(1, merges.SubscriberCount); Assert.AreEqual(1, groups.SubscriberCount); Assert.AreEqual(1, details.SubscriberCount);
        grid.MergedCellsSource = Array.Empty<DrawingDataGridMerge>();
        Assert.AreEqual(0, merges.SubscriberCount);
        grid.Dispose();
        Assert.AreEqual(0, groups.SubscriberCount); Assert.AreEqual(0, details.SubscriberCount);
        merges.NotifyReset(); groups.NotifyReset(); details.NotifyReset();
    }

    [TestMethod]
    public void InvalidDetailRowsDoNotPartiallyChangeExpandedState()
    {
        var (grid, _, _) = Create(6); using var owner = grid;
        grid.ExpandedRowDetailsSource = new[] { 1 }; Layout(grid);
        grid.ExpandedRowDetailsSource = new[] { 2, 6 };
        Assert.ThrowsExactly<ArgumentException>(() => Layout(grid));
        Assert.IsTrue(grid.IsRowDetailsExpanded(1)); Assert.IsFalse(grid.IsRowDetailsExpanded(2));
        grid.ExpandedRowDetailsSource = new[] { 3 }; Layout(grid);
        Assert.IsTrue(grid.IsRowDetailsExpanded(3)); Assert.IsFalse(grid.IsRowDetailsExpanded(1));
    }
}
