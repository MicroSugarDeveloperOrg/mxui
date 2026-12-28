using MicroSugar.Mxui.CompositionTestSupport;
using MicroSugar.Mxui.Rendering.Composition;
using Runtime = MicroSugar.Mxui.CompositionTestSupport.AndroidNativeDoubleRuntime;

namespace MicroSugar.Mxui.AotSmoke;

// Same production graph/plan/session, test-only APIs/target, not JNI or Android AOT.
internal static class AndroidCompositionGroupSmoke
{
    internal static void Verify()
    {
        Runtime.Reset();
        var request = new IndependentCompositionAnimationGroup(new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 2, 10, TimeSpan.FromMilliseconds(200), delay: TimeSpan.FromMilliseconds(100), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 4, 20, TimeSpan.FromMilliseconds(600)),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, .2, .8, TimeSpan.FromMilliseconds(400), holdFinalValue: true)
        }, new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6), new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 12),
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, -3) }, true);
        using (var fixture = new AndroidCompositionFixture(1.5, 2) { OriginX = .375, OriginY = -.4 })
        {
            using var handle = fixture.Start(request); fixture.Pulse(10000); Values(fixture, 2, 4, .2);
            Require(handle.IsPaused && !Runtime.Operations.Contains("Start"), "Deferred native start.");
            handle.Resume(); fixture.Pulse(10050); Require(Math.Abs(fixture.Values()[0] - 2) < 1e-5, "Delay after first resume.");
            fixture.Pulse(10400); var held = fixture.Values(); Require(Math.Abs(held[0] - 10) < 1e-5, "Completed short member held.");
            handle.Pause(); fixture.Pulse(20000); Values(fixture, held[0], held[1], held[2]); handle.Resume(); fixture.Pulse(20000); Values(fixture, held[0], held[1], held[2]);
            fixture.Pulse(21000); Values(fixture, 10, 12, .8); Require(!handle.IsCompleted, "Native no-fill restoration before managed completion.");
            var writes = Runtime.Operations.Count(step => step.StartsWith("Write:")); fixture.Drain();
            Require(handle.IsCompleted && writes == Runtime.Operations.Count(step => step.StartsWith("Write:")), "Notification only.");
            handle.Dispose(); Values(fixture, -3, 12, .6); Require(fixture.Paints == 1, "No repaint on controls.");
            fixture.Write(CompositionVisual.OpacityProperty, 0); fixture.Remember(CompositionVisual.OpacityProperty, 0); fixture.Frames.Clear();
            var error = new InvalidOperationException("start"); Runtime.Faults.Add("Start", error);
            var running = new IndependentCompositionAnimationGroup(request.Animations, request.Baselines);
            try { fixture.Start(running); throw new InvalidOperationException("Expected start failure."); }
            catch (InvalidOperationException actual) { Require(ReferenceEquals(actual, error), "Preserve first failure."); }
            foreach (var frame in fixture.Frames) Require(frame[2] == 0, "No partially visible frame on failure.");
            using var next = fixture.Start(running); fixture.Pulse(22000); fixture.ChangeGeneration(); fixture.Drain();
            Require(next.IsCanceled && !next.IsCompleted && fixture.IsDisposed, "Generation retires complete group and old callback.");
        }
        Require(Runtime.Objects.Count == 0, "All test native wrappers released."); Runtime.Reset();
        Runtime.DurationScale = 0;
        using (var fixture = new AndroidCompositionFixture())
        using (var handle = fixture.Start(request))
        { Values(fixture, 2, 4, .2); handle.Resume(); Values(fixture, 10, 12, .8); fixture.Drain(); Require(handle.IsCompleted, "Native duration scale zero."); }
        Require(Runtime.Objects.Count == 0, "Zero-scale cleanup."); Runtime.Reset();
    }
    private static void Values(AndroidCompositionFixture fixture, double x, double y, double opacity)
    { var v = fixture.Values(); Require(Math.Abs(v[0] - x) < 1e-5 && Math.Abs(v[1] - y) < 1e-5 && Math.Abs(v[2] - opacity) < 1e-5, "Native values/baselines."); }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
