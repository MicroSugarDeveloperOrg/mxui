using System.Numerics;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

#if MXUI_SKIA_GPU_TEST
namespace MicroSugar.Mxui.SkiaGpu.Tests;
#elif MXUI_GLES
namespace MicroSugar.Mxui.OpenGles.Tests;
#else
namespace MicroSugar.Mxui.OpenGl.Tests;
#endif
public sealed unsafe partial class Gpu2DPixelTests
{
    private static GpuTriangleBatch BackgroundMesh(Vector4 tint) => new(new float[] { -.9f, -.9f, .5f, 0, 0, 1, 1, 1, 1, 1, 0, 0, .9f, -.9f, .5f, 0, 0, 1, 1, 1, 1, 1, 1, 0, 0, .9f, .5f, 0, 0, 1, 1, 1, 1, 1, .5f, 1 }, new uint[] { 0, 1, 2 }, Matrix4x4.Identity, tint);
    [TestMethod]
    public void BackgroundSharedContextFencesReuseAndPublishActualPixels() => Run((native, device) =>
    {
        var feature = (IGpuBackgroundTriangleSurfaceFeature)device;
        using var lease = device.CreateGpuSurface(64, 64);
        var mesh = BackgroundMesh(new(1, 0, 0, 1));
        long uploads = 0;
        for (var i = 0; i < 12; i++)
        {
            Assert.IsTrue(lease.TryBeginWrite(out var writing));
            using (writing)
            {
                var batch = mesh.WithWorld(Matrix4x4.CreateTranslation(i * .002f, 0, 0));
                Assert.IsTrue(feature.TryRecordTriangles(writing!, new[] { batch }, Matrix4x4.Identity, true, out var task));
                Assert.IsTrue(task!.Wait(TimeSpan.FromSeconds(10)), "Worker CPU submission timed out.");
                using var submission = task.GetAwaiter().GetResult();
                submission.Complete(writing!);
                Assert.ThrowsExactly<InvalidOperationException>(() => submission.Complete(writing!));
                writing!.Publish();
                if (i == 0)
                    uploads = submission.MeshDiagnostics.GeometryUploads;
                Assert.AreEqual(uploads, submission.MeshDiagnostics.GeometryUploads);
            }

            var pixels = Draw(native, device, c => Assert.IsTrue(((IGpuSurfaceDrawingContext)c).DrawGpuSurface(lease, new(20, 20, 64, 64))));
            Pixel(pixels, 52, 52, 255, 0, 0, 255);
        }

        Assert.IsNull(feature.BackgroundRenderError);
    });
    [TestMethod]
    public void BackgroundCapacityCancellationAndTargetIdentityAreBounded() => Run((native, device) =>
    {
        var feature = (IGpuBackgroundTriangleSurfaceFeature)device;
        using var a = device.CreateGpuSurface(48, 48);
        using var b = device.CreateGpuSurface(64, 64);
        using var c = device.CreateGpuSurface(32, 32);
        Assert.IsTrue(a.TryBeginWrite(out var wa));
        Assert.IsTrue(b.TryBeginWrite(out var wb));
        Assert.IsTrue(c.TryBeginWrite(out var wc));
        using (wa)
        using (wb)
        using (wc)
        {
            var mesh = BackgroundMesh(Vector4.One);
            Assert.IsTrue(feature.TryRecordTriangles(wa!, new[] { mesh }, Matrix4x4.Identity, true, out var ta));
            Assert.IsTrue(feature.TryRecordTriangles(wb!, new[] { mesh }, Matrix4x4.Identity, true, out var tb));
            Assert.IsFalse(feature.TryRecordTriangles(wc!, new[] { mesh }, Matrix4x4.Identity, true, out var busy));
            Assert.IsNull(busy);
            using var sa = ta!.GetAwaiter().GetResult();
            using var sb = tb!.GetAwaiter().GetResult();
            Assert.ThrowsExactly<InvalidOperationException>(() => sa.Complete(wb!));
            // Discard on another CPU thread; cleanup still executes on the shared GL worker.
            Task.Run(sa.Dispose).GetAwaiter().GetResult();
            Assert.ThrowsExactly<ObjectDisposedException>(() => sa.Complete(wa!));
            Assert.IsTrue(feature.TryRecordTriangles(wc!, new[] { mesh }, Matrix4x4.Identity, true, out var tc));
            using var sc = tc!.GetAwaiter().GetResult();
            sc.Complete(wc!);
            wc!.Publish();
        }

        Assert.IsNull(feature.BackgroundRenderError);
    });
    [TestMethod]
    public void BackgroundResizeRetirementAndCloseDrainCpuRecording() => Run((native, device) =>
    {
        var feature = (IGpuBackgroundTriangleSurfaceFeature)device;
        var mesh = BackgroundMesh(new(0, 1, 0, 1));
        for (var i = 0; i < 10; i++)
        {
            using var lease = device.CreateGpuSurface(20 + i * 3, 30 + i * 2);
            Assert.IsTrue(lease.TryBeginWrite(out var writing));
            using (writing)
            {
                Assert.IsTrue(feature.TryRecordTriangles(writing!, new[] { mesh }, Matrix4x4.Identity, true, out var task));
                using var submission = task!.GetAwaiter().GetResult();
                if (i % 2 == 0)
                {
                    submission.Complete(writing!);
                    writing!.Publish();
                }
            }
        }

        var last = device.CreateGpuSurface(64, 64);
        Assert.IsTrue(last.TryBeginWrite(out var pending));
        Assert.IsTrue(feature.TryRecordTriangles(pending!, new[] { mesh }, Matrix4x4.Identity, true, out var recorded));
        device.Dispose();
        using var result = recorded!.GetAwaiter().GetResult();
        Assert.ThrowsExactly<ObjectDisposedException>(() => result.Complete(pending!));
        pending!.Dispose();
        last.Dispose();
    });
}
