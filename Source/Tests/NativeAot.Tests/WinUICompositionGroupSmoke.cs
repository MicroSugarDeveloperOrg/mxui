using MicroSugar.Mxui.CompositionTestSupport;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.AotSmoke;

// This validates the same production plan/session under strict NativeAOT. The adapter
// seam is a fixture, NOT a running Windows App SDK compositor or WinUI raster test.
internal static class WinUICompositionGroupSmoke
{
    internal static void Verify()
    {
        var group = new IndependentCompositionAnimationGroup(new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 2, 10, TimeSpan.FromMilliseconds(200), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 4, 20, TimeSpan.FromMilliseconds(400), CompositionEasing.EaseInOut,
                TimeSpan.FromMilliseconds(100), 2, true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, .2, .8, TimeSpan.FromMilliseconds(600), holdFinalValue: true)
        }, new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, -4),
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, -2) }, true);
        var plan = new WinUICompositionGroupPlan(group, property => property == CompositionVisual.OpacityProperty ? 0 : 4);
        var native = new Native(); var session = new WinUICompositionGroupSession(plan, native); session.Start();
        Require(session.IsPaused && native.Starts == 0, "Paused zero must not start a clock.");
        foreach (var member in plan.Members)
            Require(Sample(member, 0, 1) == member.Parameters.Single(p => p.Key == "fromValue").Value, "From during delay.");
        session.Resume(); session.Pause(); session.Resume();
        Require(native.Starts == 1 && native.Pauses == 1 && native.Resumes == 1, "One native clock controls the group.");
        Require(Sample(plan.Members[0], 1, 1) == 10 && Sample(plan.Members[1], 1, 1) == -4 && Sample(plan.Members[2], 1, 1) == .8f,
            "Mixed fill/no-fill must settle without UI completion.");
        Require(!session.IsCompleted && native.Releases == 0, "Native fill is not managed callback state.");
        var count = 0; session.Completed += (_, _) => count++; native.Complete!(); native.Complete();
        Require(count == 1 && session.IsCompleted && native.Releases == 0, "Complete only notifies and retains ownership.");
        session.Dispose(); session.Dispose();
        Require(native.State == 2 && native.Releases == 1, "Cancel restores all baselines and releases once.");
        foreach (var member in plan.Members) Require(Sample(member, .5f, native.State) == (float)member.Baseline, "Baseline gate.");
        native.Complete(); Require(count == 1, "Old notification isolation.");
        var failed = new Native { FailStart = true }; var failedSession = new WinUICompositionGroupSession(plan, failed); failedSession.Start();
        try { failedSession.Resume(); throw new InvalidOperationException("Expected native failure."); }
        catch (NotSupportedException) { }
        Require(failedSession.IsCanceled && failed.Retired && failed.Releases == 1, "Failed deferred start retires whole layer.");
        Require(WinUICompositionGroupPlan.Guarantees == (IndependentCompositionGroupGuarantees)31, "No raster-equivalence declaration.");
    }
    private static float Sample(WinUICompositionGroupPlan.Member member, float progress, float state)
        => WinUICompositionExpressionEvaluator.Evaluate(member.Expression, member.Parameters, progress, state);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class Native : IWinUICompositionGroupNative
    {
        internal Action? Complete;
        internal bool FailStart, Retired;
        internal int Starts, Pauses, Resumes, Releases;
        internal float State;
        public void Check(bool threadOnly = false) { }
        public void Prepare(WinUICompositionGroupPlan plan, Action completed) => Complete = completed;
        public void Install() { }
        public void Activate() => State = 1;
        public void StartClock() { Starts++; if (FailStart) throw new NotSupportedException("fixture native failure"); }
        public void PauseClock() => Pauses++;
        public void ResumeClock() => Resumes++;
        public void Restore(bool previous) => State = previous ? 0 : 2;
        public void Release() => Releases++;
        public void Retire() => Retired = true;
        public void Detached() { }
        public void Report(Exception error) => throw new InvalidOperationException("Unexpected observer error.", error);
    }
}
