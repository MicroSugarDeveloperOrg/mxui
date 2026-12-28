using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>A scene with a background is hit in its empty space, so pointer events can target the scene itself.</summary>
[TestClass]
public sealed class DrawingScenePointerRoutingTests
{
    [TestMethod]
    [DataRow(PointerDeviceType.Mouse)] [DataRow(PointerDeviceType.Touch)]
    public void PointerEventsOnTheEmptySpaceOfASceneAreRoutedOnce(PointerDeviceType device)
    {
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var button = new DrawingButton { Width = 40, Height = 20 };
        scene.Children.Add(button);
        scene.Measure(200, 100); scene.Arrange(new Rect(0, 0, 200, 100)); scene.OnLoaded();
        var log = new List<string>();
        foreach (var (name, routed) in new[] { ("pressed", DrawingInputRoutedEvents.PointerPressed), ("moved", DrawingInputRoutedEvents.PointerMoved),
            ("released", DrawingInputRoutedEvents.PointerReleased), ("wheel", DrawingInputRoutedEvents.PointerWheelChanged), ("cancelled", DrawingInputRoutedEvents.PointerCancelled) })
            DrawingTree.AddHandler(scene, routed, (_, args) => { Assert.AreSame(scene, args.OriginalSource); log.Add(name); });
        PointerEventArgs At(PointerPhase phase, int id = 1) => new(phase, device) { X = 150, Y = 80, PointerId = id, Button = MouseButton.Left };
        Assert.AreSame(scene, scene.HitTest(new Point(150, 80)));

        scene.OnPointerMoved(At(PointerPhase.Moved)); scene.OnPointerPressed(At(PointerPhase.Pressed));
        scene.OnPointerMoved(At(PointerPhase.Moved)); scene.OnPointerReleased(At(PointerPhase.Released));
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, device) { X = 150, Y = 80, DeltaY = 120 });
        scene.OnPointerPressed(At(PointerPhase.Pressed, 2)); scene.OnPointerCancelled(At(PointerPhase.Cancelled, 2));

        Assert.AreEqual("moved pressed moved released wheel pressed cancelled", string.Join(' ', log.Where((name, i) => name != "moved" || i < 3)));
        Assert.IsNull(scene.FocusedElement, "A click beside the controls does not move the focus.");
    }

    [TestMethod]
    public void ASceneWithoutABackgroundIsStillNotATarget()
    {
        using var scene = new DrawingScene(null);
        scene.Measure(200, 100); scene.Arrange(new Rect(0, 0, 200, 100)); scene.OnLoaded();
        var moved = 0; DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerMoved, (_, _) => moved++);
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 150, Y = 80 });
        Assert.AreEqual(0, moved);
    }

    [TestMethod]
    [DataRow(double.PositiveInfinity, double.PositiveInfinity)] [DataRow(800d, double.PositiveInfinity)] [DataRow(double.PositiveInfinity, 600d)] [DataRow(800d, 600d)]
    public void ADrawingViewKeepsItsOwnSizeInAnUnboundedLayout(double width, double height)
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null); scene.Children.Add(new DrawingPanel { Width = 90, Height = 30 });
        using var view = new global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView(scene) { Width = 420, Height = 40 };
        view.Measure(width, height);
        Assert.AreEqual(new Size(420, 40), view.DesiredSize);
        using var other = new DrawingScene(null) { Content = new DrawingPanel { Width = 90, Height = 30 } };
        using var half = new global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView(other) { Width = 420 };
        half.Measure(width, double.PositiveInfinity);
        Assert.AreEqual(new Size(420, 30), half.DesiredSize);
    }
}
