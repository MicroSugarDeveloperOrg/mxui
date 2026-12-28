namespace MicroSugar.Mxui.Animations;

/// <summary>UI-thread playback contract shared by drawing and composition. Zero repeats means forever.</summary>
public interface IAnimationController : IDisposable
{
    bool IsPaused { get; }
    bool IsCompleted { get; }
    bool IsCanceled { get; }
    TimeSpan Position { get; }
    double SpeedRatio { get; set; }
    Task Completion { get; }
    void Pause();
    void Resume();
    void Seek(TimeSpan position);
}

/// <summary>Deterministic frame-delta transport. No timers, background mutation or per-frame tasks.</summary>
public abstract class AnimationPlayback : IAnimationController
{
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action<Action> _dispatch;
    private double _fraction, _speed = 1;
    private bool _notified;
    public bool IsPaused { get; private set; }
    public bool IsCompleted { get; private set; }
    public bool IsCanceled { get; private set; }
    public TimeSpan Position { get; private set; }
    public TimeSpan TotalDuration { get; }
    public bool IsInfinite { get; }
    public Task Completion => _completion.Task;
    public event EventHandler? Completed;
    public double SpeedRatio
    {
        get => _speed;
        set
        {
            CheckPlaybackAccess();
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0 || value > 1000)
                throw new ArgumentOutOfRangeException(nameof(value));
            _speed = value;
        }
    }
    protected AnimationPlayback(TimeSpan duration, bool infinite, Action<Action> dispatch)
    { TotalDuration = duration; IsInfinite = infinite; _dispatch = dispatch; }
    protected abstract void CheckPlaybackAccess();
    protected abstract void Sample(TimeSpan position);
    protected abstract void RequestFrame();
    public void Pause() { CheckPlaybackAccess(); IsPaused = true; }
    public void Resume()
    { CheckPlaybackAccess(); if (!IsPaused) return; IsPaused = false; if (!IsCompleted) RequestFrame(); }
    public void Seek(TimeSpan position)
    {
        CheckPlaybackAccess();
        if (position < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(position));
        if (IsCompleted) throw new InvalidOperationException("A completed animation cannot be restarted; start a new animation.");
        Position = !IsInfinite && position > TotalDuration ? TotalDuration : position;
        _fraction = 0;
        Sample(Position);
        FinishIfNeeded();
        if (!IsCanceled) RequestFrame();
    }
    protected void AdvancePlayback(TimeSpan delta)
    {
        if (IsCompleted || IsCanceled || IsPaused) return;
        var scaled = delta.Ticks * _speed + _fraction;
        var available = long.MaxValue - Position.Ticks;
        var ticks = scaled >= available ? available : (long)scaled;
        _fraction = scaled >= available ? 0 : scaled - ticks;
        var next = Position.Ticks + ticks;
        Position = TimeSpan.FromTicks(!IsInfinite && next > TotalDuration.Ticks ? TotalDuration.Ticks : next);
        Sample(Position);
        FinishIfNeeded();
    }
    private void FinishIfNeeded()
    {
        if (IsInfinite || Position < TotalDuration || IsCanceled || IsCompleted) return;
        IsCompleted = true;
        _dispatch(() =>
        {
            if (IsCanceled || _notified) return;
            _notified = true;
            _completion.TrySetResult(true);
            var handlers = Completed; Completed = null;
            handlers?.Invoke(this, EventArgs.Empty);
            OnPlaybackEnded(false);
        });
    }
    protected void CancelPlayback()
    {
        var reportEnd = !IsCanceled && !_notified;
        IsCanceled = true; Completed = null; _completion.TrySetCanceled();
        if (reportEnd) OnPlaybackEnded(!IsCompleted);
    }
    /// <summary>Called once when playback ends: after completion is delivered, or when it is canceled first.</summary>
    protected virtual void OnPlaybackEnded(bool canceled) { }
    public abstract void Dispose();
}

/// <summary>Owns already-started handles; seeking uses one timestamp, never a timer per child.</summary>
public sealed class AnimationGroup : IAnimationController
{
    private readonly IAnimationController[] _children;
    public IReadOnlyList<IAnimationController> Children { get; }
    public bool IsPaused => _children.All(c => c.IsPaused);
    public bool IsCompleted => _children.All(c => c.IsCompleted);
    public bool IsCanceled => _children.Any(c => c.IsCanceled);
    public TimeSpan Position => _children.Max(c => c.Position);
    public Task Completion { get; }
    public double SpeedRatio
    { get => _children[0].SpeedRatio; set { foreach (var child in _children) child.SpeedRatio = value; } }
    public AnimationGroup(params IAnimationController[] children)
    {
        if (children is null || children.Length == 0 || children.Length > 256 || children.Any(c => c is null))
            throw new ArgumentException("An animation group needs live children.", nameof(children));
        _children = (IAnimationController[])children.Clone();
        Children = Array.AsReadOnly(_children);
        Completion = Task.WhenAll(_children.Select(c => c.Completion));
    }
    public void Pause() { foreach (var child in _children) child.Pause(); }
    public void Resume() { foreach (var child in _children) child.Resume(); }
    public void Seek(TimeSpan position)
    {
        if (position < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(position));
        foreach (var child in _children) if (!child.IsCompleted) child.Seek(position);
    }
    public void Dispose()
    {
        List<Exception>? errors = null;
        foreach (var child in _children) try { child.Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors is not null) throw new AggregateException("Failed to release animation group.", errors);
    }
}
