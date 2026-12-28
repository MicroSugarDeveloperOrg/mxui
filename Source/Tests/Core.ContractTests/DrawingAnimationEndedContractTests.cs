using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>End notifications (AnimationEnded / TransitionEnded) and WhenAnimationsIdleAsync for declarative and code animations.</summary>
[TestClass]
public class DrawingAnimationEndedContractTests
{
    private IMxuiApplication? _previousApplication;
    [TestInitialize]
    public void Isolate() { _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup]
    public void Restore() => MxuiApplication.SharedApplication = _previousApplication!;

    private static Transitions Fade(int milliseconds = 100) => new()
    { new DoubleTransition { Property = DrawingElement.OpacityProperty, Duration = TimeSpan.FromMilliseconds(milliseconds) } };

    [TestMethod]
    public void RetargetedTransitionEndsOnceAtItsDestinationAndIdleCompletesThen()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel { Opacity = 1, Transitions = Fade() };
        scene.Children.Add(target);
        var ended = new List<DrawingAnimationEndedEventArgs>();
        target.TransitionEnded += (_, e) => ended.Add(e);
        var animationEnded = 0;
        target.AnimationEnded += (_, _) => animationEnded++;

        target.Opacity = 0.2;
        var idle = target.WhenAnimationsIdleAsync();
        Assert.IsFalse(idle.IsCompleted, "A pending transition is not idle.");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        target.Opacity = 1; // retarget mid-flight: continues, no end yet
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0, ended.Count);
        Assert.IsFalse(idle.IsCompleted);

        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(1, ended.Count);
        Assert.AreSame(DrawingElement.OpacityProperty, ended[0].Property);
        Assert.IsFalse(ended[0].IsCanceled);
        Assert.AreEqual(0, animationEnded, "Transitions raise TransitionEnded only.");
        Assert.IsTrue(idle.IsCompleted);
        Assert.IsTrue(target.WhenAnimationsIdleAsync().IsCompleted);
    }

    [TestMethod]
    public void TransitionStoppedByMotionPolicyReportsCanceled()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel { Opacity = 1, Transitions = Fade() };
        scene.Children.Add(target);
        DrawingAnimationEndedEventArgs? ended = null;
        target.TransitionEnded += (_, e) => ended = e;
        target.Opacity = 0;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(30));
        var idle = target.WhenAnimationsIdleAsync(DrawingElement.OpacityProperty);
        target.IsReducedMotionPreferred = true;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(10));
        Assert.IsNotNull(ended);
        Assert.IsTrue(ended.IsCanceled);
        Assert.AreEqual(0d, target.Opacity);
        Assert.IsTrue(idle.IsCompleted);
    }

    [TestMethod]
    public void CodeAnimationsReportCompletionAndCancellationAndIdleFiltersByProperty()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel();
        scene.Children.Add(target);
        var ended = new List<DrawingAnimationEndedEventArgs>();
        target.AnimationEnded += (_, e) => ended.Add(e);
        var transitionEnded = 0;
        target.TransitionEnded += (_, _) => transitionEnded++;

        var fade = scene.Animations.Start(target, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(1, 0, TimeSpan.FromMilliseconds(100)));
        var width = scene.Animations.Start(target, DrawingElement.WidthProperty, new DrawingDoubleTimeline(10, 50, TimeSpan.FromMilliseconds(300)));
        var opacityIdle = target.WhenAnimationsIdleAsync(DrawingElement.OpacityProperty);
        var allIdle = target.WhenAnimationsIdleAsync();

        scene.Animations.Tick(TimeSpan.FromMilliseconds(120));
        Assert.IsTrue(fade.IsCompleted);
        Assert.AreEqual(1, ended.Count);
        Assert.IsFalse(ended[0].IsCanceled);
        Assert.IsTrue(opacityIdle.IsCompleted, "Opacity is idle once its animation completes.");
        Assert.IsFalse(allIdle.IsCompleted, "Width is still running.");

        width.Dispose();
        Assert.AreEqual(2, ended.Count);
        Assert.AreSame(DrawingElement.WidthProperty, ended[1].Property);
        Assert.IsTrue(ended[1].IsCanceled);
        Assert.IsTrue(allIdle.IsCompleted);
        Assert.AreEqual(0, transitionEnded);

        fade.Dispose(); // disposing after completion does not report again
        Assert.AreEqual(2, ended.Count);
    }

    [TestMethod]
    public void IdleWaitersReleaseWhenTheElementLeavesOrTheSceneCloses()
    {
        var scene = new DrawingScene(); scene.OnLoaded();
        var target = new DrawingPanel();
        scene.Children.Add(target);
        scene.Animations.Start(target, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(1, 0, TimeSpan.FromSeconds(5)));
        var idle = target.WhenAnimationsIdleAsync();
        Assert.IsFalse(idle.IsCompleted);
        scene.Children.Remove(target);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(idle.IsCompleted, "Leaving the scene cancels its animations and releases the waiter.");
        Assert.IsTrue(target.WhenAnimationsIdleAsync().IsCompleted, "Not in a scene: idle.");

        scene.Children.Add(target);
        scene.Animations.Start(target, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(1, 0, TimeSpan.FromSeconds(5)));
        var pending = target.WhenAnimationsIdleAsync();
        scene.Dispose();
        Assert.IsTrue(pending.IsCompleted);
        target.Dispose();
    }
}
