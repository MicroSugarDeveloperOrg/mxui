using MicroSugar.Mxui.CompositionTestSupport;
using MicroSugar.Mxui.Rendering.Composition;
using Runtime = MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime;

namespace MicroSugar.Mxui.AotSmoke;

// Production factory, plan and session compiled against test-only Core Animation APIs.
// This is not Apple runtime, ObjC registrar, raster or Apple application AOT validation.
internal static class AppleCompositionGroupSmoke
{
    internal static void Verify()
    {
        Runtime.Reset();
        var request = new IndependentCompositionAnimationGroup(new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 2, 10, TimeSpan.FromMilliseconds(200), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 4, 20, TimeSpan.FromMilliseconds(600), delay: TimeSpan.FromMilliseconds(100)),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, .2, .8, TimeSpan.FromMilliseconds(400), holdFinalValue: true)
        }, new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, -4),
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, -2) }, true);
        using (var fixture = new AppleCompositionFixture(1.5, 2))
        using (var layer = fixture.Create())
        {
            var api = (IIndependentCompositionGroupLayer)layer;
            using var handle = api.StartAnimationGroup(request);
            Require(handle.IsPaused && fixture.Pixels.Animations.Count == 1, "One initially paused native group.");
            Runtime.Now += 100; Values(fixture, 2, 4, .2);
            var commits = Runtime.Commits; handle.Resume(); Require(Runtime.Commits == commits + 1, "One resume transaction.");
            Runtime.Now += .3; Require(Math.Abs(fixture.Values()[0] - 10) < 1e-7, "Short held member settles without callback.");
            var held = fixture.Values(); handle.Pause(); Runtime.Now += 200; Values(fixture, held[0], held[1], held[2]);
            handle.Resume(); Values(fixture, held[0], held[1], held[2]); Runtime.Now += 1;
            Values(fixture, 10, -4, .8); Require(!handle.IsCompleted, "Native fill must not wait for managed completion.");
            var completionCount = 0; handle.Completed += (_, _) => completionCount++;
            fixture.Notify(); fixture.Notify(); fixture.Drain(); Require(completionCount == 1 && handle.IsCompleted, "Single notification.");
            handle.Dispose(); Values(fixture, -2, -4, .6);
            Require(Runtime.Operations.Count(step => step == "AddGroup") == 1 && fixture.Paints == 1, "No control-time member reinstall or repaint.");

            layer.SetValue(CompositionVisual.OpacityProperty, 0); Runtime.Frames.Clear();
            var error = new InvalidOperationException("install"); Runtime.Faults.Add("AddGroup", error);
            try { api.StartAnimationGroup(request); throw new InvalidOperationException("Expected installation failure."); }
            catch (InvalidOperationException actual) { Require(ReferenceEquals(error, actual), "Original install diagnostic."); }
            Values(fixture, -2, -4, 0);
            foreach (var frame in Runtime.Frames) Require(frame[2] == 0, "No committed partially visible group.");
            using var next = api.StartAnimationGroup(request);
            Require(fixture.Feature.GroupGuarantees == (IndependentCompositionGroupGuarantees)31 &&
                IndependentCompositionSelection.SelectExactTranslationGroup(fixture.Feature, null, request.Animations).Route == IndependentCompositionRoute.Shared,
                "Raster proof remains conservative.");
            fixture.Notify(); fixture.ChangeDpi(1); fixture.Drain();
            Require(next.IsCanceled && !next.IsCompleted && layer.IsDisposed && fixture.Root.Sublayers.Count == 0, "DPI retires whole layer and stale callback.");
        }
        Require(Runtime.Depth == 0 && Runtime.Objects.Count == 0, "All native wrapper lifetimes released.");
        Runtime.Reset();
    }
    private static void Values(AppleCompositionFixture fixture, double x, double y, double opacity)
    {
        var values = fixture.Values(); Require(Math.Abs(values[0] - x) < 1e-7 && Math.Abs(values[1] - y) < 1e-7 &&
            Math.Abs(values[2] - opacity) < 1e-7, "Native sampled values or explicit baselines.");
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
