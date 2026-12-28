using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WindowMultiSurfaceCompositionTests
{
    [TestMethod]
    public void SurfaceRegistrationKeepsGpuModeUntilTheLastOwnerIsRemoved() => Sta(() =>
    {
        using var window = new BufferedForm { FormBorderStyle = FormBorderStyle.None, ClientSize = new(480, 320) };
        using var title = new Control { Bounds = new(0, 0, 480, 48) };
        using var body = new Control { Bounds = new(0, 48, 480, 272) };
        window.Controls.Add(title); window.Controls.Add(body); window.SetPerPixelAlpha(true, 1);
        var host = (IWinFormsWindowAlphaHost)window;
        host.RegisterSurface(title, true); host.RegisterSurface(body, true);
        var target = host.GetCompositionWindow(title);
        Assert.AreEqual(target, host.GetCompositionWindow(body));
        Assert.AreEqual(48, host.GetSurfacePlacement(body).Bounds.Y);
        using var software = new Control();
        Assert.ThrowsExactly<NotSupportedException>(() => host.RegisterSurface(software, false));
        host.UnregisterSurface(title); Assert.IsTrue(host.UsesGpuComposition);
        Assert.AreEqual(target, host.GetCompositionWindow(body));
        host.UnregisterSurface(body); Assert.IsFalse(host.UsesGpuComposition);
    });

    [TestMethod]
    public void IndependentHardwareDevicesShareOneCompositionTargetAndReleaseLayersIndependently() => Sta(() =>
    {
        using var window = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new(480, 320) };
        Direct3D11Device first, second;
        try { first = new(); try { second = new(); } catch { first.Dispose(); throw; } }
        catch (NotSupportedException error) { Assert.Inconclusive("Hardware D3D11 unavailable: " + error.Message); return; }
        using (first) using (second)
        {
            using var top = new Direct3D11SwapChain(first, window.Handle, 480, 48, true);
            using var body = new Direct3D11SwapChain(second, window.Handle, 480, 272, true);
            top.SetCompositionLayout(new Rect(0, 0, 480, 48), new Rect(0, 0, 480, 48), 1);
            body.SetCompositionLayout(new Rect(0, 48, 480, 272), new Rect(0, 48, 480, 272), 0);
            top.SetOpacity(.7); body.SetOpacity(.7);
            top.Dispose(); // Another owner must retain the native target and group effect.
            body.SetCompositionLayout(new Rect(-10, 48, 480, 272), new Rect(0, 48, 470, 272), 2);
            body.SetOpacity(.5); body.Dispose();
            using var replacement = new Direct3D11SwapChain(first, window.Handle, 480, 320, true);
            replacement.SetCompositionLayout(new Rect(0, 0, 480, 320), new Rect(0, 0, 480, 320), 0);
        }
    });
    private static void Sta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { test(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Hidden composition check timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
