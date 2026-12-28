using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class GpuNativePresentationTests
{
    [TestMethod]
    public void NativePresentationNeedsNoDrawingContextAndUsesOneReadScope()
    {
        using var surface = new Surface(); using var producer = new Producer(surface.Lease);
        var renderer = new GpuSurfaceRenderer(producer); renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, surface.Presented); // Unpublished output.
        Publish(surface.Lease); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, surface.Presented); Assert.AreEqual(new Rect(surface.Info.LogicalSize), surface.LastBounds);
        Assert.AreEqual(0, surface.Synchronization.Readers);
        Assert.AreEqual(1, surface.Synchronization.MaxReaders); renderer.Detach(); Assert.AreEqual(1, producer.Detaches);
    }
    [TestMethod]
    public void BusyOutputKeepsLastPresentedFrameAndNeverWaitsOrBeginsDrawing()
    {
        using var surface = new Surface(); using var producer = new Producer(surface.Lease); var renderer = new GpuSurfaceRenderer(producer);
        renderer.Attach(surface); renderer.Resize(surface.Info); Publish(surface.Lease); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsTrue(surface.Lease.TryBeginWrite(out var writing));
        using (writing) { renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(1, surface.Presented); writing!.Publish(); }
        renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(2, surface.Presented); renderer.Detach();
    }
    [TestMethod]
    public void ForeignDeviceAndStaleGenerationAreRejectedBeforePresentation()
    {
        using var surface = new Surface();
        using var foreign = new GpuSurfaceLease<object>(new(GpuBackend.OpenGL, Guid.NewGuid(), 1, 32, 32), new(), _ => { }, () => true, new OrderedGpuQueueSynchronization());
        using var producer = new Producer(foreign); var renderer = new GpuSurfaceRenderer(producer); renderer.Attach(surface); renderer.Resize(surface.Info);
        Publish(foreign); Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(0, surface.Presented); renderer.Detach();
        using var sameProducer = new Producer(surface.Lease); renderer = new(sameProducer); renderer.Attach(surface); renderer.Resize(surface.Info);
        Publish(surface.Lease); surface.Generation++;
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero))); renderer.Detach();
    }
    [TestMethod]
    public void ProducerAttachFailureRollsBackAndRendererCanBeReattached()
    {
        using var surface = new Surface(); using var producer = new Producer(surface.Lease) { FailAttach = true }; var renderer = new GpuSurfaceRenderer(producer);
        Assert.ThrowsExactly<FormatException>(() => renderer.Attach(surface)); Assert.AreEqual(1, producer.Detaches);
        producer.FailAttach = false; renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Detach(); Assert.AreEqual(2, producer.Detaches);
    }
    [TestMethod]
    public void AttachAndCleanupFailurePreserveBothDiagnosticsAndAllowRetry()
    {
        using var surface = new Surface(); using var producer = new Producer(surface.Lease) { FailAttach = true, FailDetach = true };
        var renderer = new GpuSurfaceRenderer(producer);
        var error = Assert.ThrowsExactly<AggregateException>(() => renderer.Attach(surface));
        Assert.IsInstanceOfType<FormatException>(error.InnerExceptions[0]);
        Assert.IsInstanceOfType<ApplicationException>(error.InnerExceptions[1]);
        producer.FailAttach = producer.FailDetach = false;
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Detach(); Assert.AreEqual(2, producer.Detaches);
    }
    [TestMethod]
    public void ExistingDrawingImportStillUsesDrawingFeatureOnlyForReadyFrames()
    {
        using var surface = new Surface(false); using var producer = new Producer(surface.Lease);
        var renderer = new GpuSurfaceRenderer(producer); renderer.Attach(surface); renderer.Resize(surface.Info);
        Assert.AreEqual(1, surface.DrawingQueries);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, surface.DrawingBegins);
        Publish(surface.Lease);
        Assert.ThrowsExactly<FormatException>(() => renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(1, surface.DrawingBegins); Assert.AreEqual(0, surface.Presented);
        Assert.AreEqual(0, surface.Synchronization.Readers); renderer.Detach();
    }
    private static void Publish(IGpuSurfaceLease lease) { Assert.IsTrue(lease.TryBeginWrite(out var write)); using (write) write!.Publish(); }
    private sealed class Sync : IGpuFrameSynchronization
    {
        private bool _writing; public int Readers, MaxReaders;
        public bool TryBeginWrite() { if (_writing || Readers > 0) return false; return _writing = true; }
        public void EndWrite(bool published) => _writing = false;
        public bool TryBeginRead(long version) { if (_writing || version <= 0) return false; Readers++; MaxReaders = Math.Max(MaxReaders, Readers); return true; }
        public void EndRead() => Readers--;
    }
    private sealed class Surface : IRenderSurface, IRenderSurfaceGpuFeature, IGpuSurfacePresentationFeature, IDrawingSurfaceFeature, IDisposable
    {
        private readonly bool _native;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => new(new Size(100, 80), 100, 80, 1, Generation);
        public long Generation = 1; public int Presented, DrawingQueries, DrawingBegins; public Rect LastBounds;
        public Guid DeviceId { get; } = Guid.NewGuid(); public GpuBackend GpuBackend => GpuBackend.OpenGL;
        public Sync Synchronization { get; } = new(); public IGpuSurfaceLease Lease { get; }
        public Surface(bool native = true)
        { _native = native; Lease = new GpuSurfaceLease<object>(new(GpuBackend, DeviceId, 1, 32, 32), new(), _ => { }, () => true, Synchronization); }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
        {
            if (!_native && typeof(T) == typeof(IGpuSurfacePresentationFeature)) return null;
            if (typeof(T) == typeof(IDrawingSurfaceFeature))
            { DrawingQueries++; Assert.IsFalse(_native, "Native presentation must not query or emulate a 2D context."); }
            return this as T;
        }
        public IDrawingSession BeginDraw() { DrawingBegins++; throw new FormatException("Probe reached the existing drawing-session path."); }
        public IGpuSurfaceLease CreateGpuSurface(int w, int h) => throw new NotSupportedException();
        public bool CanImport(GpuSurfaceDescriptor d) => d.DeviceId == DeviceId && d.Generation == Generation;
        public bool TryPresent(IGpuSurfaceLease lease, Rect bounds)
        { if (!lease.TryAcquireRead(out var read)) return false; using (read) { Presented++; LastBounds = bounds; } return true; }
        public void Dispose() => Lease.Dispose();
    }
    private sealed class Producer(IGpuSurfaceLease lease) : IGpuSurfaceProducer
    {
        public int Detaches; public bool FailAttach, FailDetach;
        public void Attach(IRenderSurfaceGpuFeature device) { if (FailAttach) throw new FormatException(); }
        public void Resize(RenderSurfaceInfo info) { }
        public IGpuSurfaceLease? Render(RenderFrame frame) => lease;
        public void Detach() { Detaches++; if (FailDetach) throw new ApplicationException(); }
        public void Dispose() { }
    }
}