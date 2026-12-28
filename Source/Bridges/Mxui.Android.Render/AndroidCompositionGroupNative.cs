using global::Android.Animation;
using global::Android.Views.Animations;
using global::Android.Widget;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Android.Rendering;

internal interface IAndroidCompositionGroupTarget
{
    void Check(bool threadOnly = false);
    bool IsDisposed { get; }
    float NativeValue(CompositionProperty<double> property, double value);
    void Write(CompositionProperty<double> property, double value);
    void Remember(CompositionProperty<double> property, double value);
    void Atomic(Action changes);
    void Retire();
    void Detached(AndroidCompositionGroupSession session);
    void Post(Action callback);
    void Report(Exception error);
}

// API 26+ AnimatorSet owns a native play-time graph and pulses all children from it.
// No managed UpdateListener/evaluator, scene Tick, timer, or per-frame JNI callback.
internal sealed class AndroidCompositionGroupNative(IAndroidCompositionGroupTarget target, ImageView image) : IAndroidCompositionGroupNative
{
    private AndroidCompositionGroupPlan? _plan;
    private AnimatorSet? _root;
    private readonly List<Animator> _owned = new();
    private Listener? _listener;
    private volatile bool _released;
    public void Check(bool threadOnly = false) => target.Check(threadOnly);
    public void Atomic(Action changes) => target.Atomic(changes);
    public void Prepare(AndroidCompositionGroupPlan plan, Action completed)
    {
        _plan = plan; _root = Own(new AnimatorSet());
        // Zero-delay sentinel comes FIRST: PlayTogether's first child's delay must
        // never accidentally shift every other member. Do not set root Duration:
        // that would override every child's independent duration.
        var clock = Own(ValueAnimator.OfFloat(0, 1) ?? throw new InvalidOperationException("Native clock creation failed."));
        clock.SetDuration(plan.Duration);
        using (var linear = new LinearInterpolator()) clock.SetInterpolator(linear);
        var children = new List<Animator> { clock };
        foreach (var member in plan.Members)
        {
            var request = member.Request;
            var curve = Own(CreateCurve(image, member.Name, request, value => Convert(member, value)));
            curve.SetDuration(member.Duration); curve.StartDelay = member.Delay;
            curve.RepeatCount = member.RepeatCount;
            curve.RepeatMode = request.AutoReverse ? ValueAnimatorRepeatMode.Reverse : ValueAnimatorRepeatMode.Restart;
            using (var easing = request.Easing switch
            {
                CompositionEasing.EaseIn => new PathInterpolator(.55f, .085f, .68f, .53f),
                CompositionEasing.EaseOut => new PathInterpolator(.25f, .46f, .45f, .94f),
                CompositionEasing.EaseInOut => new PathInterpolator(.455f, .03f, .515f, .955f),
                _ => new PathInterpolator(0, 0, 1, 1)
            }) curve.SetInterpolator(easing);
            if (request.HoldFinalValue) children.Add(curve);
            else
            {
                // Restoration is a native zero-duration step, NOT an OnAnimationEnd
                // managed write. A completed short member stays at its baseline.
                var restore = Own(ObjectAnimator.OfFloat(image, member.Name, Convert(member, member.Baseline), Convert(member, member.Baseline))
                    ?? throw new InvalidOperationException("Native restore animator creation failed."));
                restore.SetDuration(0);
                var sequence = Own(new AnimatorSet()); sequence.PlaySequentially(curve, restore); children.Add(sequence);
            }
        }
        _root.PlayTogether(children.ToArray());
        _listener = new Listener(() =>
        {
            if (_released) return;
            try
            {
                target.Post(() =>
                {
                    if (_released || target.IsDisposed) return;
                    try { target.Check(); }
                    catch (Exception error) { try { target.Retire(); } catch { } target.Report(error); return; }
                    completed();
                });
            }
            catch (Exception error) { target.Report(error); }
        });
        _root.AddListener(_listener);
    }
    internal static ObjectAnimator CreateCurve(ImageView image, string name, IndependentDoubleAnimation request,
        Func<double, float> convert)
    {
        if (request.KeyFrames.Count == 0)
            return ObjectAnimator.OfFloat(image, name, convert(request.From), convert(request.To))
                ?? throw new InvalidOperationException("Native animator creation failed.");

        // Keep each fraction: OfFloat(values) would space the samples uniformly.
        var frames = new Keyframe[request.KeyFrames.Count];
        try
        {
            for (int i = 0; i < frames.Length; i++)
            {
                var point = request.KeyFrames[i];
                frames[i] = Keyframe.OfFloat((float)point.Progress, convert(point.Value))
                    ?? throw new InvalidOperationException("Native keyframe creation failed.");
            }
            using var holder = PropertyValuesHolder.OfKeyframe(name, frames)
                ?? throw new InvalidOperationException("Native property creation failed.");
            return ObjectAnimator.OfPropertyValuesHolder(image, holder)
                ?? throw new InvalidOperationException("Native animator creation failed.");
        }
        finally { foreach (var frame in frames) frame?.Dispose(); }
    }

    private T Own<T>(T animator) where T : Animator { _owned.Add(animator); return animator; }
    private float Convert(AndroidCompositionGroupPlan.Member member, double value)
    {
        var result = target.NativeValue(member.Property, value);
        if (!float.IsFinite(result)) throw new NotSupportedException("Unrepresentable native float value.");
        return result;
    }
    public void Install(bool paused)
    {
        foreach (var member in _plan!.Members) target.Write(member.Property, member.Request.From);
        if (!paused) Start();
    }
    public void Start() => _root!.Start();
    public void Pause() => _root!.Pause();
    public void Resume() => _root!.Resume();
    public void Restore(bool previous)
    {
        var steps = new List<Action> { () => _root?.Cancel() };
        if (_plan is not null && !target.IsDisposed)
            foreach (var member in _plan.Members) steps.Add(() =>
            {
                var value = previous ? member.Previous : member.Baseline;
                target.Write(member.Property, value); if (!previous) target.Remember(member.Property, value);
            });
        DrawingSessionCleanup.Run(steps.ToArray());
    }
    public void Release()
    {
        if (_released) return; _released = true;
        var objects = _owned.ToArray(); _owned.Clear(); var listener = _listener; _listener = null; _root = null;
        DrawingSessionCleanup.Run(() => DrawingSessionCleanup.Run(objects.Select<Animator, Action>(a => a.RemoveAllListeners).ToArray()),
            () => DrawingSessionCleanup.Run(objects.Select<Animator, Action>(a => a.Cancel).ToArray()),
            () => DrawingSessionCleanup.DisposeAll(objects), () => listener?.Dispose());
    }
    public void Retire() => target.Retire();
    public void Detached(AndroidCompositionGroupSession session) => target.Detached(session);
    public void Report(Exception error) => target.Report(error);
    private sealed class Listener(Action ended) : AnimatorListenerAdapter
    {
        private bool _canceled;
        public override void OnAnimationCancel(Animator? animation) => _canceled = true;
        public override void OnAnimationEnd(Animator? animation) { if (!_canceled) ended(); }
    }
}
