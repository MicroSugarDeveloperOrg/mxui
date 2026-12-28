using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML RefreshContainer / RefreshVisualizer: pull gesture, threshold, deferral.</summary>
[TestClass]
public class DrawingRefreshContainerContractTests
{
    private static PointerEventArgs Touch(PointerPhase phase, double y) => new(phase, PointerDeviceType.Touch) { X = 100, Y = y, PointerId = 1 };
    private static PointerEventArgs Mouse(PointerPhase phase, double y) => new(phase, PointerDeviceType.Mouse) { X = 100, Y = y, Button = MouseButton.Left };

    private static (DrawingScene Scene, DrawingRefreshContainer Container, IDisposable Theme) Build()
    {
        var scene = new DrawingScene { IsReducedMotionPreferred = true };
        var theme = AntDesignStyles.Attach(scene);
        var container = new DrawingRefreshContainer { Content = new DrawingBorder { Background = MicroSugar.Mxui.Media.Brushes.White } };
        scene.Children.Add(container); scene.Arrange(new Rect(0, 0, 300, 400)); scene.OnLoaded(); container.Arrange(new Rect(0, 0, 300, 400)); container.UpdateLayout();
        return (scene, container, theme);
    }

    [TestMethod]
    public void PullingPastTheThresholdRefreshesUntilTheDeferralCompletes()
    {
        var (scene, container, theme) = Build();
        using (scene) using (theme)
        {
            var visualizer = container.EffectiveVisualizer;
            Assert.IsNotNull(visualizer, "The template's PART_RefreshVisualizer is used.");
            RefreshCompletionDeferral? deferral = null; var requests = 0;
            container.RefreshRequested += (_, e) => { requests++; deferral = e.GetDeferral(); };

            scene.OnPointerPressed(Touch(PointerPhase.Pressed, 50));
            scene.OnPointerMoved(Touch(PointerPhase.Moved, 80));
            Assert.AreEqual(RefreshVisualizerState.Interacting, visualizer.State);
            Assert.IsTrue(visualizer.PullProgress is > 0 and < 1);
            scene.OnPointerMoved(Touch(PointerPhase.Moved, 150));
            Assert.AreEqual(RefreshVisualizerState.Pending, visualizer.State, "Past the threshold: releasing refreshes.");
            scene.OnPointerReleased(Touch(PointerPhase.Released, 150));
            Assert.AreEqual(1, requests);
            Assert.AreEqual(RefreshVisualizerState.Refreshing, visualizer.State, "The deferral keeps it refreshing.");
            CollectionAssert.Contains(visualizer.StyleStates.ToList(), "refreshing");
            deferral!.Complete();
            Assert.AreEqual(RefreshVisualizerState.Idle, visualizer.State);
        }
    }

    [TestMethod]
    public void ShortPullsAndTheMouseDoNotRefresh()
    {
        var (scene, container, theme) = Build();
        using (scene) using (theme)
        {
            var requests = 0; container.RefreshRequested += (_, _) => requests++;
            scene.OnPointerPressed(Touch(PointerPhase.Pressed, 50)); scene.OnPointerMoved(Touch(PointerPhase.Moved, 70)); scene.OnPointerReleased(Touch(PointerPhase.Released, 70));
            Assert.AreEqual(0, requests, "Below the threshold.");
            Assert.AreEqual(RefreshVisualizerState.Idle, container.EffectiveVisualizer!.State);

            scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 50)); scene.OnPointerMoved(Mouse(PointerPhase.Moved, 200)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 200));
            Assert.AreEqual(0, requests, "The mouse needs IsMouseEnabled.");
            container.IsMouseEnabled = true;
            scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 50)); scene.OnPointerMoved(Mouse(PointerPhase.Moved, 200)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 200));
            Assert.AreEqual(1, requests);
        }
    }

    [TestMethod]
    public void RequestRefreshWithoutAGesture()
    {
        using var visualizer = new DrawingRefreshVisualizer();
        var requests = 0; visualizer.RefreshRequested += (_, _) => requests++;
        visualizer.RequestRefresh();
        Assert.AreEqual(1, requests);
        Assert.AreEqual(RefreshVisualizerState.Idle, visualizer.State, "Without a deferral the refresh ends with the handler.");
    }
}

/// <summary>Standard RefreshVisualizer.Orientation: Auto follows the pull direction, explicit values turn the content.</summary>
[TestClass]
public class DrawingRefreshVisualizerOrientationTests
{
    [TestMethod]
    public void ContentRotationFollowsOrientationAndPullDirectionWithNotifications()
    {
        using var visualizer = new DrawingRefreshVisualizer();
        var changes = 0;
        visualizer.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingRefreshVisualizer.ContentRotation)) changes++; };
        Assert.AreEqual(RefreshVisualizerOrientation.Auto, visualizer.Orientation);
        Assert.AreEqual(0, visualizer.ContentRotation, "A top-down pull keeps the content upright.");
        visualizer.PullDirection = PullDirection.BottomToTop; Assert.AreEqual(180, visualizer.ContentRotation);
        visualizer.PullDirection = PullDirection.LeftToRight; Assert.AreEqual(270, visualizer.ContentRotation);
        visualizer.Orientation = RefreshVisualizerOrientation.Normal; Assert.AreEqual(0, visualizer.ContentRotation, "Normal never turns the content.");
        visualizer.Orientation = RefreshVisualizerOrientation.Rotate90DegreesCounterclockwise; Assert.AreEqual(270, visualizer.ContentRotation);
        visualizer.Orientation = RefreshVisualizerOrientation.Rotate270DegreesCounterclockwise; Assert.AreEqual(90, visualizer.ContentRotation);
        Assert.AreEqual(5, changes, "Each input change notifies bindings of the rotation.");
    }
}
