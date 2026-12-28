using System.Globalization;
using MicroSugar.Mxui.CompositionTestSupport;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WinUICompositionGroupTests
{
    private static IndependentDoubleAnimation Curve(CompositionProperty<double> property, double from = 2, double to = 10,
        int duration = 400, int delay = 100, CompositionEasing easing = CompositionEasing.Linear,
        int repeat = 1, bool reverse = false, bool hold = false)
        => new(property, from, to, TimeSpan.FromMilliseconds(duration), easing, TimeSpan.FromMilliseconds(delay), repeat, reverse, hold);
    private static WinUICompositionGroupPlan Plan(bool paused = false)
        => new(new(new[] { Curve(CompositionVisual.OffsetXProperty, hold: true),
                Curve(CompositionVisual.OffsetYProperty, 4, 20, 1000),
                Curve(CompositionVisual.OpacityProperty, .2, .8, 800, hold: true) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6),
                new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 12),
                new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, -3) }, paused),
            property => property == CompositionVisual.OpacityProperty ? 0 : 4);
    private static float Sample(WinUICompositionGroupPlan.Member member, float progress, float state = 1)
        => WinUICompositionExpressionEvaluator.Evaluate(member.Expression, member.Parameters, progress, state);

    [TestMethod]
    [DataRow("en-US")] [DataRow("fr-FR")] [DataRow("ar-SA")]
    public void FixedExpressionsAreCultureIndependentAndMatchBaselinesByProperty(string culture)
    {
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var properties = new[] { CompositionVisual.OpacityProperty, CompositionVisual.OffsetXProperty, CompositionVisual.OffsetYProperty,
                CompositionVisual.ScaleXProperty, CompositionVisual.ScaleYProperty, CompositionVisual.RotationAngleProperty };
            var plan = new WinUICompositionGroupPlan(new(properties.Select(property => Curve(property, .25, .75)).ToArray(),
                properties.Reverse().Select(property => new IndependentCompositionBaseline(property, .625)).ToArray()), _ => .5);
            CollectionAssert.AreEqual(new[] { "Opacity", "Offset.X", "Offset.Y", "Scale.X", "Scale.Y", "RotationAngle" }, plan.Members.Select(m => m.Target).ToArray());
            foreach (var member in plan.Members)
            {
                Assert.AreEqual(.5f, Sample(member, .5f, 0)); Assert.AreEqual(.625f, Sample(member, .5f, 2));
                Assert.AreEqual(.25f, Sample(member, 0)); Assert.AreEqual(.625f, Sample(member, 1));
                Assert.AreEqual(8, member.Parameters.Count); Assert.IsTrue(member.Expression.Contains("clock.Progress", StringComparison.Ordinal));
                Assert.IsFalse(member.Expression.Contains("0,5", StringComparison.Ordinal));
            }
        }
        finally { CultureInfo.CurrentCulture = prior; }
    }

    [TestMethod]
    [DataRow(CompositionEasing.Linear, false)] [DataRow(CompositionEasing.EaseIn, false)]
    [DataRow(CompositionEasing.EaseOut, false)] [DataRow(CompositionEasing.EaseInOut, false)]
    [DataRow(CompositionEasing.Linear, true)] [DataRow(CompositionEasing.EaseIn, true)]
    [DataRow(CompositionEasing.EaseOut, true)] [DataRow(CompositionEasing.EaseInOut, true)]
    public void ActualExpressionTextPreservesDelayRepeatReverseEasingAndNativeTerminal(CompositionEasing easing, bool reverse)
    {
        var curve = Curve(CompositionVisual.OffsetXProperty, easing: easing, repeat: 3, reverse: reverse, hold: true);
        var plan = new WinUICompositionGroupPlan(new(new[] { curve }, new[] { new IndependentCompositionBaseline(curve.Property, -3) }), _ => 4);
        var end = curve.Delay.TotalMilliseconds + curve.Duration.TotalMilliseconds * 3 * (reverse ? 2 : 1);
        foreach (var milliseconds in new[] { 0d, 50, 100, 250, 300, 499, 501, 650, 899, 901, end - 1, end, end + 100 })
        {
            var active = Math.Max(0, milliseconds - 100); var complete = milliseconds >= end;
            var progress = complete ? reverse ? 0 : 1 : active % 400 / 400;
            if (!complete && reverse && (int)(active / 400) % 2 != 0) progress = 1 - progress;
            var eased = easing switch { CompositionEasing.EaseIn => progress * progress,
                CompositionEasing.EaseOut => 1 - (1 - progress) * (1 - progress),
                CompositionEasing.EaseInOut => progress < .5 ? 2 * progress * progress : 1 - 2 * (1 - progress) * (1 - progress), _ => progress };
            Assert.AreEqual((float)(2 + 8 * eased), Sample(plan.Members[0], (float)Math.Min(1, milliseconds / end)), .0001f, $"At {milliseconds}ms");
        }
    }

    [TestMethod]
    [DataRow(CompositionEasing.Linear)] [DataRow(CompositionEasing.EaseIn)]
    [DataRow(CompositionEasing.EaseOut)] [DataRow(CompositionEasing.EaseInOut)]
    public void AllAxesAndOpacityReadTheSameNativeProgressAcrossRepeatedReversedLegs(CompositionEasing easing)
    {
        var curves = new[] { Curve(CompositionVisual.OffsetXProperty, 0, 12, 500, 20, easing, 2, true, true),
            Curve(CompositionVisual.OffsetYProperty, 0, 24, 500, 20, easing, 2, true, true),
            Curve(CompositionVisual.OpacityProperty, 1, .4, 500, 20, easing, 2, true, true) };
        var plan = new WinUICompositionGroupPlan(new(curves, new[] { new IndependentCompositionBaseline(curves[0].Property, 3),
            new IndependentCompositionBaseline(curves[1].Property, 6), new IndependentCompositionBaseline(curves[2].Property, .8) }), _ => .8);
        for (var i = 0; i <= 100; i++)
        {
            var progress = i / 100f; var x = Sample(plan.Members[0], progress);
            Assert.AreEqual(2 * x, Sample(plan.Members[1], progress), .00001f);
            Assert.AreEqual(1 - x / 20, Sample(plan.Members[2], progress), .00001f);
        }
    }

    /// <summary>Springs and flings are key frame tracks on the same native clock.</summary>
    [TestMethod]
    [DataRow(1, false)] [DataRow(3, false)] [DataRow(2, true)]
    public void KeyFrameTracksMatchTheRequestOnEveryLegOfTheGroupClock(int repeat, bool reverse)
    {
        var frames = new IndependentKeyFrame[] { new(0, 2), new(.25, 30), new(.6, -4), new(1, 10) };
        var track = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, frames, TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(100), repeat, reverse, true);
        var plan = new WinUICompositionGroupPlan(new(new[] { Curve(CompositionVisual.OffsetYProperty, duration: 3000), track },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 7), new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 0) }), _ => 1);
        var member = plan.Members[1]; Assert.IsNull(plan.Members[0].TrackName); Assert.AreEqual("Track1", member.TrackName);
        Assert.AreEqual(0f, member.Track[0].Key); Assert.AreEqual(1f, member.Track[^1].Key);
        for (var i = 1; i < member.Track.Count; i++) Assert.IsTrue(member.Track[i].Key > member.Track[i - 1].Key, "Native key frames need ascending positions.");
        StringAssert.Contains(member.Expression, "clock.Track1");
        for (var time = 0; time < plan.Duration.TotalMilliseconds; time += 7)
        {
            var at = (float)(time / plan.Duration.TotalMilliseconds); var next = member.Track.Skip(1).First(frame => frame.Key >= at); var before = member.Track.Last(frame => frame.Key <= at);
            var value = next.Key == before.Key ? next.Value : before.Value + (next.Value - before.Value) * (at - before.Key) / (next.Key - before.Key);
            Assert.AreEqual(track.Sample(TimeSpan.FromMilliseconds(time), 7), value, .01, $"At {time} ms");
        }
        var many = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, frames, TimeSpan.FromMilliseconds(10), iterationCount: 300);
        Assert.ThrowsExactly<NotSupportedException>(() => new WinUICompositionGroupPlan(new(new[] { many }, new[] { new IndependentCompositionBaseline(many.Property, 0) }), _ => 0));
    }

    [TestMethod]
    public void MixedShortMembersRestoreOrHoldWithoutAnyUiCompletionCallback()
    {
        var plan = Plan(); var native = new Native(); var session = new WinUICompositionGroupSession(plan, native); session.Start();
        native.Progress = .6f;
        Assert.AreEqual(10f, Sample(plan.Members[0], native.Progress));
        Assert.IsTrue(Sample(plan.Members[1], native.Progress) > 4);
        native.Progress = 1;
        Assert.AreEqual(12f, Sample(plan.Members[1], native.Progress));
        Assert.AreEqual(.8f, Sample(plan.Members[2], native.Progress));
        Assert.IsFalse(session.IsCompleted, "Native terminal values must not depend on UI delivery.");
        session.Dispose(); Assert.IsTrue(session.IsCanceled); Assert.AreEqual(2f, native.State);
        foreach (var member in plan.Members) Assert.AreEqual((float)member.Baseline, Sample(member, native.Progress, native.State));
    }

    [TestMethod]
    public void StartsPausedInstallsZeroWithoutStartingClockAndFirstResumeStartsOnlyOneClock()
    {
        var native = new Native(); var session = new WinUICompositionGroupSession(Plan(true), native); session.Start();
        Assert.IsTrue(session.IsPaused); Assert.AreEqual(0, native.Starts); Assert.AreEqual(1f, native.State);
        session.Pause(); Assert.AreEqual(0, native.Pauses);
        session.Resume(); session.Resume(); Assert.AreEqual(1, native.Starts); Assert.IsFalse(session.IsPaused);
        session.Pause(); session.Pause(); session.Resume(); Assert.AreEqual(1, native.Pauses); Assert.AreEqual(1, native.Resumes);
        session.Dispose();
    }

    [TestMethod]
    public void CompleteOnlyNotifiesOnceAndCompletedHeldMembersStayOwnedUntilCancel()
    {
        var native = new Native(); var session = new WinUICompositionGroupSession(Plan(), native); session.Start(); var count = 0;
        session.Completed += (_, _) => count++; native.Complete!(); native.Complete();
        Assert.AreEqual(1, count); Assert.IsTrue(session.IsCompleted); Assert.AreEqual(0, native.Releases); Assert.AreEqual(0, native.Restores);
        session.Pause(); session.Resume(); Assert.AreEqual(0, native.Pauses); Assert.AreEqual(0, native.Resumes);
        session.Dispose(); session.Dispose(); Assert.AreEqual(1, native.Releases); Assert.AreEqual(1, native.Restores); Assert.AreEqual(1, native.Detaches);
        native.Complete(); Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void OldCompletionAndObserverErrorsCannotCancelAnotherGroup()
    {
        var native = new Native(); var session = new WinUICompositionGroupSession(Plan(), native); session.Start();
        var error = new InvalidOperationException("observer"); session.Completed += (_, _) => throw error;
        native.Complete!(); Assert.AreSame(error, native.Reported); Assert.IsFalse(session.IsCanceled);
        session.Dispose(); var count = 0;
        var nextNative = new Native(); var next = new WinUICompositionGroupSession(Plan(), nextNative); next.Start(); next.Completed += (_, _) => count++;
        native.Complete(); Assert.AreEqual(0, count); Assert.IsFalse(next.IsCompleted); Assert.IsFalse(next.IsCanceled);
        nextNative.Complete!(); Assert.AreEqual(1, count); next.Dispose();
    }

    [TestMethod]
    [DataRow("Prepare")] [DataRow("Install")] [DataRow("StartClock")] [DataRow("Activate")]
    public void InitialFailureRestoresPreviousHiddenStateAndReleasesWithoutPublishingPartialGroup(string step)
    {
        var native = new Native(); var error = new InvalidOperationException(step); native.Errors.Add(step, error);
        var session = new WinUICompositionGroupSession(Plan(), native);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(session.Start));
        Assert.IsTrue(session.IsCanceled); Assert.AreEqual(0f, native.State); Assert.IsTrue(native.RestoredPrevious);
        Assert.AreEqual(1, native.Releases); Assert.AreEqual(1, native.Detaches);
        foreach (var member in Plan().Members) Assert.AreEqual((float)member.Previous, Sample(member, .5f, native.State));
    }

    [TestMethod]
    [DataRow("Restore")] [DataRow("Release")]
    public void InitialCleanupFailureRetiresLayerAndPreservesOriginalDiagnostic(string step)
    {
        var native = new Native(); var first = new InvalidOperationException("install"); native.Errors.Add("Install", first);
        native.Errors.Add(step, new InvalidOperationException("cleanup"));
        var session = new WinUICompositionGroupSession(Plan(), native);
        Assert.AreSame(first, Assert.Throws<InvalidOperationException>(session.Start));
        Assert.IsTrue(native.Retired); Assert.AreEqual(1, native.Releases); Assert.AreEqual(1, native.Detaches);
    }

    [TestMethod]
    [DataRow("PauseClock")] [DataRow("ResumeClock")] [DataRow("DeferredStartClock")] [DataRow("Check")]
    public void RuntimeFailureRetiresWholeLayerAndCleansUpClockEvenWhenUiIsStale(string step)
    {
        var native = new Native(); var session = new WinUICompositionGroupSession(Plan(step == "DeferredStartClock"), native); session.Start();
        if (step == "ResumeClock") session.Pause();
        var error = new InvalidOperationException(step); native.Errors.Add(step == "DeferredStartClock" ? "StartClock" : step, error);
        Action operation = step is "ResumeClock" or "DeferredStartClock" ? session.Resume : session.Pause;
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(operation));
        Assert.IsTrue(native.Retired); Assert.IsTrue(session.IsCanceled); Assert.IsFalse(session.IsPaused);
        Assert.AreEqual(1, native.Releases); Assert.AreEqual(1, native.Detaches);
    }

    [TestMethod]
    [DataRow("Restore")] [DataRow("Release")]
    public void CancelFailureStillAttemptsReleaseAndDetachAndRetiresEveryMember(string step)
    {
        var native = new Native(); var session = new WinUICompositionGroupSession(Plan(), native); session.Start();
        native.Errors.Add(step, new InvalidOperationException(step)); Assert.Throws<InvalidOperationException>(session.Dispose);
        Assert.IsTrue(native.Retired); Assert.AreEqual(1, native.Releases); Assert.AreEqual(1, native.Detaches); Assert.IsTrue(session.IsCanceled);
    }

    [TestMethod]
    public void WrongThreadRejectsControlWithoutTouchingNativeState()
    {
        var native = new Native(); var session = new WinUICompositionGroupSession(Plan(), native); session.Start();
        native.Errors.Add("Thread", new InvalidOperationException("wrong thread")); Assert.Throws<InvalidOperationException>(session.Pause);
        Assert.IsFalse(session.IsCanceled); Assert.IsFalse(native.Retired); Assert.AreEqual(0, native.Releases);
        native.Errors.Clear(); session.Dispose();
    }

    [TestMethod]
    public void PlatformLimitsRejectUnsupportedClocksBeforeNativeOwnershipAndPreserveSmallLegalClock()
    {
        WinUICompositionGroupPlan One(TimeSpan duration) => new(new(new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 1, duration) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 0) }), _ => 0);
        Assert.Throws<NotSupportedException>(() => One(TimeSpan.FromTicks(1)));
        Assert.Throws<NotSupportedException>(() => One(TimeSpan.FromDays(24) + TimeSpan.FromTicks(1)));
        Assert.AreEqual(TimeSpan.FromMilliseconds(1), One(TimeSpan.FromMilliseconds(1)).Duration);
        Assert.AreEqual(TimeSpan.FromDays(24), One(TimeSpan.FromDays(24)).Duration);
        Assert.Throws<NotSupportedException>(() => new WinUICompositionGroupPlan(new(new[] { Curve(CompositionVisual.OffsetXProperty, duration: 1, delay: 0),
            Curve(CompositionVisual.OffsetYProperty, duration: 2000000, delay: 0) }, new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 0),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 0) }), _ => 0));
        var guarantees = (IndependentCompositionGroupGuarantees)(int)typeof(WinUICompositionGroupPlan).GetField(nameof(WinUICompositionGroupPlan.Guarantees),
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetRawConstantValue()!;
        Assert.AreEqual((IndependentCompositionGroupGuarantees)31, guarantees);
        Assert.AreEqual(IndependentCompositionGroupGuarantees.None, guarantees & IndependentCompositionGroupGuarantees.ExactTranslationPixels);
    }

    private sealed class Native : IWinUICompositionGroupNative
    {
        internal readonly Dictionary<string, Exception> Errors = new();
        internal Action? Complete;
        internal float Progress, State;
        internal int Starts, Pauses, Resumes, Restores, Releases, Detaches;
        internal bool Retired, RestoredPrevious;
        internal Exception? Reported;
        private void Step(string step) { if (Errors.TryGetValue(step, out var error)) throw error; }
        public void Check(bool threadOnly = false) => Step(threadOnly ? "Thread" : "Check");
        public void Prepare(WinUICompositionGroupPlan plan, Action completed) { Complete = completed; Step("Prepare"); }
        public void Install() => Step("Install");
        public void Activate() { Step("Activate"); State = 1; }
        public void StartClock() { Starts++; Step("StartClock"); }
        public void PauseClock() { Pauses++; Step("PauseClock"); }
        public void ResumeClock() { Resumes++; Step("ResumeClock"); }
        public void Restore(bool previous) { Restores++; RestoredPrevious = previous; Step("Restore"); State = previous ? 0 : 2; }
        public void Release() { Releases++; Step("Release"); }
        public void Retire() { Retired = true; Step("Retire"); }
        public void Detached() { Detaches++; Step("Detached"); }
        public void Report(Exception error) { Reported = error; }
    }
}
