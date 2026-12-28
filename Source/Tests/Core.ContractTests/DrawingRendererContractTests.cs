using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingRendererContractTests
{
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(100, 50), 200, 100, 2, 1);
        public bool Supported = true;
        public bool FailBegin;
        public bool Abortable;
        public Exception? EndError;
        public Session? LastSession;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
            => Supported ? this as TFeature : null;
        public IDrawingSession BeginDraw()
        {
            if (FailBegin) throw new InvalidOperationException("begin failed");
            return LastSession = Abortable
                ? new AbortableSession { EndError = EndError }
                : new Session { EndError = EndError };
        }
    }
    private class Session : IDrawingSession, IDrawingContext
    {
        public bool Disposed;
        public Exception? EndError;
        public int DisposeCalls;
        public int Draws;
        public IDrawingContext Context => this;
        public IDrawingState Save() => throw new NotSupportedException();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void Dispose() { DisposeCalls++; Disposed = true; if (EndError != null) throw EndError; }
        public void FillRectangle(Rect bounds, Color color) => Draws++;
        public void FillEllipse(Rect bounds, Color color) => Draws++;
        public void DrawLine(Point start, Point end, Color color, double width = 1) => Draws++;
    }
    private sealed class AbortableSession : Session, IAbortableDrawingSession
    {
        public int AbortCalls;
        public void Abort() => AbortCalls++;
    }
    private static RenderFrame Frame() => new(1, TimeSpan.Zero, TimeSpan.Zero);

    [TestMethod]
    public void DrawingAndEndFailuresAreBothPreserved()
    {
        var drawError = new InvalidOperationException("drawing failed");
        var endError = new InvalidOperationException("submission failed");
        var surface = new Surface { EndError = endError };
        var renderer = new DrawingRenderer((_, _, _) => throw drawError);
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        var error = Assert.ThrowsExactly<AggregateException>(() => renderer.Render(Frame()));
        Assert.AreSame(drawError, error.InnerExceptions[0]);
        Assert.AreSame(endError, error.InnerExceptions[1]);
        Assert.AreEqual(1, surface.LastSession!.DisposeCalls);
        renderer.Detach();
    }

    [TestMethod]
    public void EndFailureIsNotRetriedAndResetsRenderingGuard()
    {
        var endError = new InvalidOperationException("submission failed");
        var surface = new Surface { EndError = endError };
        var renderer = new DrawingRenderer((_, _, _) => { });
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        Assert.AreSame(endError, Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame())));
        Assert.AreEqual(1, surface.LastSession!.DisposeCalls);
        surface.EndError = null;
        renderer.Render(Frame());
        Assert.AreEqual(1, surface.LastSession!.DisposeCalls);
    }

    [TestMethod]
    public void DrawReceivesLatestInfoAndFrameAndDisposesSession()
    {
        var surface = new Surface();
        var info = new RenderSurfaceInfo(new Size(20, 10), 30, 20, 1.5, 2, 1);
        var frame = Frame();
        var renderer = new DrawingRenderer((context, actualInfo, actualFrame) =>
        {
            Assert.AreSame(info, actualInfo);
            Assert.AreSame(frame, actualFrame);
            context.FillRectangle(new Rect(info.LogicalSize), Colors.Red);
        });
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        renderer.Resize(info);
        renderer.Render(frame);
        Assert.IsTrue(surface.LastSession!.Disposed);
        Assert.AreEqual(1, surface.LastSession.Draws);
    }

    [TestMethod]
    public void DrawingFailureDisposesSessionAndPropagatesOriginalError()
    {
        var surface = new Surface();
        var error = new InvalidOperationException("draw failed");
        var renderer = new DrawingRenderer((_, _, _) => throw error);
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        Assert.AreSame(error, Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame())));
        Assert.IsTrue(surface.LastSession!.Disposed);
        renderer.Detach();
    }

    [TestMethod]
    public void DrawingFailureAbortsCapableSessionWithoutSubmitting()
    {
        var surface = new Surface { Abortable = true };
        var error = new InvalidOperationException("draw failed");
        var renderer = new DrawingRenderer((_, _, _) => throw error);
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        Assert.AreSame(error, Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame())));
        var session = (AbortableSession)surface.LastSession!;
        Assert.AreEqual(1, session.AbortCalls);
        Assert.AreEqual(0, session.DisposeCalls);
        renderer.Detach();
    }

    [TestMethod]
    public void MissingBackendFailsAttachWithoutPoisoningRenderer()
    {
        var renderer = new DrawingRenderer((_, _, _) => { });
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Attach(new Surface { Supported = false }));
        var surface = new Surface();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        renderer.Render(Frame());
        Assert.IsTrue(surface.LastSession!.Disposed);
    }

    [TestMethod]
    public void LifecycleRequiresResizeAndClearsItOnDetach()
    {
        var renderer = new DrawingRenderer((_, _, _) => { });
        var surface = new Surface();
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame()));
        renderer.Attach(surface);
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Attach(surface));
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame()));
        renderer.Resize(surface.Info);
        renderer.Detach();
        renderer.Detach();
        renderer.Attach(surface);
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame()));
    }

    [TestMethod]
    public void BeginFailureResetsReentrancyGuard()
    {
        var renderer = new DrawingRenderer((_, _, _) => { });
        var surface = new Surface { FailBegin = true };
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(Frame()));
        surface.FailBegin = false;
        renderer.Render(Frame());
        Assert.IsTrue(surface.LastSession!.Disposed);
    }

    [TestMethod]
    public void DrawCannotReenterOrChangeLifecycle()
    {
        var surface = new Surface();
        DrawingRenderer? renderer = null;
        renderer = new DrawingRenderer((_, _, frame) =>
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer!.Render(frame));
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer!.Resize(surface.Info));
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer!.Detach());
        });
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        renderer.Render(Frame());
        Assert.IsTrue(surface.LastSession!.Disposed);
    }
}
