using System.Numerics;
using System.Reflection;
using MicroSugar.Mxui.Graphics.Tests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.WinForms.Rendering.ThreeD;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.Native3D.Tests;

[TestClass]
public sealed class WinFormsDirect3D11ViewportTests
{
    /// <summary>The native D3D11 viewport must draw the submitted content with its material colour,
    /// like the WGL, WinUI and session paths, not a fixed vertex-colour demonstration cube.</summary>
    [TestMethod]
    public void NativeViewportDrawsSubmittedMeshWithMaterialColour()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var device = new Direct3D11Device();
                using var form = new Forms.Form { ShowInTaskbar = false, StartPosition = Forms.FormStartPosition.Manual, Location = new(-32000, -32000), ClientSize = new(160, 160) };
                using var host = new WinFormsDirect3D11SurfaceHost(device);
                using var renderer = new NativeRender3DRenderer
                {
                    // The cube's -Z face faces the camera after half a turn; its vertex colour is red.
                    Content = new Scene3DContent([Mesh3DContent.CreateCube(Matrix4x4.CreateRotationY(MathF.PI), color: new Vector4(1, 0, 0, 1), ambient: 1)])
                };
                using var controller = new RenderSurfaceController(host) { Renderer = renderer };
                var control = ((PlatformView<Forms.Control>)host.PlatformView).View!;
                control.Dock = Forms.DockStyle.Fill; form.Controls.Add(control); form.Show();
                control.Invalidate(); control.Update(); Forms.Application.DoEvents();
                if (host.RenderError is { } error) throw new InvalidOperationException("Native D3D11 rendering failed.", error);
                if (controller.LastError is { } submissionError) throw submissionError;
                Assert.IsTrue(renderer.Diagnostics.SubmittedFrames > 0);
                Assert.IsTrue(host.MeshDiagnostics.GeometryUploads > 0, "The submitted mesh was not uploaded.");
                // TEST ONLY: read the host's native target on the shared device.
                var lease = (IGpuSurfaceLease)typeof(WinFormsDirect3D11SurfaceHost)
                    .GetField("_nativeSurface", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
                var pixels = GpuPixelProbe.Read(device, lease);
                var width = lease.Descriptor.PixelWidth; var center = ((lease.Descriptor.PixelHeight / 2) * width + width / 2) * 4;
                byte blue = pixels[center], green = pixels[center + 1], red = pixels[center + 2];
                Assert.IsTrue(red > 200 && green < 40 && blue < 40, $"Centre pixel is ({red},{green},{blue}); expected the red material.");
                form.Controls.Remove(control);
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "Native viewport smoke timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
