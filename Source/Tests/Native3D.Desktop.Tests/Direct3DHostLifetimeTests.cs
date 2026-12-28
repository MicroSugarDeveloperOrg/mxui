using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.WinForms.Rendering.ThreeD;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.Native3D.Tests;

[TestClass]
public sealed class Direct3DHostLifetimeTests
{
    [TestMethod]
    public void NativeGlParentDisposalRetiresTheOwningHost()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var host = new WinFormsGlSurfaceHost();
                using (var parent = new Forms.Form()) parent.Controls.Add((Forms.Control)host.PlatformView.View!);
                Assert.IsFalse(host.IsAvailable);
                Assert.ThrowsExactly<ObjectDisposedException>(() => host.GetFeature<INativeRender3DFeature>());
                host.Dispose(); // Explicit cleanup after parent disposal must remain idempotent.
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [TestMethod]
    public void NativeParentDisposalReleasesOwnedDeviceButNotBorrowedDevice()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var ownedHost = new WinFormsDirect3D11SurfaceHost();
                var ownedDevice = ownedHost.GraphicsDevice;
                using (var parent = new Forms.Form()) parent.Controls.Add((Forms.Control)ownedHost.PlatformView.View!);
                Assert.IsTrue(ownedDevice.IsDisposed);
                using var shared = new Direct3D11Device(); using var borrowedHost = new WinFormsDirect3D11SurfaceHost(shared);
                using (var parent = new Forms.Form()) parent.Controls.Add((Forms.Control)borrowedHost.PlatformView.View!);
                Assert.IsFalse(shared.IsDisposed);
                using var texture = shared.CreateGpuSurface(4, 4); Assert.IsTrue(texture.IsValid);
                Assert.ThrowsExactly<ObjectDisposedException>(() => borrowedHost.GetFeature<IRenderSurfaceGpuFeature>());
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
