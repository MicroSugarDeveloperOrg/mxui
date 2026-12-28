using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class DomDataGridContractTests
{
    private sealed class Surface(bool native) : IRenderSurface, IDrawingNativeTablePresentationFeature, IDrawingSurfaceFeature
    {
        public bool RequiresRealizedCellElements => native;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new(1280, 840), 1280, 840, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => throw new NotSupportedException("This contract does not paint.");
    }
    [TestMethod, DataRow(true), DataRow(false)]
    public void TreeGridMaterializesOnlyTheNativeViewportAndKeepsTheApplicationPreference(bool native)
    {
        TestAppContext.EnsureInitialized();
        using var source = new DrawingFlatTreeDataGridSource<RenderSampleDataGridRowModel>(Enumerable.Range(0, 2000).Select(i => new RenderSampleDataGridRowModel { Id = i, Name = "Row " + i }).ToArray());
        for (var i = 0; i < 32; i++) source.Columns.Add(new DrawingTreeDataGridTextColumn { Header = "Column " + i, Width = new GridLength(130), UseDrawnCells = true,
            Binding = new DrawingTreeDataGridBinding<RenderSampleDataGridRowModel, string>(r => r.Name, (r, v) => r.Name = v, propertyName: nameof(RenderSampleDataGridRowModel.Name)) });
        using var scene = new DrawingScene(null); scene.Styles.Add(new AntDesignTheme()); scene.Styles.Add(new AntDesignTreeDataGridTheme());
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native));
        try
        {
            var grid = new DrawingTreeDataGrid { Source = source, Width = 640, Height = 300, FrozenColumnCount = 1 }; scene.Content = grid;
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Measure(1280, 840); scene.Arrange(new(0, 0, 1280, 840)); scene.UpdateLayout();
            var row = grid.TryGetRow(0)!; Assert.IsFalse(grid.PreferCellTemplates);
            var count = row.CellsPresenter!.GetRealizedElements().Count();
            if (!native) { Assert.AreEqual(0, count); return; }
            Assert.IsTrue(count is > 0 and < 10); Assert.IsTrue(DomNativeControlPolicy.IsSupported(grid));
            Assert.IsTrue(Visuals(grid).OfType<DrawingTreeDataGridColumnHeadersPresenter>().All(p => DomNativeControlPolicy.IsSupported(p)));
            Assert.IsTrue(Visuals(row).OfType<DrawingTreeDataGridCell>().All(c => DomNativeControlPolicy.IsSupported(c)));
            var selected = (DrawingTreeDataGridCell)grid.GetSemanticCell(0, 1)!;
            Assert.IsTrue(selected.SelectSemantic(true)); grid.Focus();
            using var semantics = new DrawingSemanticBridge(() => { }); semantics.SetRoot(scene);
            var focused = semantics.Snapshot().Where(n => n.Role == DrawingSemanticRole.Cell && n.IsFocused).ToArray();
            Assert.AreEqual(1, focused.Length, "A live cell lease must not make every cell the keyboard current cell.");
            Assert.AreEqual(1, focused[0].ColumnIndex); Assert.AreEqual(0, focused[0].RowIndex);
            Assert.IsNotNull(grid.GetSemanticCell(1999, 31)); scene.UpdateLayout();
            Assert.IsNotNull(grid.TryGetCell(31, 1999)); Assert.IsTrue(grid.RowsPresenter!.GetRealizedElements().Count() < 20);
            Assert.IsFalse(grid.PreferCellTemplates);
        }
        finally { renderer.Detach(); }
    }
}
