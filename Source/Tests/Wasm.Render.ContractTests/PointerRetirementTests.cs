using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Wasm.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering.Tests;

[TestClass]
public sealed class PointerRetirementTests
{
    [TestInitialize]
    public void Reset() => RenderInterop.Reset();

    [TestMethod]
    public void ReleaseCommandCanSynchronouslyDestroyItsOwnSurface()
    {
        var input = new WasmSurfaceInput(null!);
        var target = new PointerTarget { Released = () => { input.Dispose(); RenderInterop.SurfaceReleased = true; } };
        input.BindInput(target, _ => { }, _ => { });
        RenderInterop.Send("pointerdown");
        RenderInterop.Send("pointerup");
        Assert.AreEqual(1, target.ReleaseCount);
        Assert.AreEqual(1, RenderInterop.CaptureReleases, "Binding disposal releases capture before the surface dies.");
    }

    [TestMethod]
    public void CancellationCanSynchronouslyDestroyItsOwnSurface()
    {
        var input = new WasmSurfaceInput(null!);
        var target = new PointerTarget { Cancelled = () => { input.Dispose(); RenderInterop.SurfaceReleased = true; } };
        input.BindInput(target, _ => { }, _ => { });
        RenderInterop.Send("pointerdown");
        input.ReleasePointer();
        Assert.AreEqual(1, target.CancelCount);
        Assert.AreEqual(1, RenderInterop.CaptureReleases);
    }

    [TestMethod]
    public void LiveReleaseStillCleansUpTheBindingWhenTheCommandThrows()
    {
        var input = new WasmSurfaceInput(null!);
        var throwing = true;
        var target = new PointerTarget { Released = () => { if (throwing) throw new InvalidOperationException("command"); } };
        input.BindInput(target, _ => { }, _ => { });
        RenderInterop.Send("pointerdown");
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => RenderInterop.Send("pointerup"));
        Assert.AreEqual("command", error.Message);
        // render.js releases browser capture after every pointerup, also when this callback throws;
        // the binding itself must not stay pressed.
        Assert.AreEqual(0, RenderInterop.CaptureReleases);
        RenderInterop.Send("pointerup");
        Assert.AreEqual(1, target.ReleaseCount, "The failed release already ended the press.");
        throwing = false;
        RenderInterop.Send("pointerdown");
        RenderInterop.Send("pointerup");
        Assert.AreEqual(2, target.ReleaseCount, "The next press and release are delivered normally.");
        input.Dispose();
    }

    [TestMethod]
    public void BrowserPanCancellationRetiresThePressedTouchAndNeverClicksOnItsLateRelease()
    {
        using var input = new WasmSurfaceInput(null!); var target = new PointerTarget();
        input.BindInput(target, _ => { }, _ => { });
        RenderInterop.Send("pointerdown", "touch", 7);
        RenderInterop.Send("pointercancel", "touch", 9);
        RenderInterop.Send("pointerup", "touch", 9);
        Assert.AreEqual(0, target.CancelCount); Assert.AreEqual(0, target.ReleaseCount);
        RenderInterop.Send("pointercancel", "touch", 7);
        Assert.AreEqual(1, target.CancelCount);
        Assert.AreEqual(7, target.LastCancelled!.PointerId); Assert.AreEqual(PointerDeviceType.Touch, target.LastCancelled.Device);
        RenderInterop.Send("pointerup", "touch", 7); Assert.AreEqual(0, target.ReleaseCount);
        RenderInterop.Send("pointerdown", "touch", 11); RenderInterop.Send("pointerup", "touch", 11);
        Assert.AreEqual(1, target.ReleaseCount, "A later tap still completes normally.");
    }

    [TestMethod]
    public void BlurCancellationUsesThePressIdentityRatherThanTheLastInteropPayload()
    {
        using var input = new WasmSurfaceInput(null!); var target = new PointerTarget();
        input.BindInput(target, _ => { }, _ => { }); RenderInterop.Send("focus");
        RenderInterop.Send("pointerdown", "touch", 42); RenderInterop.Send("blur");
        Assert.AreEqual(42, target.LastCancelled!.PointerId); Assert.AreEqual(PointerDeviceType.Touch, target.LastCancelled.Device);
    }

    private sealed class PointerTarget : IPointerTarget
    {
        internal Action? Released, Cancelled;
        internal int ReleaseCount, CancelCount;
        internal PointerEventArgs? LastCancelled;
        public event EventHandler<PointerEventArgs>? PointerPressed { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerMoved { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerReleased { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerEntered { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerExited { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerWheelChanged { add { } remove { } }
        public void OnPointerPressed(PointerEventArgs? e = null) { }
        public void OnPointerMoved(PointerEventArgs? e = null) { }
        public void OnPointerReleased(PointerEventArgs? e = null) { ReleaseCount++; Released?.Invoke(); }
        public void OnPointerEntered(PointerEventArgs? e = null) { }
        public void OnPointerExited(PointerEventArgs? e = null) { }
        public void OnPointerWheelChanged(PointerEventArgs? e = null) { }
        public void OnPointerCancelled(PointerEventArgs? e = null) { LastCancelled = e; CancelCount++; Cancelled?.Invoke(); }
    }
}
