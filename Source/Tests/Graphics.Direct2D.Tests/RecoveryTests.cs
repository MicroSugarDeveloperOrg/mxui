using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class RecoveryTests
{
    [TestMethod]
    public void OwnedHardwareResetReleasesOldLeasesAndRetainsAdapterWithoutReadback()
    {
        using var drawing = new Direct2DGpuDrawingBackend((_, _) => { });
        var old = (Direct3D11Device)drawing.GraphicsDevice;
        var adapter = old.AdapterIdentity;
        using var lease = drawing.CreateGpuSurface(32, 32);
        Assert.IsTrue(lease.IsValid);
        Assert.IsTrue(drawing.RequestRecovery());
        var next = (Direct3D11Device)drawing.GraphicsDevice;
        Assert.AreNotEqual(old.DeviceId, next.DeviceId);
        Assert.AreEqual(adapter, next.AdapterIdentity);
        Assert.IsTrue(old.IsDisposed); Assert.IsFalse(lease.IsValid);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 2);
        using (var session = drawing.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            session.Context.FillRectangle(new Rect(0, 0, 32, 32), MicroSugar.Mxui.Media.Colors.Blue);
        Assert.AreEqual(1L, drawing.SubmittedFrames);
    }

    [TestMethod]
    public void BorrowedDeviceIsNeverReplacedOrDisposedAndActiveFramesCannotBeReset()
    {
        using var device = new Direct3D11Device();
        using var drawing = new Direct2DGpuDrawingBackend((_, _) => { }, device);
        Assert.IsTrue(drawing.RequestRecovery()); Assert.AreSame(device, drawing.GraphicsDevice);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using (drawing.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            Assert.ThrowsExactly<InvalidOperationException>(() => drawing.RequestRecovery());
        device.Dispose();
        Assert.IsFalse(drawing.RequestRecovery()); Assert.AreSame(device, drawing.GraphicsDevice);
    }
}
