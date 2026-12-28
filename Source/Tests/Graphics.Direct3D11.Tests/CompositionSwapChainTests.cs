using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class CompositionSwapChainTests
{
    [TestMethod]
    public void PanelBindingRetainsItsChainAcrossResizeAndUnbindsExactlyOnce()
        => Sta(() =>
        {
            using var form = new Forms.Form(); using var device = new Direct3D11Device();
            var calls = new List<nint>(); nint held = 0;
            void Bind(nint value)
            {
                calls.Add(value); if (held != 0) Marshal.Release(held); held = value;
                if (held != 0) Marshal.AddRef(held); // Simulates the reference retained by SwapChainPanel.
            }
            using var chain = Direct3D11SwapChain.CreateForComposition(device, form.Handle, 64, 48, GpuColorSpace.Srgb, Bind);
            Assert.AreEqual(1, calls.Count); Assert.AreNotEqual((nint)0, held);
            chain.SetCompositionScale(1.5, 2); chain.Resize(96, 96); chain.SetCompositionScale(2, 1.25);
            using var wrong = device.CreateGpuSurface(96, 96, GpuPixelFormat.Rgba16Float, GpuColorSpace.ExtendedLinearSrgb);
            Assert.ThrowsExactly<NotSupportedException>(() => chain.TryPresent(wrong));
            chain.Dispose(); chain.Dispose(); Assert.AreEqual((nint)0, held);
            Assert.AreEqual(2, calls.Count); Assert.AreEqual((nint)0, calls[1]); Assert.IsFalse(device.IsDisposed);
        });
    [TestMethod]
    public void PartialPanelBindingFailureRemovesTheNativeRetainedReference()
        => Sta(() =>
        {
            using var form = new Forms.Form(); using var device = new Direct3D11Device();
            nint held = 0; var unbound = 0;
            void Bind(nint value)
            {
                if (value == 0) { unbound++; if (held != 0) Marshal.Release(held); held = 0; }
                else { held = value; Marshal.AddRef(held); throw new InvalidOperationException("injected panel failure"); }
            }
            Assert.ThrowsExactly<InvalidOperationException>(() => Direct3D11SwapChain.CreateForComposition(device, form.Handle, 64, 48, GpuColorSpace.Srgb, Bind));
            Assert.AreEqual((nint)0, held); Assert.AreEqual(1, unbound); Assert.IsFalse(device.IsDisposed);
        });
    [TestMethod]
    public void CompositionScaleUsesIndependentInverseAxesAndRejectsInvalidNumbers()
    {
        var matrix = Direct3D11SwapChain.CompositionScale(1.5, 2);
        Assert.AreEqual(2f / 3, matrix.M11); Assert.AreEqual(.5f, matrix.M22);
        Assert.AreEqual(0f, matrix.M12); Assert.AreEqual(0f, matrix.M21); Assert.AreEqual(0f, matrix.M31); Assert.AreEqual(0f, matrix.M32);
        foreach (var value in new[] { 0, -1, double.NaN, double.PositiveInfinity, double.Epsilon, double.MaxValue })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Direct3D11SwapChain.CompositionScale(value, 1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Direct3D11SwapChain.CompositionScale(1, value));
        }
    }
    [TestMethod]
    public void FloatTexturesCannotReplaceExplicitHdrDisplayNegotiation()
    {
        Direct3D11SwapChain.RequireHdrOutput(1, 10, 12, 1000);
        Assert.ThrowsExactly<NotSupportedException>(() => Direct3D11SwapChain.RequireHdrOutput(0, 10, 12, 1000));
        Assert.ThrowsExactly<NotSupportedException>(() => Direct3D11SwapChain.RequireHdrOutput(1, 8, 12, 1000));
        Assert.ThrowsExactly<NotSupportedException>(() => Direct3D11SwapChain.RequireHdrOutput(1, 16, 1, 1000));
        foreach (var value in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            Assert.ThrowsExactly<NotSupportedException>(() => Direct3D11SwapChain.RequireHdrOutput(1, 10, 12, value));
    }
    private static void Sta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception failure) { error = failure; } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
