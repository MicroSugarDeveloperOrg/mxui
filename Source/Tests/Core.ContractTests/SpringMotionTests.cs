using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SpringMotionTests
{
    [TestMethod]
    public void AnalyticMotionIsIndependentOfFrameSubdivision()
    {
        foreach (var damping in new[] { 0d, .6, 1, 2, 1000 })
        {
            var parameters = new SpringParameters(3, damping, 1e-12, 1e-12);
            var whole = new SpringMotion(0, 100, parameters, 20);
            var divided = new SpringMotion(0, 100, parameters, 20);
            whole.Advance(TimeSpan.FromSeconds(.5));
            for (var i = 0; i < 100; i++) divided.Advance(TimeSpan.FromMilliseconds(5));
            Assert.AreEqual(whole.Position, divided.Position, 1e-9, $"damping={damping}");
            Assert.AreEqual(whole.Velocity, divided.Velocity, 1e-8, $"damping={damping}");
        }
    }

    [TestMethod]
    public void RetargetKeepsVelocityAndCanReturnToCurrentPosition()
    {
        var motion = new SpringMotion(0, 100);
        motion.Advance(TimeSpan.FromMilliseconds(50));
        var position = motion.Position; var velocity = motion.Velocity;
        motion.Retarget(position);
        Assert.AreEqual(position, motion.Position); Assert.AreEqual(velocity, motion.Velocity);
        Assert.IsFalse(motion.IsCompleted);
        motion.Advance(TimeSpan.FromMilliseconds(5));
        Assert.IsTrue(motion.Position > position);
        motion.Retarget(-100);
        motion.Advance(TimeSpan.FromSeconds(10));
        Assert.AreEqual(-100, motion.Position); Assert.AreEqual(0, motion.Velocity);
        Assert.IsTrue(motion.IsCompleted);
    }

    [TestMethod]
    public void UndampedMotionHasBoundedDeadlineAndRejectsInvalidInput()
    {
        var motion = new SpringMotion(0, 100, new SpringParameters(dampingRatio: 0, maximumDuration: TimeSpan.FromSeconds(1)));
        motion.Advance(TimeSpan.MaxValue);
        Assert.IsTrue(motion.IsCompleted); Assert.AreEqual(100, motion.Position);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => motion.Advance(TimeSpan.FromTicks(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => motion.Retarget(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SpringParameters(frequency: 0));
    }

    [TestMethod]
    public void TransitionRetargetsWithoutReplacingLocalValueAndStopsOnDetach()
    {
        var previous = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        try
        {
            using var scene = new DrawingScene(); scene.OnLoaded();
            using var target = new DrawingPanel { Width = 100, Transitions = new Transitions {
                new SpringTransition { Property = DrawingElement.WidthProperty, Frequency = 3, DampingRatio = .75 } } };
            scene.Children.Add(target); target.Width = 200;
            scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
            var expected = new SpringMotion(100, 200);
            expected.Advance(TimeSpan.FromMilliseconds(50));
            Assert.AreEqual(expected.Position, target.Width, 1e-9);
            target.Width = 120;
            expected.Retarget(120); expected.Advance(TimeSpan.FromMilliseconds(10));
            scene.Animations.Tick(TimeSpan.FromMilliseconds(10));
            Assert.AreEqual(expected.Position, target.Width, 1e-9);
            Assert.AreEqual(120d, target.GetValueWithoutAnimation(DrawingElement.WidthProperty));
            scene.Children.Remove(target);
            Assert.AreEqual(120d, target.Width); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        }
        finally { MxuiApplication.SharedApplication = previous!; }
    }
}
