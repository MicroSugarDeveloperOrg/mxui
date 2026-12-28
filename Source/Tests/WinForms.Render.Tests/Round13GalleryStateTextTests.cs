using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class Round13GalleryStateTextTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void FullGalleryStateTextKeepsItsMeasuredInkAfterRecycling() => RunGallery();

    private void RunGallery()
    {
        var saved = MxuiApplication.SharedApplication;
        var app = new GallerySampleApp();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
        using var surface = new GallerySurface();
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Resources.MergedDictionaries.Add(app.Resources);
        using var css = GalleryAppearance.Create().AttachScope(scene);
        var model = new GalleryWindowViewModel();
        var shell = new GalleryShell(); shell.Attach(model); scene.Content = shell;
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
        long frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
        try
        {
            Paint(); model.SelectedKey = "data-grid"; Paint(); Paint();
            var grid = Walk(shell).OfType<RenderSampleDataGrid>().Single().Table;
            for (var iteration = 0; iteration < 100; iteration++)
            {
                grid.ScrollTo(0, iteration % 2 == 0 ? 306 : 0); Paint();
                var checkedLabels = 0;
                foreach (var cell in Walk(grid).OfType<DrawingDataGridCell>().Where(cell => cell.ColumnIndex == 3))
                    foreach (var leaf in Walk(cell).OfType<DrawingTextBlock>().Where(leaf => leaf.Text is "Pending" or "Ready"))
                    {
                        checkedLabels++;
                        using var session = surface.BeginDraw();
                        using var natural = ((ITextLayoutContext)session.Context).CreateTextLayout(new TextLayoutRequest(
                            leaf.Text!, leaf.TextStyle, new Size(double.PositiveInfinity, double.PositiveInfinity)));
                        Assert.IsGreaterThanOrEqualTo(natural.Metrics.Size.Width - .01, leaf.LayoutRect.Width,
                            $"Iteration={iteration}, row={cell.RowIndex}, column={cell.ColumnIndex}, text={leaf.Text}, " +
                            $"natural={natural.Metrics.Size}, desired={leaf.DesiredSize}, bounds={leaf.LayoutRect}");
                    }
                Assert.IsGreaterThan(0, checkedLabels, "The status-template labels must be realized in every measured viewport.");
            }
            TestContext.WriteLine("Complete Gallery, GDI+, 1280x808 DIP, 1x, 20,000 rows/32 columns; 50 round trips 0/306 DIP. Every viewport checked against real unbounded text metrics. Offscreen functional verification only, not native-window evidence or performance.");
        }
        finally { renderer.Detach(); MxuiApplication.SharedApplication = saved; }
    }

    private static IEnumerable<IDrawingElement> Walk(IDrawingElement element)
    {
        yield return element;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var descendant in Walk(child)) yield return descendant;
    }

    private sealed class GallerySurface : IRenderSurface, IDrawingSurfaceFeature, IDisposable
    {
        private readonly Bitmap _bitmap = new(1280, 808);
        private readonly Graphics _graphics;
        private readonly object _owner = new();
        public GallerySurface() => _graphics = Graphics.FromImage(_bitmap);
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1280, 808), 1280, 808, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(_graphics, Info, _owner, static () => { });
        public void Dispose() { _graphics.Dispose(); _bitmap.Dispose(); }
    }
}
