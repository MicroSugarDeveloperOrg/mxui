using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

// TEST ONLY: source-linked native graph/plan/session against deterministic Android
// APIs. This is not JNI, Android's Looper/Animator implementation or device raster.
namespace MicroSugar.Mxui.CompositionTestSupport
{
    internal static class AndroidNativeDoubleRuntime
    {
        internal static long Now;
        internal static float DurationScale = 1;
        internal static bool MainThread = true;
        internal static readonly HashSet<Java.Lang.Object> Objects = new();
        internal static readonly List<string> Operations = new();
        internal static readonly Dictionary<string, Exception> Faults = new();
        internal static void Step(string name) { Operations.Add(name); if (Faults.Remove(name, out var error)) throw error; }
        internal static void Reset()
        {
            if (Objects.Count != 0) throw new InvalidOperationException("Android test native wrappers leaked.");
            Now = 100; MainThread = true; DurationScale = 1; Operations.Clear(); Faults.Clear();
        }
    }
    internal sealed class AndroidCompositionFixture : IAndroidCompositionGroupTarget, IDisposable
    {
        internal readonly global::Android.Widget.ImageView Image = new();
        internal readonly Dictionary<CompositionProperty<double>, double> Models = new();
        internal readonly Queue<Action> Callbacks = new();
        internal readonly List<double[]> Frames = new();
        internal AndroidCompositionGroupSession? Group;
        internal readonly double ScaleX, ScaleY;
        internal double OriginX, OriginY;
        internal int Paints = 1, Turns;
        internal bool Stale;
        internal bool SupportsGroup = true;
        internal Exception? Error;
        public bool IsDisposed { get; private set; }
        internal AndroidCompositionFixture(double x = 1, double y = 1) { ScaleX = x; ScaleY = y; }
        internal AndroidCompositionGroupSession Start(IndependentCompositionAnimationGroup request)
        {
            Check(); if (!SupportsGroup) throw new NotSupportedException("API 26+ required.");
            if (Group is not null) throw new InvalidOperationException("Idle required.");
            var plan = new AndroidCompositionGroupPlan(request, property => Models.GetValueOrDefault(property,
                property == CompositionVisual.OpacityProperty || property == CompositionVisual.ScaleXProperty || property == CompositionVisual.ScaleYProperty ? 1 : 0));
            var handle = new AndroidCompositionGroupSession(plan, new AndroidCompositionGroupNative(this, Image));
            Group = handle; handle.Start(); return handle;
        }
        internal void Pulse(long now)
        {
            AndroidNativeDoubleRuntime.Now = now;
            foreach (var root in AndroidNativeDoubleRuntime.Objects.OfType<global::Android.Animation.AnimatorSet>().Where(set => set.Running).ToArray()) root.Pulse();
        }
        internal double[] Values() => new[] { ((double)Image.Values.GetValueOrDefault("translationX") - OriginX) / ScaleX,
            ((double)Image.Values.GetValueOrDefault("translationY") - OriginY) / ScaleY, Image.Values.GetValueOrDefault("alpha", 1) };
        internal void Drain() { while (Callbacks.TryDequeue(out var callback)) callback(); }
        internal void ChangeGeneration() { Stale = true; Retire(); }
        public void Check(bool threadOnly = false)
        {
            if (!AndroidNativeDoubleRuntime.MainThread) throw new InvalidOperationException("Main thread required.");
            if (!threadOnly) { if (IsDisposed) throw new ObjectDisposedException("layer"); if (Stale) throw new InvalidOperationException("Stale generation."); }
        }
        public float NativeValue(CompositionProperty<double> property, double value) => (float)(property == CompositionVisual.OffsetXProperty ? OriginX + value * ScaleX :
            property == CompositionVisual.OffsetYProperty ? OriginY + value * ScaleY : property == CompositionVisual.RotationAngleProperty ? value * 180 / Math.PI : value);
        public void Write(CompositionProperty<double> property, double value)
        {
            AndroidNativeDoubleRuntime.Step("Write:" + property.Name);
            var name = property.Name switch { "Opacity" => "alpha", "OffsetX" => "translationX", "OffsetY" => "translationY", "ScaleX" => "scaleX", "ScaleY" => "scaleY", _ => "rotation" };
            Image.Values[name] = NativeValue(property, value);
        }
        public void Remember(CompositionProperty<double> property, double value) => Models[property] = value;
        public void Atomic(Action changes)
        {
            AndroidNativeDoubleRuntime.Step("Atomic");
            try { changes(); }
            finally { Turns++; Frames.Add(IsDisposed ? Array.Empty<double>() : Values()); }
        }
        public void Retire() => Dispose();
        public void Detached(AndroidCompositionGroupSession session) { if (ReferenceEquals(Group, session)) Group = null; }
        public void Post(Action callback) { AndroidNativeDoubleRuntime.Step("Post"); Callbacks.Enqueue(callback); }
        public void Report(Exception error) => Error = error;
        public void Dispose()
        { Check(true); if (IsDisposed) return; IsDisposed = true; DrawingSessionCleanup.Run(() => Group?.Dispose(), Image.Dispose); }
    }
}
namespace Java.Lang
{
    internal class Object : IDisposable
    {
        private readonly string _kind;
        internal bool Disposed;
        protected Object(string kind) { _kind = kind; MicroSugar.Mxui.CompositionTestSupport.AndroidNativeDoubleRuntime.Objects.Add(this); }
        public virtual void Dispose()
        {
            if (Disposed) return; Disposed = true;
            MicroSugar.Mxui.CompositionTestSupport.AndroidNativeDoubleRuntime.Objects.Remove(this);
            MicroSugar.Mxui.CompositionTestSupport.AndroidNativeDoubleRuntime.Step("Dispose:" + _kind);
        }
    }
}
namespace Android.Widget
{
    internal sealed class ImageView() : Java.Lang.Object("image")
    { internal readonly Dictionary<string, float> Values = new(); }
}
namespace Android.Views.Animations
{
    internal class LinearInterpolator() : Java.Lang.Object("interpolator")
    { internal virtual double Evaluate(double x) => x; }
    internal sealed class PathInterpolator(float x1, float y1, float x2, float y2) : LinearInterpolator
    {
        internal override double Evaluate(double x)
        {
            double Cubic(double t, float a, float b) => 3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
            double lo = 0, hi = 1;
            for (var i = 0; i < 40; i++) { var mid = (lo + hi) / 2; if (Cubic(mid, x1, x2) < x) lo = mid; else hi = mid; }
            return Cubic((lo + hi) / 2, y1, y2);
        }
    }
}
namespace Android.Animation
{
    using Runtime = MicroSugar.Mxui.CompositionTestSupport.AndroidNativeDoubleRuntime;
    internal enum ValueAnimatorRepeatMode { Restart, Reverse }
    internal class AnimatorListenerAdapter() : Java.Lang.Object("listener")
    {
        public virtual void OnAnimationCancel(Animator? animator) { }
        public virtual void OnAnimationEnd(Animator? animator) { }
    }
    internal abstract class Animator(string kind) : Java.Lang.Object(kind)
    {
        internal long Duration = 300, StartDelay;
        internal readonly List<AnimatorListenerAdapter> Listeners = new();
        internal abstract long Total { get; }
        internal abstract void Evaluate(long time);
        internal void SetDuration(long value) { Runtime.Step("Duration"); Duration = value; }
        internal void AddListener(AnimatorListenerAdapter listener) { Runtime.Step("Listener"); Listeners.Add(listener); }
        internal void RemoveAllListeners() { Runtime.Step("RemoveListeners"); Listeners.Clear(); }
        internal virtual void Cancel()
        { Runtime.Step("Cancel"); foreach (var listener in Listeners.ToArray()) { listener.OnAnimationCancel(this); listener.OnAnimationEnd(this); } }
    }
    internal class ValueAnimator(string kind = "animator") : Animator(kind)
    {
        internal int RepeatCount;
        internal ValueAnimatorRepeatMode RepeatMode;
        internal Views.Animations.LinearInterpolator? Interpolator;
        internal static ValueAnimator OfFloat(params float[] values) { Runtime.Step("Clock"); return new(); }
        internal void SetInterpolator(Views.Animations.LinearInterpolator interpolator) { Runtime.Step("Interpolator"); Interpolator = interpolator; }
        internal override long Total => checked(StartDelay + Duration * ((long)RepeatCount + 1));
        internal override void Evaluate(long time) { }
    }
    internal sealed record Keyframe(float Fraction, float Value) : IDisposable
    {
        internal static Keyframe OfFloat(float fraction, float value) => new(fraction, value);
        public void Dispose() { }
    }
    internal sealed record PropertyValuesHolder(string Name, Keyframe[] Frames) : IDisposable
    {
        internal static PropertyValuesHolder OfKeyframe(string name, Keyframe[] frames) => new(name, frames);
        public void Dispose() { }
    }
    internal sealed class ObjectAnimator(Widget.ImageView image, string name, float from, float to) : ValueAnimator
    {
        private Keyframe[]? _frames;
        internal static ObjectAnimator OfPropertyValuesHolder(Widget.ImageView image, PropertyValuesHolder holder)
            => new(image, holder.Name, holder.Frames[0].Value, holder.Frames[^1].Value) { _frames = holder.Frames };
        internal readonly string Name = name;
        internal readonly Widget.ImageView Image = image;
        internal readonly float From = from, To = to;
        internal static ObjectAnimator OfFloat(Widget.ImageView image, string name, params float[] values)
        { Runtime.Step("Curve:" + name); return new(image, name, values[0], values[^1]); }
        internal override void Evaluate(long time)
        {
            if (time < StartDelay) return;
            var active = time - StartDelay; double phase;
            if (Duration == 0 || active >= Duration * ((long)RepeatCount + 1)) phase = RepeatMode == ValueAnimatorRepeatMode.Reverse && RepeatCount % 2 == 1 ? 0 : 1;
            else { phase = (double)(active % Duration) / Duration; if (RepeatMode == ValueAnimatorRepeatMode.Reverse && active / Duration % 2 == 1) phase = 1 - phase; }
            phase = Interpolator?.Evaluate(phase) ?? phase;
            if (_frames is null) Image.Values[Name] = (float)(From + (To - From) * phase);
            else
            {
                int i = 1;
                while (i < _frames.Length - 1 && _frames[i].Fraction < phase) i++;
                var a = _frames[i - 1]; var b = _frames[i];
                Image.Values[Name] = (float)(a.Value + (b.Value - a.Value) * (phase - a.Fraction) / (b.Fraction - a.Fraction));
            }
        }
    }
    internal sealed class AnimatorSet() : Animator("set")
    {
        internal Animator[] Children = Array.Empty<Animator>();
        internal bool Sequential, Running, Paused, Ended;
        private long _start, _elapsed;
        internal void PlayTogether(params Animator[] animators) { Runtime.Step("Together"); Children = animators; }
        internal void PlaySequentially(params Animator[] animators) { Runtime.Step("Sequence"); Children = animators; Sequential = true; }
        internal override long Total => StartDelay + (Sequential ? Children.Sum(child => child.Total) : Children.Max(child => child.Total));
        internal override void Evaluate(long time)
        {
            time -= StartDelay; if (time < 0) return;
            long offset = 0;
            foreach (var child in Children) { child.Evaluate(time - offset); if (Sequential) offset += child.Total; }
        }
        internal void Start()
        {
            Runtime.Step("Start"); Running = true; _start = Runtime.Now; _elapsed = 0;
            if (Runtime.DurationScale == 0) { Evaluate(Total); Complete(); }
            else Evaluate(0);
        }
        internal void Pulse()
        {
            if (!Running || Paused) return;
            var elapsed = Runtime.DurationScale == 0 ? Total : (long)((Runtime.Now - _start) / Runtime.DurationScale);
            Evaluate(elapsed); if (elapsed >= Total) Complete();
        }
        internal void Pause() { Runtime.Step("Pause"); if (!Running) return; _elapsed = (long)((Runtime.Now - _start) / Runtime.DurationScale); Paused = true; }
        internal void Resume() { Runtime.Step("Resume"); if (!Running || !Paused) return; _start = Runtime.Now - (long)(_elapsed * Runtime.DurationScale); Paused = false; }
        internal void Complete() { Running = false; Ended = true; foreach (var listener in Listeners.ToArray()) listener.OnAnimationEnd(this); }
        internal override void Cancel() { Running = false; Paused = false; base.Cancel(); }
    }
}
