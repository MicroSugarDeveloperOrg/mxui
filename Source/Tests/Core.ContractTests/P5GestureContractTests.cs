using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P5 gestures: DrawingGestures attached recognizers raising the standard gesture events.</summary>
[TestClass]
public class P5GestureContractTests
{
    private static (DrawingScene Scene, DrawingButton Target) Build()
    {
        var scene = new DrawingScene(); var target = new DrawingButton { Width = 200, Height = 200, Content = "g" };
        scene.Children.Add(target); scene.Measure(300, 300); scene.Arrange(new Rect(0, 0, 300, 300));
        target.Measure(200, 200); target.Arrange(new Rect(0, 0, 200, 200)); scene.OnLoaded();
        return (scene, target);
    }
    private static PointerEventArgs Mouse(PointerPhase phase, double x, double y) => new(phase, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left };
    private static PointerEventArgs Touch(PointerPhase phase, int id, double x, double y) => new(phase, PointerDeviceType.Touch) { X = x, Y = y, PointerId = id };

    [TestMethod]
    public void ConvertedGesturesCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" DrawingGestures.Pinch="True" DrawingGestures.SwipeAxes="Horizontal" DrawingGestures.SwipeThreshold="20"
              DrawingGestures.SwipeMouseEnabled="True" DrawingGestures.Pull="BottomToTop" DrawingGestures.Scroll="True" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void SwipePullAndScrollFollowOnePointer()
    {
        var (scene, target) = Build();
        using (scene)
        {
            DrawingGestures.SetSwipeAxes(target, SwipeAxes.Horizontal); DrawingGestures.SetSwipeThreshold(target, 20); DrawingGestures.SetSwipeMouseEnabled(target, true);
            DrawingGestures.SetPull(target, PullDirection.LeftToRight); DrawingGestures.SetScroll(target, true);
            var log = new List<string>();
            target.SwipeGesture += (_, e) => log.Add("swipe " + e.SwipeDirection);
            target.SwipeGestureEnded += (_, _) => log.Add("swipe-end");
            target.PullGesture += (_, e) => log.Add("pull " + e.Delta.X);
            target.PullGestureEnded += (_, _) => log.Add("pull-end");
            target.ScrollGesture += (_, e) => log.Add("scroll " + e.Delta.X);
            target.ScrollGestureEnded += (_, _) => log.Add("scroll-end");

            scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 50, 50));
            scene.OnPointerMoved(Mouse(PointerPhase.Moved, 60, 50));   // past the start distance, below the swipe threshold
            scene.OnPointerMoved(Mouse(PointerPhase.Moved, 80, 50));   // past the swipe threshold
            scene.OnPointerReleased(Mouse(PointerPhase.Released, 80, 50));

            CollectionAssert.Contains(log, "scroll -10", "Scroll deltas oppose the pointer movement.");
            CollectionAssert.Contains(log, "pull 10");
            CollectionAssert.Contains(log, "swipe Right");
            Assert.IsTrue(log.IndexOf("swipe Right") > log.IndexOf("pull 10"), "No swipe below the 20 px threshold (the first move was 10 px).");
            CollectionAssert.Contains(log, "pull 30");
            CollectionAssert.Contains(log, "swipe-end"); CollectionAssert.Contains(log, "pull-end"); CollectionAssert.Contains(log, "scroll-end");
        }
    }

    [TestMethod]
    public void PinchReportsCumulativeScale()
    {
        var (scene, target) = Build();
        using (scene)
        {
            DrawingGestures.SetPinch(target, true);
            var scales = new List<double>(); var ended = 0;
            target.Pinch += (_, e) => scales.Add(e.Scale);
            target.PinchEnded += (_, _) => ended++;
            scene.OnPointerPressed(Touch(PointerPhase.Pressed, 1, 50, 100));
            scene.OnPointerPressed(Touch(PointerPhase.Pressed, 2, 150, 100));
            scene.OnPointerMoved(Touch(PointerPhase.Moved, 2, 250, 100));
            Assert.IsTrue(scales.Count > 0, "Moving one of two contacts pinches.");
            Assert.AreEqual(2d, scales[^1], 0.01, "Distance 100 -> 200 doubles the scale.");
            scene.OnPointerReleased(Touch(PointerPhase.Released, 2, 250, 100));
            scene.OnPointerReleased(Touch(PointerPhase.Released, 1, 50, 100));
            Assert.AreEqual(1, ended);
        }
    }
}
