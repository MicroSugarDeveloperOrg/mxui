using MicroSugar.Mxui.Animations;
using System.Diagnostics;

namespace MicroSugar.Mxui.Rendering.Composition;

internal static class MotionTracks
{
    internal static IndependentDoubleAnimation? Spring(IndependentSpringAnimation motion, double scale)
    {
        var p = motion.Parameters;
        var end = p.MaximumDuration.Ticks;
        var omega = 2 * Math.PI * p.Frequency;
        bool opacity = motion.Property == CompositionVisual.OpacityProperty;
        double tolerance = opacity ? .002 : motion.Property == CompositionVisual.RotationAngleProperty ? .05 : .1 / scale;
        SpringMotionSample State(long ticks) => motion.Sample(motion.Delay + TimeSpan.FromTicks(ticks));
        double Clamp(double x) => opacity ? Math.Max(0, Math.Min(1, x)) : x;
        // For a damped spring mechanical energy cannot increase. Bound both displacement
        // and curvature on the interval from the energy at its left endpoint.
        double Radius(SpringMotionSample s)
        {
            var x = s.Position - motion.To;
            var v = s.Velocity / omega;
            return Math.Sqrt(x * x + v * v);
        }
        if (motion.SettleAtTolerance)
        {
            long step = Math.Max(1, (long)(TimeSpan.TicksPerSecond / Math.Max(240, 32 * p.Frequency)));
            for (long t = 0, i = 0; t < end && i < 16384; i++, t += step)
            {
                var s = State(t);
                if (Math.Abs(s.Position - motion.To) <= p.PositionTolerance && Math.Abs(s.Velocity) <= p.VelocityTolerance)
                { end = Math.Max(1, t); break; }
            }
        }
        var frames = new List<IndependentKeyFrame> { new(0, Clamp(motion.From)) };
        bool Add(long a, long b, SpringMotionSample start, SpringMotionSample finish)
        {
            if (frames.Count >= IndependentDoubleAnimation.MaximumKeyFrames) return false;
            var radius = Radius(start);
            var span = omega * TimeSpan.FromTicks(b - a).TotalSeconds;
            var error = radius * Math.Sqrt(1 + 4 * p.DampingRatio * p.DampingRatio) * span * span / 8;
            // Clamping the physical chord and interpolating the clamped ends differ
            // only if the chord crosses a clamp boundary.
            double x = start.Position, y = finish.Position;
            if (opacity)
            {
                foreach (var edge in new[] { 0d, 1d })
                    if (Math.Min(x,y) < edge && Math.Max(x,y) > edge)
                        error += Math.Abs(Clamp(x) + (Clamp(y) - Clamp(x)) * ((edge - x) / (y - x)) - edge);
            }
            if (b == end) error += Math.Abs(Clamp(y) - motion.To);
            if (error > tolerance && 2 * radius > tolerance)
            {
                long mid = a + (b - a) / 2;
                if (mid == a) return false;
                var sample = State(mid);
                return Add(a, mid, start, sample) && Add(mid, b, sample, finish);
            }
            frames.Add(new((double)b / end, b == end ? motion.To : Clamp(y)));
            return true;
        }
        // Sample() snaps to the target at MaximumDuration. Check the left limit too.
        var last = SpringMotion.Evaluate(motion.From, motion.Velocity, motion.To, p, TimeSpan.FromTicks(end));
        return Add(0, end, State(0), last) ? new(motion.Property, frames, TimeSpan.FromTicks(end), motion.Delay, holdFinalValue: true) : null;
    }

