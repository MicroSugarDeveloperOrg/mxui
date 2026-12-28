using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Core.ContractTests;

[TestClass]
public sealed class DataGridExportAndMultiSelectionTests
{
    private sealed class Dispatcher : MxuiDispatcherBase
    {
        public override bool IsInvokeRequired => false;
        protected override void Post(Action action) => action();
    }
    private sealed class Provider(int count = 400) : IAsyncIndexedDataSource<int>
    {
        public string? Version = "v1";
        public Action<DataPageRequest>? Loading;
        public readonly List<DataPageRequest> Requests = new();
        public Task<DataPage<int>> LoadPageAsync(DataPageRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); Requests.Add(request); Loading?.Invoke(request);
            return Task.FromResult(new DataPage<int>(count, Enumerable.Range(request.StartIndex, Math.Min(request.Count, Math.Max(0, count - request.StartIndex))), Version));
        }
    }
    private static DrawingDataGrid Grid(System.Collections.IEnumerable rows, int count = 3)
    {
        var grid = new DrawingDataGrid { Theme = null, ItemsSource = rows };
        for (var column = 0; column < count; column++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "C" + column, Width = GridLength.Pixels(80), Binding = new DrawingDataGridValueAccessor<int, int>(row => row) });
        return grid;
    }
    [TestMethod]
    public void DisjointUnionSubtractionAndCopyPreserveHolesAndMergedAnchors()
    {
        using var grid = Grid(Enumerable.Range(0, 8).ToArray());
        grid.SelectCells(0, 0, 2, 2); grid.RemoveCellRange(new(1, 1, 1, 1));
        Assert.AreEqual(8L, grid.CellSelection.CellCount); Assert.IsFalse(grid.CellSelection.Contains(1, 1));
        Assert.AreEqual("", DelimitedText.Parse(grid.CopySelectionText())[1][1]);
        grid.AddCellRange(new(1, 1, 1, 1)); Assert.AreEqual(9L, grid.CellSelection.CellCount);
        grid.SetCellRanges(new[] { new DrawingDataGridCellRange(0, 0, 0, 0), new DrawingDataGridCellRange(7, 2, 7, 2) });
        Assert.AreEqual(2L, grid.CellSelection.CellCount); Assert.IsFalse(grid.CellSelection.Contains(3, 1));
        grid.MaximumClipboardCells = 5; Assert.ThrowsExactly<InvalidOperationException>(() => grid.CopySelectionText());
        grid.SetMergedCells(new[] { new DrawingDataGridMerge(0, 0, 2, 2) });
        grid.AddCellRange(new(1, 1, 1, 1)); Assert.AreEqual(4L, grid.CellSelection.CellCount);
        grid.RemoveCellRange(new(1, 1, 1, 1)); Assert.AreEqual(0L, grid.CellSelection.CellCount); Assert.AreEqual("", grid.CopySelectionText());
    }
    [TestMethod]
    public void BindableSelectionIsAppliedWithoutATemplateAndViewChangesRetireIt()
    {
        using var grid = Grid(Enumerable.Range(0, 20).ToArray());
        grid.CellSelection = new(new[] { new DrawingDataGridCellRange(1, 0, 1, 0), new DrawingDataGridCellRange(8, 2, 9, 2) });
        grid.Measure(600, 400); Assert.AreEqual(3L, grid.CellSelection.CellCount); Assert.AreEqual(2, grid.SelectedCellRanges.Count);
        grid.Columns.RemoveAt(2); Assert.AreEqual(0L, grid.CellSelection.CellCount);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => grid.AddCellRange(new(99, 0, 99, 0)));
    }
    [TestMethod]
    public async Task FullQueryExportUsesVersionsAndNeverFillsOrMovesTheViewportCache()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new Dispatcher(), 400, 32, 2);
        await source.LoadPageAsync(0); var cached = source.CachedPageCount;
        using var grid = Grid(source); using var writer = new StringWriter();
        await grid.ExportAsync(writer, requireSnapshotVersion: true);
        var lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual(401, lines.Length); StringAssert.Contains(lines[400], "399");
        Assert.AreEqual(cached, source.CachedPageCount); Assert.AreEqual(0, grid.RealizedCellCount);
        Assert.IsTrue(provider.Requests.Skip(2).All(request => request.SnapshotVersion == "v1"));
        var snapshot = await grid.CaptureExportAsync(requireSnapshotVersion: true);
        grid.Columns[0].Header = "changed"; grid.Dispose();
        Assert.AreEqual("C0", snapshot.Columns[0].Header); Assert.AreEqual("399", snapshot.Rows[399][0]);
    }
    [TestMethod]
    public async Task SameCountVersionChangeStrictVersionAndBudgetsRejectIncompleteSnapshots()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new Dispatcher(), 400, 32, 2);
        using var grid = Grid(source); provider.Loading = request => { if (request.StartIndex > 0) provider.Version = "v2"; };
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => grid.CaptureExportAsync(requireSnapshotVersion: true));
        provider.Loading = null; provider.Version = null;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => grid.CaptureExportAsync(requireSnapshotVersion: true));
        provider.Version = "v3";
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => grid.CaptureExportAsync(maximumRows: 10));
        Assert.AreEqual(0, source.CachedPageCount);
    }
    [TestMethod]
    public async Task QueryReplacementCancellationAndWriterFailureNeverReturnASuccessfulSnapshot()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new Dispatcher(), 400, 32, 2);
        using var grid = Grid(source); using var stop = new CancellationTokenSource();
        provider.Loading = _ => stop.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => grid.CaptureExportAsync(cancellationToken: stop.Token));
        provider.Loading = _ => source.SetQuery();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => grid.CaptureExportAsync());
        provider.Loading = null;
        await Assert.ThrowsExactlyAsync<IOException>(() => grid.ExportAsync(new FailingWriter()));
    }
    private sealed class FailingWriter : StringWriter
    { public override Task WriteLineAsync(string? value) => throw new IOException("writer failed"); }
    [TestMethod, TestCategory("Performance")]
    public async Task ExportAndRangeOperationsHaveBoundedWorkAndNoWholeTableRealization()
    {
        var provider = new Provider(20000); using var source = new PagedItemsSource<int>(provider, new Dispatcher(), 20000, 128, 4);
        using var grid = Grid(source, 8); var watch = Stopwatch.StartNew();
        await grid.ExportAsync(TextWriter.Null, requireSnapshotVersion: true); watch.Stop();
        TestContext.WriteLine($"20000x8 complete CSV: {watch.Elapsed.TotalMilliseconds:F3}ms, {provider.Requests.Count} pages, cache={source.CachedPageCount}, cells={grid.RealizedCellCount}");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.AreEqual(0, source.CachedPageCount); Assert.AreEqual(0, grid.RealizedCellCount);
        watch.Restart(); var selection = DrawingDataGridCellSelection.Empty;
        for (var index = 0; index < 128; index++) selection = selection.Add(new(index * 2, 0, index * 2, 3));
        for (var index = 0; index < 128; index++) Assert.IsFalse(selection.Contains(index * 2 + 1, 1));
        watch.Stop(); TestContext.WriteLine($"128 disjoint ranges: {watch.Elapsed.TotalMilliseconds:F3}ms"); Assert.IsLessThan(1000d, watch.Elapsed.TotalMilliseconds);
    }
    public TestContext TestContext { get; set; } = null!;
    [TestMethod]
    public void ScalarPastePrevalidatesEveryRegionAndNeverWritesTheHoles()
    {
        var rows = Enumerable.Range(0, 5).Select(index => new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row { Amount = index }).ToArray();
        using var mounted = new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted(rows, 3); var grid = mounted.Grid;
        grid.SetCellRanges(new[] { new DrawingDataGridCellRange(0, 1, 0, 1), new DrawingDataGridCellRange(4, 1, 4, 1) });
        var applied = grid.PasteSelectionText("7"); Assert.IsTrue(applied.Success); Assert.AreEqual(2, applied.AppliedCellCount);
        Assert.AreEqual(7, rows[0].Amount); Assert.AreEqual(7, rows[4].Amount); Assert.AreEqual(2, rows[2].Amount);
        Assert.IsFalse(grid.PasteSelectionText("1\t2").Success); Assert.AreEqual(7, rows[0].Amount);
        grid.Columns[1].IsReadOnly = true; Assert.AreEqual(0, grid.PasteSelectionText("9").AppliedCellCount); Assert.AreEqual(7, rows[4].Amount);
    }
    [TestMethod]
    public void PointerToggleAndShiftNavigationPreserveDisjointAreasAndSemanticRemoval()
    {
        var rows = Enumerable.Range(0, 10).Select(_ => new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row()).ToArray();
        using var mounted = new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted(rows, 3); var grid = mounted.Grid;
        grid.SelectCells(0, 0, 0, 0);
        void Click(int row, int column, MicroSugar.Mxui.Input.ModifierKeys modifiers)
        {
            var cell = mounted.Part.FindCell(row, column)!; var bounds = DrawingSemanticTree.GetBounds(mounted.Scene, cell)!.Value;
            var point = new Point(bounds.X + 4, bounds.Y + 4);
            foreach (var phase in new[] { MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerPhase.Released })
            {
                var args = new MicroSugar.Mxui.Input.PointerEventArgs(phase, MicroSugar.Mxui.Input.PointerDeviceType.Mouse)
                { X = point.X, Y = point.Y, PointerId = 93, Button = MicroSugar.Mxui.Input.MouseButton.Left, Modifiers = modifiers };
                if (phase == MicroSugar.Mxui.Input.PointerPhase.Pressed) mounted.Scene.OnPointerPressed(args); else mounted.Scene.OnPointerReleased(args);
            }
        }
        Click(3, 2, MicroSugar.Mxui.Input.ModifierKeys.Ctrl); Assert.AreEqual(2L, grid.CellSelection.CellCount);
        grid.OnKeyDown(new(MicroSugar.Mxui.Input.Key.Down, MicroSugar.Mxui.Input.ModifierKeys.Shift));
        Assert.IsTrue(grid.CellSelection.Contains(0, 0)); Assert.IsTrue(grid.CellSelection.Contains(4, 2)); Assert.IsFalse(grid.CellSelection.Contains(2, 1));
        Click(0, 0, MicroSugar.Mxui.Input.ModifierKeys.Ctrl); Assert.IsFalse(grid.CellSelection.Contains(0, 0));
        Assert.IsTrue(((IDrawingSemanticTableCellElement)mounted.Part.FindCell(3, 2)!).SelectSemantic(false));
        Assert.IsFalse(grid.CellSelection.Contains(3, 2)); Assert.IsTrue(grid.CellSelection.Contains(4, 2));
    }
    [TestMethod]
    public void ExtendingAnOverlappingActiveAreaDoesNotEraseTheEarlierArea()
    {
        var rows = Enumerable.Range(0, 10).Select(_ => new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row()).ToArray();
        using var mounted = new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted(rows, 3); var grid = mounted.Grid; grid.Focus();
        grid.SelectCells(0, 0, 2, 2); grid.AddCellRange(new(1, 1, 3, 2));
        grid.OnKeyDown(new(MicroSugar.Mxui.Input.Key.Up, MicroSugar.Mxui.Input.ModifierKeys.Shift));
        Assert.IsTrue(grid.CellSelection.Contains(0, 2)); Assert.IsTrue(grid.CellSelection.Contains(2, 0));
        Assert.IsFalse(grid.CellSelection.Contains(3, 2)); Assert.AreEqual(9L, grid.CellSelection.CellCount);
    }
    [TestMethod]
    public async Task UnloadCancelsTheOperationButKeepsTheGridAndSourceReusable()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new Dispatcher(), 400, 32, 2);
        using var grid = Grid(source); grid.OnLoaded(); provider.Loading = _ => grid.OnUnloaded();
        await Assert.ThrowsAsync<OperationCanceledException>(() => grid.CaptureExportAsync());
        Assert.IsFalse(grid.IsDisposed); provider.Loading = null;
        Assert.AreEqual(400, (await grid.CaptureExportAsync()).Rows.Count);
    }
    [TestMethod]
    public void InitialBindingDeclarationsApplyMergesBeforeNormalizingSelection()
    {
        using var grid = Grid(Enumerable.Range(0, 8).ToArray());
        grid.MergedCellsSource = new[] { new DrawingDataGridMerge(0, 0, 2, 2) };
        grid.CellSelection = new(new[] { new DrawingDataGridCellRange(1, 1, 1, 1), new DrawingDataGridCellRange(5, 2, 5, 2) });
        grid.Measure(600, 400);
        Assert.AreEqual(5L, grid.CellSelection.CellCount); Assert.AreEqual(2, grid.SelectedCellRanges.Count);
        Assert.IsTrue(grid.CellSelection.Contains(0, 0)); Assert.IsFalse(grid.CellSelection.Contains(3, 1));
    }
    [TestMethod]
    public void ReverseRangeKeepsItsEndpointAndSelectionCallbackMayRetireTheGrid()
    {
        using var grid = Grid(Enumerable.Range(0, 8).ToArray());
        grid.SelectCells(5, 2, 1, 0); Assert.AreEqual(1, grid.CurrentRowIndex); Assert.AreEqual(0, grid.CurrentColumnIndex);
        grid.SelectedCellsChanged += (_, _) => grid.Dispose();
        grid.SelectCells(0, 0, 2, 2); Assert.IsTrue(grid.IsDisposed);
    }
    [TestMethod]
    public void RejectedEditorDraftDoesNotPublishABoundSelectionDifferentFromTheEffectiveSelection()
    {
        var rows = new[] { new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row(), new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row() };
        using var mounted = new MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted(rows, 2); var grid = mounted.Grid;
        grid.SelectCells(0, 1, 0, 1); Assert.IsTrue(grid.BeginEdit());
        ((DrawingTextBox)mounted.Part.FindCell(0, 1)!.Content!).Text = "invalid integer";
        grid.CellSelection = new(new[] { new DrawingDataGridCellRange(1, 1, 1, 1) }); grid.Measure(420, 260);
        Assert.IsTrue(grid.IsEditing); Assert.IsTrue(grid.CellSelection.Contains(0, 1)); Assert.IsFalse(grid.CellSelection.Contains(1, 1));
    }
}
