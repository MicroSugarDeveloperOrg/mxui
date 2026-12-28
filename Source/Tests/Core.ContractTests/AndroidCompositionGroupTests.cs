using System.Globalization;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.CompositionTestSupport;
using MicroSugar.Mxui.Rendering.Composition;
using Runtime = MicroSugar.Mxui.CompositionTestSupport.AndroidNativeDoubleRuntime;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class AndroidCompositionGroupTests
{
    [TestInitialize] public void Initialize() => Runtime.Reset();
    [TestCleanup] public void Cleanup() => Assert.AreEqual(0, Runtime.Objects.Count, "Release all native wrappers.");
    private static IndependentCompositionAnimationGroup Request(bool paused = false, CompositionEasing easing = CompositionEasing.Linear)
        => new(new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 2, 10, TimeSpan.FromMilliseconds(400), easing, TimeSpan.FromMilliseconds(100), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 4, 20, TimeSpan.FromMilliseconds(1000), easing),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, .2, .8, TimeSpan.FromMilliseconds(800), easing, holdFinalValue: true)
        }, new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 12), new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, -3) }, paused);
    private static void Values(AndroidCompositionFixture fixture, double x, double y, double opacity)
    { var v = fixture.Values(); Assert.AreEqual(x, v[0], 1e-5); Assert.AreEqual(y, v[1], 1e-5); Assert.AreEqual(opacity, v[2], 1e-5); }

    [TestMethod]
    public void NativeClockKeepsUnequalKeyframeIntervalsThroughReverse()
    {
        using var fixture = new AndroidCompositionFixture();
        var property = CompositionVisual.OffsetXProperty;
        var curve = new IndependentDoubleAnimation(property, [new(0, 0), new(.25, 50), new(1, 20)],
            TimeSpan.FromSeconds(1), delay: TimeSpan.FromMilliseconds(200), iterationCount: 2,
            autoReverse: true, holdFinalValue: true);
        using var handle = fixture.Start(new IndependentCompositionAnimationGroup([curve], [new(property, -3)]));
        var origin = Runtime.Now;
        foreach (var time in new[] { 100, 450, 825, 1950, 2450, 4200 })
        {
            fixture.Pulse(origin + time);
            Assert.AreEqual(curve.Sample(TimeSpan.FromMilliseconds(time), -3), fixture.Values()[0], 1e-5, $"at {time}");
        }
    }

    [TestMethod] [DataRow("en-US")] [DataRow("fr-FR")] [DataRow("ar-SA")]
    public void NativeGraphUsesZeroDelaySentinelAndRestoresShortMemberWithoutManagedCompletion(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            using var fixture = new AndroidCompositionFixture(); using var handle = fixture.Start(Request());
            var root = Runtime.Objects.OfType<global::Android.Animation.AnimatorSet>().Single(set => set.Running);
            Assert.IsInstanceOfType<global::Android.Animation.ValueAnimator>(root.Children[0]); Assert.AreEqual(0L, root.Children[0].StartDelay);
            Assert.AreEqual(1000L, root.Children[0].Duration); Assert.AreEqual(4, root.Children.Length); Values(fixture, 2, 4, .2);
            fixture.Pulse(150); Assert.AreEqual(2d, fixture.Values()[0], 1e-5); Assert.IsTrue(fixture.Values()[1] > 4);
            fixture.Pulse(700); Assert.AreEqual(10d, fixture.Values()[0], 1e-5);
            fixture.Pulse(1200); Values(fixture, 10, 12, .8); Assert.IsFalse(handle.IsCompleted); Assert.AreEqual(1, fixture.Callbacks.Count);
            var writes = Runtime.Operations.Count(op => op.StartsWith("Write:")); fixture.Drain(); Assert.IsTrue(handle.IsCompleted);
            Assert.AreEqual(writes, Runtime.Operations.Count(op => op.StartsWith("Write:")), "Completion must not write fill/baselines.");
            handle.Dispose(); Values(fixture, -3, 12, .6); Assert.AreEqual(1, fixture.Paints);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [TestMethod] [DataRow(CompositionEasing.Linear)] [DataRow(CompositionEasing.EaseIn)]
    [DataRow(CompositionEasing.EaseOut)] [DataRow(CompositionEasing.EaseInOut)]
    public void OneNativeRootControlsCommonRepeatReverseAndPauseWithoutReinstall(CompositionEasing easing)
    {
        using var fixture = new AndroidCompositionFixture();
        var properties = new[] { CompositionVisual.OffsetXProperty, CompositionVisual.OffsetYProperty, CompositionVisual.OpacityProperty };
        var request = new IndependentCompositionAnimationGroup(new[]
        {
            new IndependentDoubleAnimation(properties[0], 0, 12, TimeSpan.FromMilliseconds(500), easing, TimeSpan.FromMilliseconds(20), 2, true, true),
            new IndependentDoubleAnimation(properties[1], 0, 24, TimeSpan.FromMilliseconds(500), easing, TimeSpan.FromMilliseconds(20), 2, true, true),
            new IndependentDoubleAnimation(properties[2], 1, .4, TimeSpan.FromMilliseconds(500), easing, TimeSpan.FromMilliseconds(20), 2, true, true)
        }, properties.Select(p => new IndependentCompositionBaseline(p, p == properties[2] ? .8 : 0)).ToArray());
        using var handle = fixture.Start(request);
        foreach (var now in new long[] { 200, 500, 700, 900, 1200, 1500, 1900 })
        { fixture.Pulse(now); var v = fixture.Values(); Assert.AreEqual(v[0] * 2, v[1], 1e-5); Assert.AreEqual(1 - v[0] / 20, v[2], 1e-5); }
        var held = fixture.Values(); var turns = fixture.Turns; handle.Pause(); handle.Pause(); fixture.Pulse(3900); Values(fixture, held[0], held[1], held[2]);
        handle.Resume(); handle.Resume(); fixture.Pulse(3900); Values(fixture, held[0], held[1], held[2]);
        Assert.AreEqual(turns + 2, fixture.Turns); Assert.AreEqual(1, Runtime.Operations.Count(op => op == "Start"));
        Assert.AreEqual(1, Runtime.Operations.Count(op => op == "Pause")); Assert.AreEqual(1, Runtime.Operations.Count(op => op == "Resume"));
        fixture.Pulse(4900); Values(fixture, 0, 0, 1);
    }

    [TestMethod]
    public void InitialPauseDefersNativeStartAndPreservesDelayUntilFirstResume()
    {
        using var fixture = new AndroidCompositionFixture(); using var handle = fixture.Start(Request(true));
        Assert.IsTrue(handle.IsPaused); Assert.AreEqual(0, Runtime.Operations.Count(op => op == "Start"));
        fixture.Pulse(100000); Values(fixture, 2, 4, .2); Assert.IsFalse(handle.IsCompleted);
        handle.Resume(); Assert.AreEqual(1, Runtime.Operations.Count(op => op == "Start")); fixture.Pulse(100050);
        Assert.AreEqual(2d, fixture.Values()[0], 1e-5); Assert.IsTrue(fixture.Values()[1] > 4);
        fixture.Pulse(100650); var held = fixture.Values(); Assert.AreEqual(10d, held[0], 1e-5);
        handle.Pause(); fixture.Pulse(200000); Values(fixture, held[0], held[1], held[2]); handle.Resume(); fixture.Pulse(201000); Values(fixture, 10, 12, .8);
    }

    [TestMethod] [DataRow(0f)] [DataRow(.5f)] [DataRow(2f)]
    public void PlatformDurationScaleIsOwnedByNativeRootIncludingZero(float scale)
    {
        Runtime.DurationScale = scale; using var fixture = new AndroidCompositionFixture(); using var handle = fixture.Start(Request(true));
        fixture.Pulse(10000); Values(fixture, 2, 4, .2); handle.Resume();
        if (scale != 0) fixture.Pulse(10000 + (long)(1000 * scale));
        Values(fixture, 10, 12, .8); Assert.IsFalse(handle.IsCompleted); fixture.Drain(); Assert.IsTrue(handle.IsCompleted);
    }

    [TestMethod]
    public void CompletionObserverAndOldNativeCallbacksCannotMutateNextGroup()
    {
        using var fixture = new AndroidCompositionFixture(); using var handle = fixture.Start(Request());
        var root = Runtime.Objects.OfType<global::Android.Animation.AnimatorSet>().Single(set => set.Running);
        var listener = root.Listeners.Single(); var count = 0; var error = new InvalidOperationException("observer");
        handle.Completed += (_, _) => { count++; throw error; }; fixture.Pulse(1200); listener.OnAnimationEnd(root); fixture.Drain();
        Assert.AreEqual(1, count); Assert.AreSame(error, fixture.Error); Assert.IsTrue(handle.IsCompleted);
        handle.Pause(); handle.Resume(); Assert.AreEqual(0, Runtime.Operations.Count(op => op == "Pause"));
        Assert.Throws<InvalidOperationException>(() => fixture.Start(Request())); handle.Dispose();
        using var next = fixture.Start(Request()); listener.OnAnimationEnd(root); fixture.Drain(); Assert.IsFalse(next.IsCompleted); Assert.IsFalse(next.IsCanceled);
    }

    [TestMethod] [DataRow("Clock")] [DataRow("Duration")] [DataRow("Interpolator")] [DataRow("Curve:translationY")]
    [DataRow("Sequence")] [DataRow("Together")] [DataRow("Listener")] [DataRow("Write:OffsetY")] [DataRow("Start")]
    public void InitialFailureRestoresPriorHiddenStateBeforeUiTurnFinishes(string operation)
    {
        using var fixture = new AndroidCompositionFixture(); fixture.Write(CompositionVisual.OpacityProperty, 0); fixture.Remember(CompositionVisual.OpacityProperty, 0);
        fixture.Frames.Clear(); var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => fixture.Start(Request()))); Assert.IsFalse(fixture.IsDisposed);
        Assert.IsNull(fixture.Group); Values(fixture, 0, 0, 0);
        foreach (var frame in fixture.Frames) CollectionAssert.AreEqual(new double[] { 0, 0, 0 }, frame);
        Assert.AreEqual(1, Runtime.Objects.Count); using var next = fixture.Start(Request());
    }

    [TestMethod] [DataRow("Pause")] [DataRow("Resume")] [DataRow("Start")]
    public void RuntimeControlFailureWithdrawsCompleteGroupAndRestoresAllBaselines(string operation)
    {
        using var fixture = new AndroidCompositionFixture(); using var handle = fixture.Start(Request(operation == "Start"));
        if (operation == "Resume") { fixture.Pulse(800); handle.Pause(); }
        var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error); fixture.Frames.Clear();
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(operation == "Pause" ? handle.Pause : handle.Resume));
        Assert.IsTrue(handle.IsCanceled); Assert.IsFalse(handle.IsPaused); Assert.IsNull(fixture.Group); Values(fixture, -3, 12, .6);
        foreach (var frame in fixture.Frames) { Assert.AreEqual(-3d, frame[0], 1e-5); Assert.AreEqual(12d, frame[1], 1e-5); Assert.AreEqual(.6, frame[2], 1e-5); }
        using var next = fixture.Start(Request());
    }

    [TestMethod]
    public void InstallAndRestoreDoubleFailureRetiresWholeTargetAndPreservesFirstException()
    {
        using var fixture = new AndroidCompositionFixture(); var error = new InvalidOperationException("start");
        Runtime.Faults.Add("Start", error); Runtime.Faults.Add("Cancel", new InvalidOperationException("rollback"));
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => fixture.Start(Request())));
        Assert.IsTrue(fixture.IsDisposed); Assert.AreEqual(0, Runtime.Objects.Count); Assert.IsTrue(fixture.Frames.All(frame => frame.Length == 0));
    }

    [TestMethod] [DataRow("Cancel")] [DataRow("RemoveListeners")] [DataRow("Dispose:animator")] [DataRow("Dispose:listener")]
    public void CleanupFailureRetiresTargetButAttemptsEveryNativeRelease(string operation)
    {
        using var fixture = new AndroidCompositionFixture(); using var handle = fixture.Start(Request());
        var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(handle.Dispose)); Assert.IsTrue(handle.IsCanceled);
        Assert.IsTrue(fixture.IsDisposed); Assert.AreEqual(0, Runtime.Objects.Count);
    }

    [TestMethod] [DataRow(1d, 1d)] [DataRow(1.5d, 2d)] [DataRow(3d, 3d)]
    public void NativeOffsetsConvertLogicalDipsOnceAndGenerationRetiresGroup(double x, double y)
    {
        using var fixture = new AndroidCompositionFixture(x, y); using var handle = fixture.Start(Request()); Values(fixture, 2, 4, .2);
        Assert.AreEqual(2 * x, fixture.Image.Values["translationX"], 1e-5); Assert.AreEqual(4 * y, fixture.Image.Values["translationY"], 1e-5);
        fixture.Pulse(1200); fixture.ChangeGeneration(); fixture.Drain(); Assert.IsTrue(handle.IsCanceled); Assert.IsFalse(handle.IsCompleted); Assert.AreEqual(0, Runtime.Objects.Count);
    }

    [TestMethod]
    public void FractionalLayoutOriginIsPreservedWithoutRescalingTheLogicalOffset()
    {
        const double scaleX = 1.5, scaleY = 2, x = 2.25, y = 3.3;
        var left = Math.Round(x * scaleX); var top = Math.Round(y * scaleY);
        using var fixture = new AndroidCompositionFixture(scaleX, scaleY) { OriginX = x * scaleX - left, OriginY = y * scaleY - top };
        using var handle = fixture.Start(Request()); Values(fixture, 2, 4, .2);
        Assert.AreEqual((x + 2) * scaleX, left + fixture.Image.Values["translationX"], 1e-5);
        Assert.AreEqual((y + 4) * scaleY, top + fixture.Image.Values["translationY"], 1e-5);
        fixture.Pulse(1200); handle.Dispose(); Values(fixture, -3, 12, .6);
        Assert.AreEqual((x - 3) * scaleX, left + fixture.Image.Values["translationX"], 1e-5);
    }

    [TestMethod]
    public void AllSixPropertiesAndReorderedBaselinesAreWiredToKnownNativeProperties()
    {
        var properties = new[] { CompositionVisual.OpacityProperty, CompositionVisual.OffsetXProperty, CompositionVisual.OffsetYProperty,
            CompositionVisual.ScaleXProperty, CompositionVisual.ScaleYProperty, CompositionVisual.RotationAngleProperty };
        var request = new IndependentCompositionAnimationGroup(properties.Select(p => new IndependentDoubleAnimation(p, .25, .75, TimeSpan.FromMilliseconds(10))).ToArray(),
            properties.Reverse().Select(p => new IndependentCompositionBaseline(p, .5)).ToArray());
        using var fixture = new AndroidCompositionFixture(2, 3); using var handle = fixture.Start(request);
        CollectionAssert.AreEquivalent(new[] { "alpha", "translationX", "translationY", "scaleX", "scaleY", "rotation" }, fixture.Image.Values.Keys.ToArray());
        fixture.Pulse(120); Assert.AreEqual(.5f, fixture.Image.Values["alpha"]); Assert.AreEqual(1f, fixture.Image.Values["translationX"]);
        Assert.AreEqual(1.5f, fixture.Image.Values["translationY"]); Assert.AreEqual(.5 * 180 / Math.PI, fixture.Image.Values["rotation"], 1e-5);
        handle.Dispose(); Assert.IsTrue(properties.All(p => fixture.Models[p] == .5));
    }

    [TestMethod]
    public void InvalidTimingOlderApiAndWrongThreadRejectWithoutPartialInstallation()
    {
        using var fixture = new AndroidCompositionFixture();
        foreach (var request in new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 1, TimeSpan.FromTicks(1)),
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 1, TimeSpan.FromMilliseconds(1), delay: TimeSpan.FromTicks(1))
        }) Assert.Throws<NotSupportedException>(() => fixture.Start(new(new[] { request }, new[] { new IndependentCompositionBaseline(request.Property, 0) })));
        Assert.AreEqual(1, Runtime.Objects.Count); Assert.IsNull(fixture.Group);
        fixture.SupportsGroup = false; Assert.Throws<NotSupportedException>(() => fixture.Start(Request())); fixture.SupportsGroup = true;
        using var handle = fixture.Start(Request()); Runtime.MainThread = false;
        try { Assert.Throws<InvalidOperationException>(handle.Pause); Assert.Throws<InvalidOperationException>(handle.Dispose); }
        finally { Runtime.MainThread = true; }
        Assert.IsFalse(handle.IsCanceled); Assert.AreEqual(0, Runtime.Operations.Count(op => op == "Pause"));
        var guarantees = (IndependentCompositionGroupGuarantees)(int)typeof(AndroidCompositionGroupPlan).GetField(nameof(AndroidCompositionGroupPlan.Guarantees),
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetRawConstantValue()!;
        Assert.AreEqual((IndependentCompositionGroupGuarantees)31, guarantees);
        Assert.IsFalse(guarantees.HasFlag(IndependentCompositionGroupGuarantees.ExactTranslationPixels));
    }
}
