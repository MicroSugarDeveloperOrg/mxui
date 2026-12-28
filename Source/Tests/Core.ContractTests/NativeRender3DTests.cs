using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class NativeRender3DTests
{
    [TestMethod, DataRow(ModifierKeys.Cmd), DataRow(ModifierKeys.Ctrl)]
    public void CameraInputLeavesUnclaimedEventsIntact(ModifierKeys primary)
    {
        using var view = new Viewport3D();
        var orbit = new Orbit();
        var presses = 0;
        var wheels = 0;
        view.PointerPressed += (_, _) => presses++;
        view.PointerWheelChanged += (_, _) => wheels++;
        PointerEventArgs Input(PointerPhase phase, MouseButton button = MouseButton.Left) =>
            new(phase, PointerDeviceType.Mouse) { X = 12, Y = 17, DeltaY = 3, Button = button, Modifiers = primary };
        view.OnPointerPressed(Input(PointerPhase.Pressed));
        view.ViewportInteractions.Add(orbit);
        view.OnPointerPressed(Input(PointerPhase.Pressed));
        view.OnPointerReleased(Input(PointerPhase.Released, MouseButton.Right));
        view.OnPointerMoved(Input(PointerPhase.Moved));
        view.OnPointerReleased(Input(PointerPhase.Released));
        view.OnPointerWheelChanged(Input(PointerPhase.WheelChanged));
        Assert.AreEqual(1, presses);
        Assert.AreEqual(1, orbit.Moves);
        Assert.AreEqual(1, orbit.Ends);
        Assert.AreEqual(1, orbit.Wheels);
        Assert.AreEqual(0, wheels);
        view.OnPointerPressed(Input(PointerPhase.Pressed));
        view.ViewportInteractions.Clear();
        Assert.AreEqual(1, orbit.Cancels);
        view.OnPointerWheelChanged(Input(PointerPhase.WheelChanged));
        Assert.AreEqual(1, wheels);
        view.ViewportInteractions.Add(orbit);
        view.OnPointerPressed(Input(PointerPhase.Pressed));
        view.OnPointerCancelled();
        Assert.AreEqual(2, orbit.Cancels);
        view.ViewportInteractions.Reset();
        Assert.AreEqual(0, view.ViewportInteractions.Count);
    }
}
