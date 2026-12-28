using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>One mechanism for several key frames, custom easings, springs and inertia on every platform clock.</summary>
[TestClass]
public sealed class IndependentKeyFrameTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [TestMethod]
    public void KeyFramesPlayStraightPiecesThroughEveryRepeatAndReverse()
    {
        var animation = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty,
            [new(0, 10), new(.25, 50), new(1, 20)], Second, delay: Second, iterationCount: 2, autoReverse: true, holdFinalValue: true);
        Assert.AreEqual(10, animation.From); Assert.AreEqual(20, animation.To);
        foreach (var (time, value) in new[] { (0d, 10d), (1, 10), (1.125, 30), (1.25, 50), (1.625, 35), (2.375, 35), (2.75, 50), (3.25, 50), (4.75, 50), (9, 10) })
            Assert.AreEqual(value, animation.Sample(TimeSpan.FromSeconds(time), 0), 1e-9, $"{time}");
    }

    [TestMethod]
    public void ASampledSpringStaysCloseToTheSpring()
    {
        var parameters = new SpringParameters(frequency: 3, dampingRatio: .5);
        double Spring(double progress) => SpringMotion.Evaluate(0, 400, 100, parameters, TimeSpan.FromSeconds(progress * 2)).Position;
        var frames = IndependentDoubleAnimation.SampleCurve(Spring, .1);
        var animation = new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, frames, TimeSpan.FromSeconds(2));
        for (var time = 0d; time < 2; time += .003)
            Assert.AreEqual(Spring(time / 2), animation.Sample(TimeSpan.FromSeconds(time), 0), .3, $"{time}");
        Assert.HasCount(2, IndependentDoubleAnimation.SampleCurve(progress => progress * 7, .01));
    }

    [TestMethod]
    public void ABackEndHasToDeclareKeyFrames()
    {
        var animation = new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, [new(0, 0), new(.5, 1), new(1, 0)], Second);
        Assert.IsFalse(IndependentCompositionCapabilities.PlatformClock.Supports(animation));
        Assert.IsTrue(IndependentCompositionCapabilities.DedicatedGpuThread.Supports(animation));
    }

    [TestMethod]
    public void InvalidKeyFramesAreRejected()
    {
        void Rejected<T>(CompositionProperty<double> property, params IndependentKeyFrame[] frames) where T : Exception
            => Assert.ThrowsExactly<T>(() => new IndependentDoubleAnimation(property, frames, Second));
        Rejected<ArgumentException>(CompositionVisual.OffsetXProperty, new IndependentKeyFrame(0, 1));
        Rejected<ArgumentException>(CompositionVisual.OffsetXProperty, new(.1, 1), new(1, 1));
        Rejected<ArgumentException>(CompositionVisual.OffsetXProperty, new(0, 1), new(.5, 1), new(.5, 2), new(1, 1));
        Rejected<ArgumentException>(CompositionVisual.ScaleXProperty, new(0, 1), new(.5, -1), new(1, 1));
        Rejected<ArgumentOutOfRangeException>(CompositionVisual.OpacityProperty, new(0, 1), new(.5, 2), new(1, 1));
    }
}
