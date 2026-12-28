using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Disposing cancels and restores the pre-animation presentation value.
/// Completion runs on the owning UI thread; no callback survives session disposal.</summary>
public sealed class CompositionAnimationHandle : IAnimationController
{
    public long Id { get; }
    internal CompositionVisual Visual { get; }
    internal CompositionProperty<double> Property { get; }
    internal CompositionDoubleKeyFrameAnimation.FrozenTimeline Timeline { get; }
    internal double BaseValue { get; }
    internal long Elapsed { get; set; }
    public bool IsCompleted { get; internal set; }
    public bool IsCanceled { get; internal set; }
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private double _speed = 1, _fraction;
    public bool IsPaused { get; private set; }
    public TimeSpan Position => TimeSpan.FromTicks(Elapsed);
    public Task Completion => _completion.Task;
    public double SpeedRatio
    {
        get => _speed;
        set { Check(); if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0 || value > 1000) throw new ArgumentOutOfRangeException(nameof(value)); _speed = value; Visual.Compositor.Invalidate(); }
    }
    private void Check() { Visual.CheckAccess(); if (IsCanceled) throw new ObjectDisposedException(nameof(CompositionAnimationHandle)); }
    public void Pause() { Check(); IsPaused = true; Visual.Compositor.Invalidate(); }
    public void Resume() { Check(); IsPaused = false; Visual.Compositor.Invalidate(); }
    public void Seek(TimeSpan position)
    {
        Check();
        if (position < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(position));
        if (IsCompleted) throw new InvalidOperationException("Start a new animation to restart completed playback.");
        Elapsed = Math.Min(position.Ticks, Timeline.TotalDuration.Ticks); _fraction = 0;
        Visual.Compositor.SampleAnimation(this);
        if (!IsCanceled && !Visual.Compositor.IsDisposed) Visual.Compositor.Invalidate();
    }
    internal void Advance(TimeSpan delta)
    {
        var scaled = delta.Ticks * _speed + _fraction;
        var room = long.MaxValue - Elapsed;
        var ticks = scaled >= room ? room : (long)scaled;
        _fraction = scaled >= room ? 0 : scaled - ticks;
        Elapsed = Math.Min(Timeline.TotalDuration.Ticks, Elapsed + ticks);
    }
    public event EventHandler? Completed;
    internal CompositionAnimationHandle(long id, CompositionVisual visual, CompositionProperty<double> property,
        CompositionDoubleKeyFrameAnimation.FrozenTimeline timeline, double baseValue)
    { Id = id; Visual = visual; Property = property; Timeline = timeline; BaseValue = baseValue; }
    internal void RaiseCompleted() { _completion.TrySetResult(true); Completed?.Invoke(this, EventArgs.Empty); }
    internal void ReleaseCallbacks() { Completed = null; if (IsCanceled) _completion.TrySetCanceled(); }
    public void Dispose()
    {
        if (IsCanceled || Visual.Compositor.IsDisposed) return;
        Visual.Compositor.Cancel(this, restore: true);
    }
}
