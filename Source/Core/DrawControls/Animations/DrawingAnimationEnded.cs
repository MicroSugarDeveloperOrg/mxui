using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>An animation or property transition on an element stopped running.</summary>
public sealed class DrawingAnimationEndedEventArgs : EventArgs
{
    internal DrawingAnimationEndedEventArgs(BindableProperty property, bool isCanceled)
    { Property = property; IsCanceled = isCanceled; }
    /// <summary>The animated property.</summary>
    public BindableProperty Property { get; }
    /// <summary>True when it stopped before reaching its end (style no longer matches, value set locally,
    /// element detached, motion disabled, handle disposed); false when it ran to completion.</summary>
    public bool IsCanceled { get; }
}

public abstract partial class DrawingElement
{
    /// <summary>
    /// A keyframe animation on this element ended: style animations (<c>Style.Animations</c>, CSS <c>animation</c>) and
    /// animations started from code. Infinite animations raise it only when canceled. Raised after the frame, on the UI thread.
    /// </summary>
    public event EventHandler<DrawingAnimationEndedEventArgs>? AnimationEnded;

    /// <summary>
    /// A property transition on this element ended (<c>Transitions</c>, CSS <c>transition</c>, scene transition watches).
    /// A transition retargeted while running continues and ends once, at its final destination.
    /// </summary>
    public event EventHandler<DrawingAnimationEndedEventArgs>? TransitionEnded;

    internal void RaiseAnimationEnded(BindableProperty property, bool transition, bool canceled)
    {
        var handler = transition ? TransitionEnded : AnimationEnded;
        handler?.Invoke(this, new DrawingAnimationEndedEventArgs(property, canceled));
    }

    /// <summary>
    /// Completes when no finite animation or transition is running or pending on this element (or only on
    /// <paramref name="property"/> when given). Infinite animations are not waited for. Completes immediately when idle
    /// or not in a scene, and when the element leaves its scene or is disposed while waiting.
    /// </summary>
    public Task WhenAnimationsIdleAsync(BindableProperty? property = null) =>
        VisualRoot is DrawingScene scene ? scene.Animations.WhenIdle(this, property) : Task.CompletedTask;
}

public sealed partial class DrawingAnimationClock
{
    private readonly List<(DrawingElement Target, BindableProperty? Property, TaskCompletionSource<bool> Source)> _idleWaiters = new();
    private bool _idleCheckQueued;

    internal Task WhenIdle(DrawingElement target, BindableProperty? property)
    {
        CheckThread();
        if (_disposed || IsIdle(target, property)) return Task.CompletedTask;
        var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _idleWaiters.Add((target, property, source));
        return source.Task;
    }

    private bool IsIdle(DrawingElement target, BindableProperty? property)
    {
        if (target.IsDisposed || !BelongsToScene(target)) return true;
        bool Matches(IDrawingElement element, BindableProperty animated) =>
            ReferenceEquals(element, target) && (property is null || ReferenceEquals(animated, property));
        foreach (var state in _propertyTransitions) if (state.HasWork && Matches(state.Target, state.Property)) return false;
        foreach (var handle in _handles)
            if (!handle.IsCompleted && !handle.IsDisposed && !handle.IsInfinite && Matches(handle.Target, handle.Property)) return false;
        foreach (var handle in _valueHandles)
            if (!handle.IsCompleted && !handle.IsDisposed && !handle.IsInfinite && Matches(handle.Target, handle.Property)) return false;
        foreach (var watch in _watches) if (watch.HasPendingWork && Matches(watch.Target, watch.Property)) return false;
        // A queued style refresh on the element or an ancestor may still start a style animation or transition.
        foreach (var pending in _pendingStyleRefreshes.Values)
            for (IDrawingElement? current = target; current is not null; current = current.VisualParent)
                if (ReferenceEquals(current, pending)) return false;
        return true;
    }

    /// <summary>Queues a re-check of idle waiters after the current frame or callback (never inline in a property change).</summary>
    internal void QueueIdleCheck()
    {
        if (_idleWaiters.Count == 0 || _idleCheckQueued) return;
        _idleCheckQueued = true;
        DispatchCompletion(CheckIdleWaiters);
    }

    private void CheckIdleWaiters()
    {
        _idleCheckQueued = false;
        for (var i = _idleWaiters.Count - 1; i >= 0; i--)
        {
            var (target, property, source) = _idleWaiters[i];
            if (!_disposed && !IsIdle(target, property)) continue;
            _idleWaiters.RemoveAt(i);
            source.TrySetResult(true);
        }
    }

    /// <summary>Queues an end notification; delivered with animation completions, after the frame.</summary>
    internal void NotifyEnded(DrawingElement target, BindableProperty property, bool transition, bool canceled)
    {
        if (_disposed || target.IsDisposed) { QueueIdleCheck(); return; }
        DispatchCompletion(() => { if (!target.IsDisposed) target.RaiseAnimationEnded(property, transition, canceled); });
        QueueIdleCheck();
    }

    private void ReleaseIdleWaiters()
    {
        foreach (var (_, _, source) in _idleWaiters) source.TrySetResult(true);
        _idleWaiters.Clear();
    }
}
