using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.WinForms.Rendering.ThreeD;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.Native3D.Tests;

[TestClass]
public sealed class WglViewportTests
{
    [TestMethod]
    public void HardwareViewportDrawsResizesClearsAndRecreatesWithoutReadback()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new Forms.Form { ShowInTaskbar = false, StartPosition = Forms.FormStartPosition.Manual, Location = new(-32000, -32000), ClientSize = new(240, 180) };
                for (var mount = 0; mount < 2; mount++)
                {
                    using var host = new WinFormsGlSurfaceHost();
                    using var renderer = new NativeRender3DRenderer();
                    using var controller = new RenderSurfaceController(host) { Renderer = renderer };
                    var control = ((PlatformView<Forms.Control>)host.PlatformView).View!;
                    control.Dock = Forms.DockStyle.Fill; form.Controls.Add(control); form.Show();
                    Paint();
                    Assert.IsTrue(renderer.Diagnostics.SubmittedFrames > 0);
                    for (var i = 0; i < 8; i++)
                    {
                        form.ClientSize = new(240 + i * 2, 180 + i);
                        renderer.Content = new Cube3DContent(Matrix4x4.CreateRotationY(i * .1f));
                        controller.InvalidateVisual(); Paint();
                    }
                    renderer.Content = null; controller.InvalidateVisual(); Paint();
                    controller.Renderer = null; Paint();
                    form.Controls.Remove(control);
                    void Paint()
                    {
                        control.Invalidate(); control.Update(); Forms.Application.DoEvents();
                        if (host.RenderError is NotSupportedException missing) Assert.Inconclusive(missing.Message);
                        if (host.RenderError is { } error) throw new InvalidOperationException("Native WGL rendering failed.", error);
                        if (controller.LastError is { } submissionError) throw submissionError;
                    }
                }
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "Native viewport smoke timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}