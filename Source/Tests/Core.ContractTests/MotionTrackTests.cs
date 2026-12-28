using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MotionTrackTests
{
    private sealed class Clock : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider
    {
        public string Backend => "Clock";
        public IndependentCompositionCapabilities IndependentCapabilities => new(IndependentCompositionExecution.PlatformClock,
            IndependentCompositionProperties.All, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames);
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
    }

    [TestMethod]
    public void ClockAcceptsSpringButRejectsUnrepresentableOscillation()
    {
        var clock = new Clock();
        Assert.AreEqual(IndependentCompositionRoute.Independent, IndependentCompositionSelection.SelectSpring(clock,
            new(CompositionVisual.OffsetXProperty, 0, 200)).Route);
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectSpring(clock,
            new(CompositionVisual.OffsetXProperty, 0, 200, new SpringParameters(100, 0))).Route);
    }

    [TestMethod]
    public void SpringTracksRespectDeviceErrorAndPreserveVelocityAcrossThreeTurns()
    {
        foreach (var property in new[] { CompositionVisual.OffsetXProperty, CompositionVisual.RotationAngleProperty, CompositionVisual.OpacityProperty })
        {
            var opacity = property == CompositionVisual.OpacityProperty;
            var limit = opacity ? .002 : property == CompositionVisual.RotationAngleProperty ? .05 : .1 / 3;
            var motion = new IndependentSpringAnimation(property, 0, opacity ? 1 : 180, new SpringParameters(), 0, TimeSpan.FromMilliseconds(32), true);
            foreach (var target in new[] { .1, .9, .3 })
            {
                var track = MotionTracks.Spring(motion, 3)!;
                Assert.IsNotNull(track);
                Assert.IsTrue(track.KeyFrames.Count <= 256);
                Assert.AreEqual(motion.Delay, track.Delay);
                for (var t = TimeSpan.Zero; t < track.Delay + track.Duration; t += TimeSpan.FromTicks(1000))
                    Assert.AreEqual(motion.DisplayValue(t), track.Sample(t, 0), limit);
                var time = TimeSpan.FromMilliseconds(96);
                var state = motion.Sample(time);
                motion = new(property, state.Position, target, motion.Parameters, state.Velocity);
                Assert.AreEqual(state.Velocity, motion.Sample(TimeSpan.Zero).Velocity, 1e-9);
                Assert.AreEqual(track.Sample(time, 0), motion.DisplayValue(TimeSpan.Zero), limit);
            }
        }
    }

    [TestMethod]
    public void InertiaStopsAtPreparedEdgeWithoutExtrapolating()
    {
        var motion = new IndependentScrollAnimation(new(15, 35), new(-500, 1800), new(400, 600), new(0, 10, 210, 240), new(100, 100));
        var track = MotionTracks.Scroll(motion, false, 2)!;
        Assert.IsTrue(motion.Sample(track.Duration).NeedsContent);
        for (var t = TimeSpan.Zero; t <= track.Duration; t += TimeSpan.FromTicks(100))
            Assert.AreEqual(10 - motion.Sample(t).Offset.Y, track.Sample(t, 0), .05);
    }
}
