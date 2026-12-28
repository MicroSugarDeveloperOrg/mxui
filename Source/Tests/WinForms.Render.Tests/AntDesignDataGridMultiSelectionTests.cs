using MicroSugar.Mxui.TestSupport;
using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, TestCategory("Performance")]
    public void FullGalleryMultiSelectionKeepsViewportAndHasBoundedInputPaintAndAllocation()
    {
        using var measurement = PerformanceThreadScope.Enter();
        var app = new GallerySampleApp(); using var fixture = new InputRasterFixture();
        fixture.Scene.IsReducedMotionPreferred = false;
        fixture.Scene.Resources.MergedDictionaries.Add(app.Resources); using var css = GalleryAppearance.Create().AttachScope(fixture.Scene);
        var model = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(model); fixture.Scene.Content = shell;
        model.SelectedKey = "data-grid"; fixture.Paint();
        var page = SelectWalk(shell).OfType<RenderSampleDataGrid>().Single(); var grid = page.Table;
        Assert.AreEqual(20000, grid.SemanticRowCount); Assert.AreEqual(32, grid.Columns.Count);
        Assert.AreEqual(new Size(1100, 1400), fixture.Info.LogicalSize);
        var inputs = new List<double>(); var frames = new List<double>(); var allocations = new List<long>();
        for (var index = 0; index < 38; index++)
        {
            var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
            grid.SetCellRanges(new[] { new DrawingDataGridCellRange(0, 1, 2, 1), new DrawingDataGridCellRange(5, 2, 7 + index % 2, 2) });
            watch.Stop(); var input = watch.Elapsed.TotalMilliseconds; watch.Restart(); fixture.Paint(); watch.Stop();
            if (index >= 8) { inputs.Add(input); frames.Add(watch.Elapsed.TotalMilliseconds); allocations.Add(GC.GetAllocatedBytesForCurrentThread() - bytes); }
            Assert.IsFalse(grid.CellSelection.Contains(4, 1)); Assert.IsTrue(grid.RealizedRowCount < 30); Assert.IsTrue(grid.RealizedCellCount < 300);
        }
        inputs.Sort(); frames.Sort(); allocations.Sort();
        Console.WriteLine($"Full Gallery 1100x1400 DIP @125%, GDI, 20000x32, normal effects: input P95={inputs[28]:F3}ms; frame P95={frames[28]:F3}ms; allocated P95={allocations[28]} B; realized={grid.RealizedCellCount}. CPU scopes, not GUI input-to-display latency.");
        Assert.IsLessThan(50d, inputs[28]); Assert.IsLessThan(100d, frames[28]); Assert.IsLessThan(1048576L, allocations[28]);
    }
}
