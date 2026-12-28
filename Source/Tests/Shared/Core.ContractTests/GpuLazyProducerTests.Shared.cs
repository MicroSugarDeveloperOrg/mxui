using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class GpuLazyProducerTests
{
    private sealed class Device : IRenderSurfaceGpuFeature, ICompositionSurfaceInteropFeature
    {
        public Guid DeviceId { get; set; } = Guid.NewGuid();
        public GpuBackend GpuBackend => GpuBackend.OpenGL;

        public IGpuSurfaceLease CreateGpuSurface(int width, int height) => throw new NotSupportedException();
        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;
    }

    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceGpuDrawingFeature, IDeferredGpuSurfaceInteropFeature
    {
        internal Device Current = new();
        internal bool Inside;
        internal bool ExposeBeforeDraw;
        internal bool DeferredInterop = true;
        internal int Draws;
        internal bool RejectDraw = default;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(32, 32), 32, 32, 1, 1);
        public string BackendName => "Explicit lazy GPU";
        public bool PreservesContents => false;

        public T? GetFeature<T>()
            where T : class, IRenderSurfaceFeature => typeof(T) == typeof(IDeferredGpuSurfaceInteropFeature) && !DeferredInterop ? null : this as T ?? (Inside || ExposeBeforeDraw ? Current as T : null);
        public void ResizeGpuDrawing(RenderSurfaceInfo info)
        {
        }

        public IDrawingSession BeginDraw() { Inside = true; return new Session(this); }
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
        {
            Inside = true;
            return new Session(this);
        }
    }

    private sealed class Session(Surface owner) : IAbortableDrawingSession, IDrawingContext, IGpuSurfaceDrawingContext
    {
        public IDrawingContext Context => this;

        public void Abort() => owner.Inside = false;
        public void Dispose() => owner.Inside = false;
        public bool DrawGpuSurface(IGpuSurfaceLease lease, Rect rect)
        {
            Assert.IsTrue(owner.Inside);
            owner.Draws++;
            return !owner.RejectDraw;
        }

        private sealed class State : IDrawingState { public void Dispose() { } }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform t)
        {
        }

        public void ClipRectangle(Rect r)
        {
        }

        public void FillPath(IDrawingPath p, Color c, DrawingFillRule rule = DrawingFillRule.NonZero)
        {
        }

        public void StrokePath(IDrawingPath p, Color c, double w = 1)
        {
        }

        public void FillRectangle(Rect r, Color c)
        {
        }

        public void FillEllipse(Rect r, Color c)
        {
        }

        public void DrawLine(Point a, Point b, Color c, double w = 1)
        {
        }
    }

    private sealed class Producer(Surface surface) : IGpuSurfaceProducer
    {
        public int Attaches, Resizes, Detaches;
        private IGpuSurfaceLease? _lease;
        public bool FailAttach = default;
        public void Attach(IRenderSurfaceGpuFeature d)
        {
            Assert.IsTrue(surface.Inside);
            Attaches++;
            if (FailAttach)
                throw new FormatException();
            _lease = new GpuSurfaceLease<object>(new(GpuBackend.OpenGL, d.DeviceId, 0, 32, 32), new(), _ =>
            {
            }, () => true, new OrderedGpuQueueSynchronization());
            Assert.IsTrue(_lease.TryBeginWrite(out var w));
            using (w)
                w!.Publish();
        }

        public void Resize(RenderSurfaceInfo info)
        {
            Assert.IsTrue(surface.Inside);
            Resizes++;
        }

        public IGpuSurfaceLease? Render(RenderFrame f)
        {
            Assert.IsTrue(surface.Inside);
            return _lease;
        }

        public void Detach()
        {
            Detaches++;
            _lease?.Dispose();
            _lease = null;
        }

        public void Dispose() => _lease?.Dispose();
    }
}
