using System.Collections;
using System.Collections.Specialized;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DataGrid.Spans.Tests;

public sealed partial class SpanTests
{
    private static void Layout(DrawingDataGrid grid, double height = 420)
    { grid.Measure(400, height); grid.Arrange(new Rect(0, 0, 400, height)); }
    private static void Group(DrawingDataGrid grid, Item[] items)
    {
        for (var row = 0; row < items.Length; row++) items[row].C = row < 3 ? "first" : "second";
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(new DrawingDataGridValueAccessor<Item, string>(item => item.C), "Group") });
    }
    [TestMethod]
    public void GroupHeadersSplitVisualBandsButKeepOneLogicalAnchorAndSemanticCell()
    {
        var (grid, part, items) = Create(6); using var _ = grid;
        Group(grid, items); Layout(grid);
        var merge = new DrawingDataGridMerge(0, 0, 5, 2); grid.SetMergedCells(new[] { merge });
        var fragments = grid.GetMergeFragments(merge);
        Assert.AreEqual(2, fragments.Count);
        Assert.AreEqual(36d, fragments[0].Top); Assert.AreEqual(108d, fragments[0].Height);
        Assert.AreEqual(180d, fragments[1].Top); Assert.AreEqual(72d, fragments[1].Height);
        Assert.AreEqual(2, part.RealizedMergedCells.Count);
        Assert.AreEqual(1, part.RealizedMergedCells.Count(cell => cell.IsSemanticVisible));
        Assert.IsTrue(part.RealizedMergedCells.All(cell => cell.DisplayText == items[0].A && cell.RowIndex == 0));
        Assert.IsNull(part.HitCell(new Point(20, grid.TotalColumnHeaderHeight + 150)));
        Assert.AreSame(merge, grid.GetMerge(4, 1));
        Assert.AreNotSame(part.FindCell(0, 0), part.FindCell(4, 1));
        grid.SelectCells(4, 1, 4, 1);
        Assert.AreEqual(new DrawingDataGridCellRange(0, 0, 4, 1), grid.SelectedCellRange);
    }

    [TestMethod]
    public void CollapseAndReexpandPreserveMergeDeclarationsAndRetireOnlyHiddenVisuals()
    {
        var (grid, part, items) = Create(6); using var _ = grid;
        Group(grid, items); Layout(grid);
        var merge = new DrawingDataGridMerge(0, 0, 5, 1); grid.SetMergedCells(new[] { merge });
        var old = part.FindCell(0, 0)!;
        grid.SetGroupExpanded(grid.Groups[0], false); Layout(grid);
        Assert.AreSame(merge, grid.MergedCells.Single()); Assert.IsTrue(old.IsDisposed);
        var fragments = grid.GetMergeFragments(merge); Assert.AreEqual(1, fragments.Count); Assert.AreEqual(3, fragments[0].FirstRow);
        Assert.AreEqual("anchor", part.FindCell(4, 0)!.DisplayText);
        grid.SetGroupExpanded(grid.Groups[1], false); Layout(grid);
        Assert.AreEqual(0, grid.GetMergeFragments(merge).Count); Assert.AreEqual(0, part.RealizedMergedCells.Count);
        grid.SetGroupExpanded(grid.Groups[0], true); Layout(grid);
        Assert.AreEqual(1, part.RealizedMergedCells.Count); Assert.AreEqual(1, grid.MergedCells.Count);
    }

    [TestMethod]
    public void ExpandedDetailsRemainInteractiveGapsAndClosingThemRejoinsBands()
    {
        var (grid, part, _) = Create(6); using var owner = grid;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingButton { Content = "detail" });
        var merge = new DrawingDataGridMerge(0, 0, 3, 2); grid.SetMergedCells(new[] { merge });
        grid.SetRowDetailsExpanded(0, true); Layout(grid);
        var fragments = grid.GetMergeFragments(merge); Assert.AreEqual(2, fragments.Count);
        Assert.AreEqual(36d, fragments[0].Height); Assert.AreEqual(108d, fragments[1].Top);
        Assert.IsNull(part.HitCell(new Point(20, grid.TotalColumnHeaderHeight + 60)));
        Assert.AreSame(merge, grid.GetMerge(2, 1));
        Assert.AreEqual(2, part.RealizedMergedCells.Count);
        grid.SetRowDetailsExpanded(0, false); Layout(grid);
        Assert.AreEqual(1, grid.GetMergeFragments(merge).Count); Assert.AreEqual(108d, part.FindCell(0, 0)!.LayoutRect.Height);
    }

    private sealed class ContextPresenter : DrawingDataGridPresenter, IDrawingDataGridPresenter
    {
        internal IDrawingDataGridPresentationContext? Context;
        public new IDisposable Attach(IDrawingDataGridPresentationContext context) { Context = context; return base.Attach(context); }
    }
    [TestMethod]
    public void MergeLayoutContextExposesAdvancedGeometryWithoutConcretePresenterKnowledge()
    {
        var (grid, _, items) = Create(6); using var owner = grid;
        var part = new ContextPresenter();
        grid.Template = new DrawingControlTemplate(_ => part, context => context.RegisterName("PART_DataGridPresenter", part));
        Group(grid, items); grid.RowHeightSelector = item => ReferenceEquals(item, items[1]) ? 50 : 36;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "details" });
        grid.SetRowDetailsExpanded(1, true);
        var merge = new DrawingDataGridMerge(0, 0, 5, 2); grid.SetMergedCells(new[] { merge }); Layout(grid);
        Assert.IsInstanceOfType<IDrawingDataGridMergeLayoutContext>(part.Context);
        var context = (IDrawingDataGridMergeLayoutContext)part.Context!;
        var fragments = context.GetMergeFragments(merge);
        Assert.AreEqual(3, fragments.Count); Assert.AreEqual(86d, fragments[0].Height);
        Assert.AreEqual(36d, fragments[1].Height); Assert.IsTrue(context.IsRowLoaded(0));
        foreach (var cell in part.RealizedMergedCells) Assert.IsTrue(((IDrawingDataGridFragmentPresenter)part).ContainsPresentedCell(cell));
    }

    [TestMethod]
    public void CompositeMergePasteWritesTheOriginalAnchorOnly()
    {
        var (grid, _, items) = Create(6); using var owner = grid;
        Group(grid, items); grid.IsReadOnly = false;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "details" });
        grid.SetRowDetailsExpanded(1, true); grid.SetMergedCells(new[] { new DrawingDataGridMerge(0, 0, 5, 2) }); Layout(grid);
        Assert.IsFalse(grid.PasteText("a\tbad", 0, 0).Success);
        Assert.AreEqual("anchor", items[0].A);
        Assert.IsTrue(grid.PasteText("changed\t\n\t\n\t\n\t\n\t", 0, 0).Success);
        Assert.AreEqual("changed", items[0].A); Assert.AreEqual("covered", items[1].B);
    }

    private sealed class ManualPages(int count) : IAsyncIndexedRanges, INotifyCollectionChanged
    {
        private readonly Dictionary<int, Item> _loaded = new();
        public long QueryVersion { get; private set; }
        public int Count { get; private set; } = count;
        public IReadOnlyList<DataIndexRange> Demands { get; private set; } = Array.Empty<DataIndexRange>();
        public event EventHandler<DataPageLoadedEventArgs>? PageLoaded;
        public event NotifyCollectionChangedEventHandler? CollectionChanged;
        public void RequestRange(int startIndex, int count) => RequestRanges(new[] { new DataIndexRange(startIndex, count) });
        public void RequestRanges(IReadOnlyList<DataIndexRange> ranges) => Demands = ranges.ToArray();
        public bool IsLoaded(int index) => _loaded.ContainsKey(index);
        internal Item Load(int index, string text = "loaded")
        { var item = new Item { A = text }; _loaded[index] = item; PageLoaded?.Invoke(this, new(index, 1)); return item; }
        internal void Evict(int index) { _loaded.Remove(index); PageLoaded?.Invoke(this, new(index, 1)); }
        internal void Reset() { QueryVersion++; _loaded.Clear(); CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset)); }
        public object? this[int index] { get => _loaded.TryGetValue(index, out var item) ? item : null; set => throw new NotSupportedException(); }
        public bool IsReadOnly => true; public bool IsFixedSize => true; public bool IsSynchronized => false; public object SyncRoot => this;
        public IEnumerator GetEnumerator() => throw new AssertFailedException("Paged rows must never be enumerated.");
        public void CopyTo(Array array, int index) => throw new AssertFailedException("Paged rows must never be copied.");
        public int IndexOf(object? value) { foreach (var pair in _loaded) if (ReferenceEquals(pair.Value, value)) return pair.Key; return -1; }
        public bool Contains(object? value) => _loaded.Values.Any(item => ReferenceEquals(item, value));
        public int Add(object? value) => throw new NotSupportedException(); public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException(); public void Remove(object? value) => throw new NotSupportedException(); public void RemoveAt(int index) => throw new NotSupportedException();
    }
    [TestMethod]
    public void UnloadedMergedAnchorDoesNotInstantiateTemplatesOrPermitWrites()
    {
        var (grid, part, _) = Create(30); using var owner = grid; var source = new ManualPages(30);
        grid.ItemsSource = source; grid.IsReadOnly = false;
        var created = 0;
        grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ => { created++; return new DrawingTextBlock { Text = "loaded template" }; });
        grid.Columns[0].CellEditingTemplate = new DrawingDataTemplate(_ => new DrawingTextBox());
        grid.SetMergedCells(new[] { new DrawingDataGridMerge(0, 0, 20, 1) }); Layout(grid);
        Assert.AreEqual(0, created); Assert.IsTrue(part.RealizedMergedCells.All(cell => !cell.IsSemanticEnabled && cell.SemanticIsReadOnly));
        Assert.IsFalse(grid.PasteText("bad", 0, 0).Success);
        source.Load(15); grid.SelectCells(15, 0, 15, 0);
        Assert.IsFalse(grid.BeginEdit()); Assert.AreEqual(1, grid.MergedCells.Count);
        var item = source.Load(0);
        Assert.IsTrue(created > 0); Assert.IsTrue(part.RealizedMergedCells.All(cell => ReferenceEquals(item, cell.DataContext)));
        source.Evict(0); Assert.IsTrue(part.RealizedMergedCells.All(cell => cell.DataContext is null && !cell.IsSemanticEnabled));
        Assert.AreEqual(1, grid.MergedCells.Count);
        source.Load(0, "replacement"); Assert.AreEqual("replacement", ((Item)part.FindCell(0, 0)!.DataContext!).A);
    }

    [TestMethod]
    public void PagedGroupedDetailsAndOffscreenMergeAnchorUseDisjointDemands()
    {
        var (grid, part, _) = Create(30); using var owner = grid; var source = new ManualPages(30);
        grid.ItemsSource = source;
        grid.PageGrouping = new(source, new[] { new DrawingDataGridPageGroup("first", 0, 10), new DrawingDataGridPageGroup("second", 10, 20) });
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingButton { Content = "details" });
        grid.SetRowDetailsExpanded(12, true); grid.SetMergedCells(new[] { new DrawingDataGridMerge(0, 0, 25, 2) });
        source.Load(0); Layout(grid, 260); part.ScrollTo(0, 600);
        Assert.IsTrue(source.Demands.Any(demand => demand.StartIndex == 0 && demand.Count == 1));
        Assert.IsTrue(source.Demands.Any(demand => demand.StartIndex > 0));
        Assert.AreEqual(2, grid.Groups.Count); Assert.AreEqual(1, grid.MergedCells.Count);
        Assert.IsTrue(part.RealizedMergedCells.Count > 0);
        Assert.IsTrue(part.RealizedMergedCells.All(cell => cell.DisplayText == "loaded"));
        var grouping = grid.PageGrouping; source.Reset(); Layout(grid);
        Assert.AreEqual(0, grid.Groups.Count); Assert.AreEqual(0, grid.MergedCells.Count);
        Assert.AreSame(grouping, grid.PageGrouping); // The old binding remains, but its query lease is retired.
        source.Load(0, "new query"); Assert.AreEqual(0, grid.Groups.Count);
        grid.PageGrouping = new(source, new[] { new DrawingDataGridPageGroup("new", 0, 30) });
        Assert.AreEqual(1, grid.Groups.Count);
    }

    [TestMethod]
    public void PageGroupMetadataRejectsGapsOverlapsDuplicateKeysAndWrongChildRanges()
    {
        var source = new ManualPages(10);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDataGridPageGrouping(source, new[] { new DrawingDataGridPageGroup("a", 1, 9) }));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDataGridPageGrouping(source, new[] { new DrawingDataGridPageGroup("a", 0, 6), new DrawingDataGridPageGroup("b", 5, 5) }));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDataGridPageGrouping(source, new[] { new DrawingDataGridPageGroup("a", 0, 5), new DrawingDataGridPageGroup("a", 5, 5) }));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingDataGridPageGrouping(source, new[] { new DrawingDataGridPageGroup("a", 0, 10, children: new[] { new DrawingDataGridPageGroup("child", 0, 9) }) }));
    }
    private sealed class InlineDispatcher : MxuiDispatcherBase
    { public override bool IsInvokeRequired => false; protected override void Post(Action action) => action(); }
    private sealed class NumberPages : IAsyncIndexedDataSource<int>
    {
        internal readonly List<int> Reads = new();
        public Task<DataPage<int>> LoadPageAsync(DataPageRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Reads.Add(request.StartIndex);
            return Task.FromResult(new DataPage<int>(256, Enumerable.Range(request.StartIndex, Math.Min(request.Count, 256 - request.StartIndex))));
        }
    }
    [TestMethod]
    public async Task RealPagedCachePinsDisjointAnchorAndViewportWithoutLoadingTheirGap()
    {
        var provider = new NumberPages(); using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 256, 8, 2);
        source.RequestRanges(new[] { new DataIndexRange(80, 8), new DataIndexRange(0, 1) });
        Assert.IsTrue(await source.LoadPageAsync(0)); Assert.IsTrue(await source.LoadPageAsync(80));
        CollectionAssert.AreEquivalent(new[] { 0, 80 }, provider.Reads);
        Assert.AreEqual(2, source.CachedPageCount); Assert.IsNull(source[40]);
        Assert.ThrowsExactly<InvalidOperationException>(() => source.RequestRanges(new[] { new DataIndexRange(0, 1), new DataIndexRange(80, 8), new DataIndexRange(200, 1) }));
        Assert.ThrowsExactly<InvalidOperationException>(() => source.LoadPageAsync(200));
        Assert.IsTrue(source.IsLoaded(0) && source.IsLoaded(80));
        source.RequestRanges(new[] { new DataIndexRange(160, 8), new DataIndexRange(0, 1) });
        Assert.IsTrue(await source.LoadPageAsync(160));
        Assert.IsTrue(source.IsLoaded(0)); Assert.IsFalse(source.IsLoaded(80)); Assert.AreEqual(2, source.CachedPageCount);
        var version = source.QueryVersion; source.SetQuery(); Assert.IsTrue(source.QueryVersion > version);
        Assert.AreEqual(0, source.CachedPageCount);
    }

    [TestMethod]
    public void PagedPasteNeedsOnlyWritableAnchorAndKeepsCompositeDeclarations()
    {
        var (grid, _, _) = Create(6); using var owner = grid; var source = new ManualPages(6);
        grid.ItemsSource = source; grid.IsReadOnly = false;
        grid.PageGrouping = new(source, new[] { new DrawingDataGridPageGroup("a", 0, 3), new DrawingDataGridPageGroup("b", 3, 3) });
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "details" });
        grid.SetRowDetailsExpanded(0, true); var merge = new DrawingDataGridMerge(0, 0, 5, 2);
        grid.SetMergedCells(new[] { merge }); var item = source.Load(0); Layout(grid);
        Assert.IsTrue(grid.PasteText("edited\t\n\t\n\t\n\t\n\t", 0, 0).Success);
        Assert.AreEqual("edited", item.A); Assert.AreSame(merge, grid.MergedCells.Single());
        Assert.IsTrue(grid.IsRowDetailsExpanded(0)); Assert.AreEqual(2, grid.Groups.Count);
    }

    [TestMethod]
    public void CompositeEditorRetiresOnCollapseAndReplacingSourceRejectsLatePages()
    {
        var (grid, part, _) = Create(6); using var owner = grid; var source = new ManualPages(6);
        grid.ItemsSource = source; grid.IsReadOnly = false;
        grid.PageGrouping = new(source, new[] { new DrawingDataGridPageGroup("a", 0, 3), new DrawingDataGridPageGroup("b", 3, 3) });
        grid.SetMergedCells(new[] { new DrawingDataGridMerge(0, 0, 3, 1) }); source.Load(0);
        using var scene = new DrawingScene(); scene.Children.Add(grid);
        scene.Arrange(new Rect(0, 0, 400, 420)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        grid.SelectCells(0, 0, 0, 0); grid.Focus();
        Assert.IsTrue(grid.BeginEdit()); Assert.IsTrue(grid.IsEditing);
        grid.SetGroupExpanded(grid.Groups[0], false); Layout(grid);
        Assert.IsFalse(grid.IsEditing); Assert.AreEqual(1, grid.MergedCells.Count);
        var next = new ManualPages(6); grid.ItemsSource = next; Layout(grid);
        source.Load(0, "late");
        Assert.AreEqual(0, grid.MergedCells.Count); Assert.AreEqual(0, grid.Groups.Count);
        Assert.IsTrue(part.RealizedRows.SelectMany(row => row.RealizedCells).All(cell => cell.DataContext is null));
    }

    [TestMethod]
    public void CompositeScrollingKeepsNormalViewportWorkAndAllocationsBounded()
    {
        var (grid, part, items) = Create(10000); using var owner = grid;
        for (var row = 0; row < items.Length; row++) items[row].C = (row / 20).ToString(System.Globalization.CultureInfo.InvariantCulture);
        grid.GroupBy(new[] { new DrawingDataGridGroupDescription(new DrawingDataGridValueAccessor<Item, string>(item => item.C)) });
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "expanded details" });
        for (var row = 2; row < 10000; row += 80) grid.SetRowDetailsExpanded(row, true);
        grid.SetMergedCells(Enumerable.Range(0, 1666).Select(index => new DrawingDataGridMerge(index * 6, 0, 4, 2)));
        grid.Measure(1100, 700); grid.Arrange(new Rect(0, 0, 1100, 700));
        for (var step = 0; step < 8; step++) part.ScrollTo(0, step * 120);
        var samples = new List<double>(); var peak = 0;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var total = System.Diagnostics.Stopwatch.StartNew();
        for (var step = 0; step < 120; step++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            part.ScrollTo(0, step * 144);
            samples.Add(watch.Elapsed.TotalMilliseconds); peak = Math.Max(peak, part.RealizedCellCount);
        }
        total.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        samples.Sort(); var p95 = samples[(int)Math.Ceiling(samples.Count * .95) - 1];
        Console.WriteLine($"managed composite layout: viewport=1100x700 DIP; rows=10000; groups=500; merges=1666; details=125; scrolls=120; total={total.Elapsed.TotalMilliseconds:F1}ms; p95={p95:F2}ms; allocated/scroll={bytes / 120}B; peak cells={peak}");
        Assert.IsTrue(p95 < 25, $"Composite layout P95 {p95:F2}ms exceeds 25ms.");
        Assert.IsTrue(bytes / 120 < 1024 * 1024, "Composite layout exceeds 1 MiB allocated per scroll.");
        Assert.IsTrue(peak < 180, "Composite realization must remain bounded by the normal viewport.");
    }

    [TestMethod]
    public void DisposingFromAMergedCellTemplateDoesNotLeaveLiveFragmentsOrObservers()
    {
        var (grid, part, _) = Create(6); using var owner = grid;
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock());
        grid.SetRowDetailsExpanded(0, true); grid.SetMergedCells(new[] { new DrawingDataGridMerge(0, 0, 3, 1) });
        var old = part.RealizedMergedCells.ToArray();
        grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ => { grid.Dispose(); return new DrawingTextBlock(); });
        Assert.IsTrue(grid.IsDisposed);
        Assert.IsTrue(old.All(cell => cell.IsDisposed));
        Assert.AreEqual(0, part.RealizedMergedCells.Count);
    }

    [TestMethod]
    public void PageLoadAndEvictionRecomputeVariableMergeHeightWithoutInvokingNullModels()
    {
        var (grid, part, _) = Create(6); using var owner = grid; var source = new ManualPages(6);
        grid.ItemsSource = source;
        grid.PageGrouping = new(source, new[] { new DrawingDataGridPageGroup("all", 0, 6) });
        grid.RowHeightSelector = item => { Assert.IsNotNull(item); return ((Item)item).A == "large" ? 72 : 36; };
        var merge = new DrawingDataGridMerge(0, 0, 3, 1); grid.SetMergedCells(new[] { merge }); Layout(grid);
        Assert.AreEqual(108d, part.FindCell(0, 0)!.LayoutRect.Height);
        source.Load(0, "large"); Layout(grid);
        Assert.AreEqual(144d, part.FindCell(0, 0)!.LayoutRect.Height);
        source.Evict(0); Layout(grid);
        Assert.AreEqual(108d, part.FindCell(0, 0)!.LayoutRect.Height); Assert.AreSame(merge, grid.MergedCells.Single());
    }

    private sealed class GroupModel : System.ComponentModel.INotifyPropertyChanged
    {
        private DrawingDataGridPageGrouping? _grouping;
        public DrawingDataGridPageGrouping? Grouping { get => _grouping; set { _grouping = value; PropertyChanged?.Invoke(this, new(nameof(Grouping))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }
    [TestMethod]
    public void GroupMetadataBindingAndRetemplatingPreserveTheCompositeModel()
    {
        var (grid, part, _) = Create(6); using var owner = grid; var source = new ManualPages(6);
        grid.ItemsSource = source; source.Load(0);
        var model = new GroupModel { Grouping = new(source, new[] { new DrawingDataGridPageGroup("a", 0, 3), new DrawingDataGridPageGroup("b", 3, 3) }) };
        grid.SetBinding(DrawingDataGrid.PageGroupingProperty, MicroSugar.Mxui.Data.TypedBinding.Create(model, value => value.Grouping, nameof(GroupModel.Grouping)));
        var merge = new DrawingDataGridMerge(0, 0, 5, 1); grid.SetMergedCells(new[] { merge }); Layout(grid);
        var old = part.RealizedMergedCells.ToArray(); var replacement = new ContextPresenter();
        grid.Template = new DrawingControlTemplate(_ => replacement, context => context.RegisterName("PART_DataGridPresenter", replacement));
        Layout(grid);
        Assert.IsTrue(old.All(cell => cell.IsDisposed)); Assert.AreSame(model.Grouping, grid.PageGrouping);
        Assert.AreEqual(2, replacement.RealizedMergedCells.Count); Assert.AreSame(merge, grid.MergedCells.Single());
        model.Grouping = null; Layout(grid);
        Assert.AreEqual(0, grid.Groups.Count); Assert.AreEqual(1, replacement.RealizedMergedCells.Count);
        Assert.AreEqual("loaded", replacement.FindCell(0, 0)!.DisplayText);
    }

}
