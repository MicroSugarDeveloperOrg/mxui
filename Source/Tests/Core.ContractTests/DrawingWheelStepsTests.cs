using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>One wheel notch is 120 on every platform; a touchpad reports distances.</summary>
[TestClass]
public class DrawingWheelStepsTests
{
    private static PointerEventArgs Wheel(double delta, bool precise = false, double x = 10, double y = 10)
        => new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = x, Y = y, DeltaY = delta, IsPreciseWheel = precise };

    private static int[] Steps(bool precise, params double[] deltas)
    { var steps = new DrawingWheelSteps(); return deltas.Select(delta => steps.Add(Wheel(delta, precise))).ToArray(); }

    [TestMethod]
    public void ANotchIsOneStep()
    {
        CollectionAssert.AreEqual(new[] { 1, -1, 2 }, Steps(false, 120, -120, 240));
        CollectionAssert.AreEqual(new[] { 1 }, Steps(false, 40), "One line of a macOS wheel click.");
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 0, 0, 0, 0, 1 }, Steps(false, 15, 15, 15, 15, 15, 15, 15, 15), "A high-resolution wheel.");
    }

    [TestMethod]
    public void ATouchpadStepsAfterTheDistanceOfANotch()
    {
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 1 }, Steps(true, 50, 50, 50, 50));
        CollectionAssert.AreEqual(new[] { 1, 1, -1 }, Steps(true, 100, 100, -100), "A notch of a mouse wheel in a browser.");
        CollectionAssert.AreEqual(new[] { 0, 0, -1 }, Steps(true, 90, -60, -60), "Turning round starts again.");
        CollectionAssert.AreEqual(new[] { 0, 0, 0 }, Steps(true, 0, double.NaN, double.PositiveInfinity));
    }

    [TestMethod]
    public void ANumberBoxDoesNotRunAwayUnderATouchpad()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null); var box = new DrawingNumericUpDown { Value = 10, IsWheelEnabled = true, Width = 120, Height = 32 };
        scene.Content = box; scene.Arrange(new Rect(0, 0, 200, 100)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        var center = new Point(box.LayoutRect.X + 20, box.LayoutRect.Y + box.LayoutRect.Height / 2);
        for (var i = 0; i < 24; i++) { var input = Wheel(5, true, center.X, center.Y); scene.OnPointerWheelChanged(input); Assert.IsTrue(input.Handled, "The page behind must not scroll meanwhile."); }
        Assert.AreEqual(11m, box.Value);
        scene.OnPointerWheelChanged(Wheel(120, false, center.X, center.Y)); Assert.AreEqual(12m, box.Value);
    }

    [TestMethod]
    public void AnElementReceivesTheKindOfWheel()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null); var button = new DrawingButton { Width = 80, Height = 30 }; scene.Content = button;
        scene.Arrange(new Rect(0, 0, 200, 100)); scene.OnLoaded(); var kinds = new List<bool>();
        button.PointerWheelChanged += (_, e) => kinds.Add(e.IsPreciseWheel);
        var at = new Point(button.LayoutRect.X + 5, button.LayoutRect.Y + 5);
        scene.OnPointerWheelChanged(Wheel(7, true, at.X, at.Y)); scene.OnPointerWheelChanged(Wheel(120, false, at.X, at.Y));
        CollectionAssert.AreEqual(new[] { true, false }, kinds);
    }
}