    internal static IndependentDoubleAnimation? Scroll(IndependentScrollAnimation motion, bool horizontal, double scale)
    {
        long end = 1;
        bool Done(long t)
        {
            var s = motion.Sample(TimeSpan.FromTicks(t));
            return s.NeedsContent || s.IsCompleted;
        }
        while (!Done(end))
        {
            if (end > long.MaxValue / 2) return null;
            end *= 2;
        }
        long low = 0;
        while (end - low > 1)
        {
            long mid = low + (end - low) / 2;
            if (Done(mid)) end = mid; else low = mid;
        }
        double Value(long t)
        {
            var offset = motion.Sample(TimeSpan.FromTicks(t)).Offset;
            return horizontal ? motion.Window.X - offset.X : motion.Window.Y - offset.Y;
        }
        var frames = new List<IndependentKeyFrame> { new(0, Value(0)) };
        bool Add(long a, long b, double x, double y)
        {
            if (frames.Count >= IndependentDoubleAnimation.MaximumKeyFrames) return false;
            long mid = a + (b - a) / 2;
            if (mid != a)
            {
                var z = Value(mid);
                // Each axis is monotone with decreasing speed, including after clamping.
                // The chord error is concave up to sign; bound its peak by the two secants.
                var f = (double)(mid - a) / (b - a);
                if (Math.Abs(z - x - (y - x) * f) * scale > .1 * Math.Min(f, 1 - f))
                    return Add(a, mid, x, z) && Add(mid, b, z, y);
            }
            frames.Add(new((double)b / end, y));
            return true;
        }
        return Add(0, end, Value(0), Value(end)) ? new(horizontal ? CompositionVisual.OffsetXProperty :
            CompositionVisual.OffsetYProperty, frames, TimeSpan.FromTicks(end), holdFinalValue: true) : null;
    }
}

internal interface IDeferredMotionLayer
{
    IIndependentSpringAnimation StartDeferred(IndependentSpringAnimation request, double scale);
}

internal sealed class ClockSpring : IIndependentSpringStateAnimation
{
    private readonly IIndependentCompositionLayer _layer;
    private readonly double _scale;
    private readonly Stopwatch _clock = new();
    private IndependentSpringAnimation _motion;
    private IIndependentCompositionAnimation _handle;
    internal ClockSpring(IIndependentCompositionLayer layer, IndependentSpringAnimation motion, double scale, IndependentDoubleAnimation track)
    {
        _layer = layer;
        _motion = motion;
        _scale = scale;
        _handle = layer.StartAnimation(track);
        _clock.Start();
        _handle.Completed += Finished;
    }
    public bool IsPaused => _handle.IsPaused;
    public bool IsCanceled => _handle.IsCanceled;
    public bool IsCompleted => _handle.IsCompleted;
    public event EventHandler? Completed;
    private void Finished(object? sender, EventArgs args) => Completed?.Invoke(this, args);
    public SpringMotionSample CurrentState => IsCompleted ? new(_motion.To, 0) : _motion.Sample(_clock.Elapsed);
    public TimeSpan RemainingDelay => _clock.Elapsed < _motion.Delay ? _motion.Delay - _clock.Elapsed : TimeSpan.Zero;
    public void Pause() { _handle.Pause(); _clock.Stop(); }
    public void Resume() { _handle.Resume(); _clock.Start(); }
    public void Retarget(double target)
    {
        var elapsed = _clock.Elapsed;
        var s = IsCompleted ? new SpringMotionSample(_motion.To, 0) : _motion.Sample(elapsed);
        var next = new IndependentSpringAnimation(_motion.Property, s.Position, target, _motion.Parameters, s.Velocity,
            elapsed < _motion.Delay ? _motion.Delay - elapsed : TimeSpan.Zero, _motion.SettleAtTolerance);
        var track = MotionTracks.Spring(next, _scale) ?? throw new NotSupportedException("Spring exceeds the key frame budget.");
        bool paused = IsPaused;
        _handle.Completed -= Finished;
        // Cancelling writes the baseline: never let a frame show it.
        _layer.InOneCommit(() => { _handle.Dispose(); _handle = _layer.StartAnimation(track); });
        _motion = next;
        _clock.Restart();
        _handle.Completed += Finished;
        if (paused) Pause();
    }
    public void Dispose() { _clock.Stop(); _handle.Completed -= Finished; _handle.Dispose(); }
}
