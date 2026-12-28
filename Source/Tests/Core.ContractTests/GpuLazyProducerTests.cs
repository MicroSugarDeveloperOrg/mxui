using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed partial class GpuLazyProducerTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeferredAttachResizeAndReplacementUseActualCurrentFrame(bool alreadyCreated)
    {
        var surface = new Surface
        {
            ExposeBeforeDraw = alreadyCreated
        };
        using var producer = new Producer(surface);
        var renderer = new GpuSurfaceRenderer(producer).UseGpu2DRender();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        Assert.AreEqual(0, producer.Attaches);
        Assert.AreEqual(0, producer.Resizes);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, producer.Attaches);
        Assert.AreEqual(1, producer.Resizes);
        Assert.AreEqual(1, surface.Draws);
        renderer.Resize(surface.Info);
        Assert.AreEqual(1, producer.Resizes);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(2, producer.Resizes);
        surface.Current = new();
        renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(2, producer.Attaches);
        Assert.AreEqual(1, producer.Detaches);
        // Some bridge features retain their managed wrapper while replacing
        // the underlying native context. Reference identity alone is insufficient.
        surface.Current.DeviceId = Guid.NewGuid();
        renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(3, producer.Attaches);
        Assert.AreEqual(2, producer.Detaches);
        renderer.Detach();
        Assert.AreEqual(3, producer.Detaches);
        Assert.IsFalse(surface.Inside);
    }

    [TestMethod]
    public void GpuDrawingWithoutExplicitInteropDoesNotPretendToSupportGpuProducer()
    {
        var surface = new Surface
        {
            DeferredInterop = false
        };
        using var producer = new Producer(surface);
        var renderer = new GpuSurfaceRenderer(producer).UseGpu2DRender();
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Attach(surface));
        Assert.AreEqual(0, producer.Attaches);
    }

    [TestMethod]
    public void DetachBeforeFirstFrameDoesNotDetachUnattachedProducer()
    {
        var s = new Surface();
        using var p = new Producer(s);
        var r = new GpuSurfaceRenderer(p).UseGpu2DRender();
        r.Attach(s);
        r.Resize(s.Info);
        r.Detach();
        Assert.AreEqual(0, p.Attaches);
        Assert.AreEqual(0, p.Detaches);
    }

    [TestMethod]
    public void DeferredAttachFailureAbortsFrameAndAllowsRetry()
    {
        var s = new Surface();
        using var p = new Producer(s)
        {
            FailAttach = true
        };
        var r = new GpuSurfaceRenderer(p).UseGpu2DRender();
        r.Attach(s);
        r.Resize(s.Info);
        Assert.ThrowsExactly<FormatException>(() => r.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.IsFalse(s.Inside);
        Assert.AreEqual(1, p.Detaches);
        p.FailAttach = false;
        r.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, s.Draws);
        r.Detach();
    }
}
