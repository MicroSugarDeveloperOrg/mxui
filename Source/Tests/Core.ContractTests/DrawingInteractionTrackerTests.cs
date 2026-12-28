using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Headless;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Drag, pinch and touchpad input that moves other elements.</summary>
[TestClass]
public sealed class DrawingInteractionTrackerTests
{
    [TestMethod]
    public void AReleasedValueSlidesStopsAtTheLimitAndSpringsBack()
    {
        var free = InteractionTrajectory.Release(0, 800, -1000, 1000, 8, overpan: false);
        Assert.AreEqual(800 / 8d, free.End, 1);
        var stopped = InteractionTrajectory.Release(0, 800, 0, 50, 8, overpan: false);
        Assert.AreEqual(50, stopped.End, 1e-6);
        var sprung = InteractionTrajectory.Release(0, 800, 0, 50, 8, overpan: true);
        Assert.AreEqual(50, sprung.End);
        var highest = Enumerable.Range(0, 400).Max(step => sprung.At(step * sprung.Duration / 400).Position);
        Assert.IsTrue(highest > 51, $"{highest}");
        // The speed is continuous where friction hands over to the spring.
        for (var time = 0d; time < sprung.Duration; time += .002)
            Assert.AreEqual(sprung.At(time).Position, sprung.At(time + .002).Position, 2, $"{time}");
    }

    [TestMethod]
    public void OverpanCanBeTakenHoldOfWithoutAJump()
    {
        foreach (var shown in new[] { -40d, 0, 30, 100, 160 })
            Assert.AreEqual(shown, InteractionOverpan.Show(InteractionOverpan.Grab(shown, 0, 100, 300), 0, 100, 300), 1e-9);
        Assert.IsTrue(InteractionOverpan.Show(200, 0, 100, 300) is > 100 and < 200);
    }

    [TestMethod]
    public void ACurveIsStraightBetweenItsPoints()
    {
        var curve = new DrawingInteractionCurve((0, 0), (200, 1), (300, .5));
        Assert.AreEqual(0, curve.Evaluate(-10)); Assert.AreEqual(.25, curve.Evaluate(50)); Assert.AreEqual(.75, curve.Evaluate(250)); Assert.AreEqual(.5, curve.Evaluate(900));
        Assert.AreEqual(-40, DrawingInteractionCurve.Linear(-.5, 10).Evaluate(100));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingInteractionCurve((1, 0), (1, 1)));
    }

    [TestMethod]
    public void ADragMovesTheBoundElementAndTheReleaseRestsOnASnapPoint()
    {
        using var scene = new DrawingScene();
        var target = new DrawingBorder { Width = 50, Height = 50 };
        var source = new DrawingGrid { Background = new Media.SolidColorBrush(Media.Colors.Transparent), Width = 300, Height = 300 };
        source.Children.Add(target); scene.Children.Add(source);
        using var host = new HeadlessSceneHost(scene, new Size(300, 300));
        using var tracker = new DrawingInteractionTracker(source) { MaxPosition = new Point(0, 400), SnapPoints = [new(0, 0), new(0, 200), new(0, 400)] };
        var states = new List<DrawingInteractionState>(); tracker.StateChanged += (_, _) => states.Add(tracker.State);
        using var binding = tracker.Bind(DrawingInteractionValue.PositionY, target, CompositionVisual.OffsetYProperty, DrawingInteractionCurve.Linear(-1));

        host.TouchDown(new Point(150, 250), 1); host.RunFrame(); host.TouchMove(new Point(150, 200), 1);
        Assert.AreEqual(0, tracker.Position.Y, "no axis is taken by default");
        host.TouchUp(new Point(150, 200), 1);

        tracker.Axes = DrawingInteractionAxes.Y;
        host.TouchDown(new Point(150, 250), 1);
        for (var step = 1; step <= 7; step++) { host.RunFrame(); host.TouchMove(new Point(150, 250 - 20 * step), 1); }
        Assert.IsTrue(tracker.Position.Y > 130, $"{tracker.Position.Y}");
        Assert.AreEqual(-tracker.Position.Y, DrawingComposition.GetElementVisual(target).OffsetY, 1e-9);
        Assert.AreEqual(DrawingInteractionState.Interacting, tracker.State);
        host.TouchUp(new Point(150, 110), 1);
        Assert.AreEqual(DrawingInteractionState.Inertia, tracker.State);
        for (var frame = 0; frame < 400 && tracker.State != DrawingInteractionState.Idle; frame++) { host.RunFrame(); }
        Assert.AreEqual(DrawingInteractionState.Idle, tracker.State);
        CollectionAssert.Contains(new[] { 200d, 400d }, tracker.Position.Y);
        CollectionAssert.AreEqual(new[] { DrawingInteractionState.Interacting, DrawingInteractionState.Inertia, DrawingInteractionState.Idle }, states);

        tracker.MoveTo(new Point(0, 900));
        Assert.AreEqual(400, tracker.Position.Y);
        binding.Dispose(); tracker.MoveTo(default);
        Assert.AreEqual(-400, DrawingComposition.GetElementVisual(target).OffsetY, "an ended binding leaves the element alone");
    }

    [TestMethod]
    public void ScalingKeepsThePointUnderTheFingersInPlace()
    {
        using var source = new DrawingBorder();
        using var tracker = new DrawingInteractionTracker(source) { MinPosition = new Point(-1000, -1000), MaxPosition = new Point(1000, 1000), MaxScale = 4 };
        tracker.ScaleTo(2, new Point(100, 40));
        Assert.AreEqual(new Point(100, 40), tracker.Position); Assert.AreEqual(2, tracker.Scale);
        tracker.ScaleTo(99, new Point(100, 40));
        Assert.AreEqual(4, tracker.Scale);
        tracker.MaxScale = 1;
        Assert.AreEqual(1, tracker.Scale);
    }
}
