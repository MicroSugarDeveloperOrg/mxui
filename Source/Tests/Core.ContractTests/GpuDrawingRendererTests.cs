using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class GpuDrawingRendererTests
{
    private sealed class Surface : IRenderSurface, IRenderSurfaceGpuDrawingFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(20, 20), 20, 20, 1, 1);
        public bool Supported = true;
        public string BackendName => "Test GPU";
        public bool PreservesContents { get; set; }
        public RenderFrame? Frame;
        public RenderSurfaceInfo? Resized;
        public Session? Last;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => Supported ? this as TFeature : null;
        public void ResizeGpuDrawing(RenderSurfaceInfo info) => Resized = info;
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
        { Assert.AreSame(Resized, info); Frame = frame; return Last = new(); }
    }
    private sealed class Session : IAbortableDrawingSession, IDrawingContext
    {
        public bool Aborted, Submitted;
        public IDrawingContext Context => this;
        public void Abort() => Aborted = true;
        public void Dispose() => Submitted = true;
        public IDrawingState Save() => throw new NotSupportedException();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DamageCullingMatchesActualGpuRetention(bool retained)
    {
        var surface = new Surface { PreservesContents = retained };
        var requested = new RenderFrame(42, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(16), new Rect(1, 1, 3, 3));
        RenderFrame? received = null;
        var renderer = new DrawingRenderer((_, _, frame) => received = frame).UseGpu2DRender();
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(requested);
        Assert.AreSame(surface.Frame, received);
        Assert.AreEqual(retained ? requested.Damage : null, received!.Damage);
        Assert.AreEqual(requested.Number, received.Number);
        Assert.AreEqual(requested.Timestamp, received.Timestamp);
        Assert.AreEqual(requested.Delta, received.Delta);
        Assert.IsTrue(surface.Last!.Submitted);
        renderer.Detach();
    }
    [TestMethod]
    public void MissingGpuBackendDoesNotSilentlyFallBack()
    {
        var renderer = new DrawingRenderer((_, _, _) => { }).UseGpu2DRender();
        var surface = new Surface { Supported = false };
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Attach(surface));
        surface.Supported = true;
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); renderer.Detach();
    }
    [TestMethod]
    public void FailedDrawingAbortsWithoutPresentingAndCanRetry()
    {
        var surface = new Surface(); var fail = true;
        var renderer = new DrawingRenderer((_, _, _) => { if (fail) throw new InvalidOperationException("draw"); }).UseGpu2DRender();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(frame));
        Assert.IsTrue(surface.Last!.Aborted); Assert.IsFalse(surface.Last.Submitted);
        fail = false; renderer.Render(frame); Assert.IsTrue(surface.Last!.Submitted); renderer.Detach();
    }
}
