using System.Numerics;
using MicroSugar.Mxui.Graphics.Tests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Native3D.Tests;
[TestClass]
public class BackgroundRecordingTests
{
    [TestMethod]
    public void DeferredRecordingProducesPixelsAndRejectsUnpublishedForeignOrStaleTargets()
    {
        using var owner = new Direct3D11Device();
        using var renderer = new Direct3D11BackgroundRenderer(owner);
        using var texture = owner.CreateGpuSurface(64, 64);
        using var other = owner.CreateGpuSurface(64, 64);
        Assert.IsTrue(texture.TryBeginWrite(out var writing));
        using (writing)
        {
            Assert.IsTrue(renderer.TryRecord(writing!, Render3DContent.GetBatches(new Cube3DContent()), Camera3D.Default.ViewProjection(1), true, out var task));
            Assert.IsFalse(texture.TryAcquireRead(out _), "Worker completion cannot bypass UI publication.");
            using var commands = task!.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Assert.IsTrue(other.TryBeginWrite(out var foreign));
            using (foreign)
                Assert.ThrowsExactly<NotSupportedException>(() => commands.Execute(foreign!));
            commands.Execute(writing!);
            Assert.ThrowsExactly<InvalidOperationException>(() => commands.Execute(writing!));
            using var fence = owner.CreateQueueFence();
            var point = fence.Signal();
            fence.EnqueueWait(point);
            writing!.Publish();
        }

        var pixels = GpuPixelProbe.Read(owner, texture);
        Assert.IsTrue(pixels.Where((_, i) => i % 4 != 3).Count(x => x > 0) > 100);
        Assert.IsTrue(texture.TryBeginWrite(out var stale));
        using (stale)
        {
            Assert.IsTrue(renderer.TryRecord(stale!, Array.Empty<GpuTriangleBatch>(), Matrix4x4.Identity, true, out var task));
            using var commands = task!.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            owner.InvalidateSurfaces();
            Assert.ThrowsExactly<ObjectDisposedException>(() => commands.Execute(stale!));
        }
    }

    [TestMethod]
    public void OutstandingRecordingsAreBoundedAndReleaseAllowsAnotherSubmission()
    {
        using var owner = new Direct3D11Device();
        using var renderer = new Direct3D11BackgroundRenderer(owner);
        using var texture = owner.CreateGpuSurface(32, 32);
        Assert.IsTrue(texture.TryBeginWrite(out var writing));
        using (writing)
        {
            Assert.IsTrue(renderer.TryRecord(writing!, Array.Empty<GpuTriangleBatch>(), Matrix4x4.Identity, true, out var a));
            Assert.IsTrue(renderer.TryRecord(writing!, Array.Empty<GpuTriangleBatch>(), Matrix4x4.Identity, true, out var b));
            Assert.IsFalse(renderer.TryRecord(writing!, Array.Empty<GpuTriangleBatch>(), Matrix4x4.Identity, true, out _));
            using var ca = a!.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            using var cb = b!.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            ca.Dispose();
            Assert.IsTrue(renderer.TryRecord(writing!, Array.Empty<GpuTriangleBatch>(), Matrix4x4.Identity, true, out var c));
            using var cc = c!.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            cc.Execute(writing!);
            writing!.Publish();
        }

        CollectionAssert.AreEqual(new byte[32 * 32 * 4], GpuPixelProbe.Read(owner, texture));
    }

    [TestMethod]
    public void BackgroundSessionReturnsLastFrameWhileRecordingAndResizeDropsOldCommands()
    {
        using var device = new Direct3D11Device();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session = new Direct3D11Session(dispatchToOwner: callbacks.Enqueue);
        session.Attach(device);
        session.Resize(new(new Size(64, 64), 64, 64, 1, 1));
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        Assert.IsNull(session.Render(frame));
        MicroSugar.Mxui.Rendering.Composition.IGpuSurfaceLease? output = null;
        Assert.IsTrue(SpinWait.SpinUntil(() =>
        {
            while (callbacks.TryDequeue(out var callback))
                callback();
            output = session.Render(frame);
            return output is not null;
        }, TimeSpan.FromSeconds(10)));
        Assert.IsTrue(GpuPixelProbe.Read(device, output!).Any(x => x > 0));
        var first = output;
        session.Content = new Cube3DContent(Matrix4x4.CreateRotationY(.5f));
        Assert.AreSame(first, session.Render(frame));
        session.Resize(new(new Size(48, 48), 48, 48, 1, 1));
        Assert.IsFalse(first!.IsValid);
        output = null;
        Assert.IsTrue(SpinWait.SpinUntil(() =>
        {
            while (callbacks.TryDequeue(out var callback))
                callback();
            output = session.Render(frame);
            return output is not null;
        }, TimeSpan.FromSeconds(10)));
        Assert.AreEqual(48, output!.Descriptor.PixelWidth);
        session.Detach();
        while (callbacks.TryDequeue(out var callback))
            callback();
        Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
    }
}
