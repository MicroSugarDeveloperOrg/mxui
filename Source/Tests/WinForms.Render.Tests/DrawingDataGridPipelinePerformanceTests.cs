using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Ink = MicroSugar.Mxui.Media.Color;
using Brush = MicroSugar.Mxui.Media.Brush;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Paired offscreen measurements with identical controls, font layouts and native state.
/// Suppressing ink isolates pixel drawing from traversal/state work, not from all native work.
/// This is not a device/browser GPU benchmark.</summary>
[TestClass]
public class DrawingDataGridPipelinePerformanceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("Performance")]
    public void SameViewportSeparatesControlUpdatesFromNativeInkWithoutChangingTextMetrics()
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420 };
        var reads = 0;
        var accessor = new DrawingDataGridValueAccessor<int, string>(row => { reads++; return "Row " + row + " 中文"; });
        for (var index = 0; index < 32; index++)
            grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + index, Width = GridLength.Pixels(120), Binding = accessor });
        grid.ItemsSource = Enumerable.Range(0, 20000).ToArray(); scene.Children.Add(grid);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var surface = new MeasuringSurface(graphics, info);
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(info);
        var frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100)));
        try
        {
            scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 700, 500)); grid.Arrange(new Rect(0, 0, 640, 420));
            for (var warm = 0; warm < 8; warm++) Paint();
            foreach (var crossRow in new[] { false, true })
            {
                var update = new List<double>(); var traversal = new List<double>(); var ink = new List<double>();
                var frameBytes = new List<long>(); var work = new List<int>();
                for (var iteration = 0; iteration < 30; iteration++)
                {
                    grid.ScrollTo(0, 180.4); Paint(); // identical settled starting window
                    var startReads = reads; var watch = Stopwatch.StartNew();
                    grid.ScrollTo(0, crossRow ? 180.4 + grid.RowHeight : 181.4);
                    watch.Stop(); update.Add(watch.Elapsed.TotalMilliseconds);
                    work.Add(reads - startReads);
                    // Alternate order to avoid systematically giving the first frame's
                    // pending work/font layout to one side of the comparison.
                    int? shapeCalls = null, textCalls = null;
                    foreach (var suppress in iteration % 2 == 0 ? new[] { true, false } : new[] { false, true })
                    {
                        surface.SuppressInk = suppress;
                        var bytes = GC.GetAllocatedBytesForCurrentThread(); watch.Restart(); Paint(); watch.Stop();
                        (suppress ? traversal : ink).Add(watch.Elapsed.TotalMilliseconds);
                        if (!suppress) frameBytes.Add(GC.GetAllocatedBytesForCurrentThread() - bytes);
                        Assert.IsTrue(surface.Shapes > 0 && surface.Text > 0);
                        if (shapeCalls is not null)
                        {
                            Assert.AreEqual(shapeCalls.Value, surface.Shapes);
                            Assert.AreEqual(textCalls!.Value, surface.Text, "Suppression must preserve the same visible text and geometry.");
                        }
                        shapeCalls = surface.Shapes; textCalls = surface.Text;
                    }
                    surface.SuppressInk = false;
                    Assert.IsTrue(grid.RealizedRowCount < 30 && grid.RealizedCellCount < 400);
                }
                if (!crossRow) Assert.IsTrue(work.All(count => count == 0), "Fine scrolling must not re-read retained cell values.");
                else Assert.IsTrue(work.All(count => count <= 8), "Only the entering row may read visible columns.");
                update.Sort(); traversal.Sort(); ink.Sort(); frameBytes.Sort();
                TestContext.WriteLine($"GDI+ 700x500; {(crossRow ? "one-row crossing" : "one-pixel retained window")}; " +
                    $"30 paired frames: control update p50={update[15]:F3}ms; traversal/native state/font metrics without ink p50={traversal[15]:F3}ms; " +
                    $"full frame p50={ink[15]:F3}ms p95={ink[28]:F3}ms; full-frame managed p50={frameBytes[15]}B; " +
                    $"value reads/update max={work.Max()}; commands/frame shapes={surface.Shapes}, text={surface.Text}. " +
                    "No-ink frames retain native save/clip/transform and real measured fonts; neither column is pure CPU or GPU time.");
            }
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }

    private sealed class MeasuringSurface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _owner = new();
        public bool SuppressInk;
        public int Shapes, Text;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw()
        {
            Shapes = Text = 0;
            return new MeasuringSession(new WinFormsDrawingSession(graphics, info, _owner, () => { }), this);
        }
    }

    private sealed class MeasuringSession(IDrawingSession inner, MeasuringSurface surface) :
        IDrawingSession, IPathClipDrawingContext, IStyledStrokeDrawingContext, ITextLayoutContext, IBrushDrawingContext
    {
        public IDrawingContext Context => this;
        public void Dispose() => inner.Dispose();
        public IDrawingState Save() => inner.Context.Save();
        public void ConcatTransform(DrawingTransform transform) => inner.Context.ConcatTransform(transform);
        public void ClipRectangle(Rect bounds) => inner.Context.ClipRectangle(bounds);
        public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero) => ((IPathClipDrawingContext)inner.Context).ClipPath(path, rule);
        public TextLayout CreateTextLayout(TextLayoutRequest request) => ((ITextLayoutContext)inner.Context).CreateTextLayout(request);
        public void DrawTextLayout(TextLayout layout, MicroSugar.Mxui.Point origin, Ink color)
        { surface.Text++; if (!surface.SuppressInk) ((ITextLayoutContext)inner.Context).DrawTextLayout(layout, origin, color); }
        public void FillPath(IDrawingPath path, Ink color, DrawingFillRule rule = DrawingFillRule.NonZero)
        { surface.Shapes++; if (!surface.SuppressInk) inner.Context.FillPath(path, color, rule); }
        public void StrokePath(IDrawingPath path, Ink color, double width = 1)
        { surface.Shapes++; if (!surface.SuppressInk) inner.Context.StrokePath(path, color, width); }
        public void FillRectangle(Rect bounds, Ink color)
        { surface.Shapes++; if (!surface.SuppressInk) inner.Context.FillRectangle(bounds, color); }
        public void FillEllipse(Rect bounds, Ink color)
        { surface.Shapes++; if (!surface.SuppressInk) inner.Context.FillEllipse(bounds, color); }
        public void DrawLine(MicroSugar.Mxui.Point start, MicroSugar.Mxui.Point end, Ink color, double width = 1)
        { surface.Shapes++; if (!surface.SuppressInk) inner.Context.DrawLine(start, end, color, width); }
        public void StrokePath(DrawingPath path, Ink color, DrawingStrokeStyle style)
        { surface.Shapes++; if (!surface.SuppressInk) ((IStyledStrokeDrawingContext)inner.Context).StrokePath(path, color, style); }
        public void FillRectangle(Rect bounds, Brush brush)
        { surface.Shapes++; if (!surface.SuppressInk) ((IBrushDrawingContext)inner.Context).FillRectangle(bounds, brush); }
        public void FillPath(DrawingPath path, Rect box, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero)
        { surface.Shapes++; if (!surface.SuppressInk) ((IBrushDrawingContext)inner.Context).FillPath(path, box, brush, rule); }
    }
}
