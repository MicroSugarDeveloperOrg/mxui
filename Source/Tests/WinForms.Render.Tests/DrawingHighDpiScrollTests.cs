using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

// Complete shared sample pages at the same viewport used by the Cairo probes.
[TestClass, DoNotParallelize]
public class DrawingHighDpiScrollTests
{
    public TestContext TestContext { get; set; } = null!;
    [TestMethod, TestCategory("Performance")]
    [DataRow(36, SecondEngine.On), DataRow(46, SecondEngine.On)]
    public void FullGalleryScrollAtNormalHighDpiViewport(int category, bool skia)
        => ScrollAtNormalHighDpiViewport(category, skia, false);

#if MXUI_TEST_SKIA
    [TestMethod, TestCategory("Performance"), DataRow(36), DataRow(46)]
    public void ProfileSkiaSoftwareImageSubmission(int category)
        => ScrollAtNormalHighDpiViewport(category, true, true);
#endif

    private void ScrollAtNormalHighDpiViewport(int category, bool skia, bool profile)
    {
        using var bitmap = new Bitmap(2200, 2800);
        using var graphics = Graphics.FromImage(bitmap);
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 2200, 2800, 2, 2, 1);
        using var scene = new DrawingScene(new RenderSampleApp());
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(category, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info); scene.OnLoaded();
        var frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.FromMilliseconds(16)));
        try
        {
            viewport.Arrange(new Rect(info.LogicalSize)); Paint(); Paint();
            var table = Descendants(page).OfType<DrawingDataGrid>().FirstOrDefault();
            var part = table?.TemplateNameScope?.Find<DrawingDataGridPresenter>("PART_DataGridPresenter");
            Assert.IsTrue(category != 36 || part is not null);
            void Scroll()
            {
                if (table is null) viewport.ScrollBy(12);
                else
                {
                    var bounds = DrawingSemanticTree.GetBounds(scene, part!)!.Value;
                    for (var input = 0; input < 3; input++)
                        scene.OnPointerWheelChanged(new(MicroSugar.Mxui.Input.PointerPhase.WheelChanged, MicroSugar.Mxui.Input.PointerDeviceType.Mouse)
                        { X = bounds.X + 120, Y = bounds.Y + table.ActualColumnHeaderHeight + 12, DeltaY = -8 });
                }
            }
            for (var i = 0; i < 12; i++) { Scroll(); Paint(); }
#if MXUI_TEST_SKIA
            var pipeline = (renderer as SkiaRasterRenderer)?.Metrics;
            var before = pipeline?.Read() ?? default;
#endif
            var stages = new Dictionary<string, double>();
            var previousSink = RenderPerformanceDiagnostics.Sink;
            var times = new double[60]; var bytes = GC.GetAllocatedBytesForCurrentThread();
            if (profile) RenderPerformanceDiagnostics.Sink = (stage, _, elapsed) =>
            {
                if (stage.StartsWith("Gdi.Image.", StringComparison.Ordinal))
                    stages[stage] = stages.GetValueOrDefault(stage) + elapsed.TotalMilliseconds;
            };
            try
            {
                for (var i = 0; i < times.Length; i++)
                {
                    var start = Stopwatch.GetTimestamp(); Scroll(); Paint(); times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
            }
            finally { if (profile) RenderPerformanceDiagnostics.Sink = previousSink; }
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; Array.Sort(times);
            TestContext.WriteLine($"{(skia ? "Skia CPU including raster transfer" : "GDI+")} gallery {category}, 2x, 1100x1400 DIP: mean={times.Average():F2}ms p95={times[56]:F2}ms; managed={bytes / times.Length}B/frame; offset={part?.VerticalOffset ?? viewport.VerticalOffset:F1}. Offscreen full frames, not native present.");
            foreach (var stage in stages)
                TestContext.WriteLine($"Profiled {stage.Key}={stage.Value / times.Length:F2}ms/frame (nested stages, not additive).");
#if MXUI_TEST_SKIA
            if (pipeline is not null)
            {
                var after = pipeline.Read();
                double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency / times.Length;
                TestContext.WriteLine($"Skia software snapshot={Milliseconds(after.SnapshotTicks - before.SnapshotTicks):F2}ms; " +
                    $"readback within snapshot={Milliseconds(after.ReadbackTicks - before.ReadbackTicks):F2}ms; " +
                    $"host submission={Milliseconds(after.SubmissionTicks - before.SubmissionTicks):F2}ms. Inclusive stages cannot be added.");
            }
#endif
            Assert.IsTrue((part?.VerticalOffset ?? viewport.VerticalOffset) > 100);
            Assert.AreEqual(new Size(1100, 1400), scene.LayoutRect.Size);
        }
        finally { renderer.Detach(); page.Dispose(); viewport.Content = null; }
    }
    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement element)
    {
        yield return element;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var item in Descendants(child)) yield return item;
    }
    private sealed class Surface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _owner = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(graphics, info, _owner, () => { });
    }
}
