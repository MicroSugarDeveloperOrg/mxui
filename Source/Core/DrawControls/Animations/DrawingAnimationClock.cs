using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Scene-owned UI-thread animation driver. Active values use the existing Animation priority.</summary>
public sealed partial class DrawingAnimationClock : IDisposable
{
    private readonly DrawingScene _scene;
    private readonly List<DrawingAnimationHandle> _handles = new();
    private readonly List<DrawingValueAnimationHandle> _valueHandles = new();
    private readonly List<IClockTransitionWatch> _watches = new();
    private readonly Dictionary<DrawingStyleCascade, DrawingElement> _pendingStyleRefreshes = new();
    // Tick 的遍历快照：回调可能在遍历中 Start/Dispose 动画（改集合），快照语义必须保留；
    // 用复用缓冲替代每帧 ToArray —— 稳态零分配，内容与快照逐位一致。
    private readonly List<DrawingAnimationHandle> _swapHandles = new();
    private readonly List<DrawingValueAnimationHandle> _swapValueHandles = new();
    private readonly List<IClockTransitionWatch> _swapWatches = new();
    private readonly List<DrawingStyleCascade> _swapStyles = new();
    private bool _disposed;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _ticking, _completionPosted;
    private readonly List<Action> _completions = new();
    public IMxuiDispatcher? CompletionDispatcher { get; set; }
    public Exception? LastCallbackError { get; private set; }
    public event EventHandler? CallbackFailed;
    internal bool IsOwnerThread => Environment.CurrentManagedThreadId == _threadId;
    internal void CheckThread()
    {
        if (!IsOwnerThread)
            throw new InvalidOperationException("Animation belongs to its UI thread.");
    }
    internal void CheckPlayback(DrawingElement target)
    {
        CheckThread();
        if (_disposed || target.IsDisposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        if (!BelongsToScene(target)) throw new InvalidOperationException("Animation target is detached or its value is no longer animation-controlled.");
    }
    internal void CheckPlayback(DrawingElement target, BindableProperty property)
    {
        CheckThread();
        if (_disposed || target.IsDisposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        if (!BelongsToScene(target) || target.GetValueSourceWithoutAnimation(property) is ValueSource.Local or ValueSource.Binding)
            throw new InvalidOperationException("Animation target is detached or its value is no longer animation-controlled.");
    }
    internal void RequestFrame(DrawingElement target)
    {
        _scene.RecordDamage(target);
        if (_scene.IsRendering) _scene.InvalidateVisualFromDescendant();
        else _scene.RequestContinuationFrame(animation: true);
    }
    internal void MotionPolicyChanged(DrawingElement target)
    {
        if (_disposed || target.IsMotionEnabled) return;
        foreach (var state in _propertyTransitions.ToArray()) if (ReferenceEquals(state.Target, target)) state.Cancel();
        foreach (var watch in _watches.ToArray()) if (ReferenceEquals(watch.Target, target)) watch.ProcessPending();
        foreach (var handle in _handles.ToArray())
            if (ReferenceEquals(handle.Target, target) && !handle.IsDisposed && !handle.IsCompleted)
            { if (handle.IsInfinite || !BelongsToScene(target) || target.GetValueSourceWithoutAnimation(handle.Property) is ValueSource.Local or ValueSource.Binding) handle.Dispose(); else handle.Seek(handle.TotalDuration); }
        foreach (var handle in _valueHandles.ToArray())
            if (ReferenceEquals(handle.Target, target) && !handle.IsDisposed && !handle.IsCompleted)
            { if (handle.IsInfinite || !BelongsToScene(target) || handle.HasLostControl()) handle.Dispose(); else handle.Seek(handle.TotalDuration); }
    }
    internal void DispatchCompletion(Action completion)
    {
        _completions.Add(completion);
        if (!_ticking) DeliverCompletions();
    }
    private void DeliverCompletions()
    {
        if (_completions.Count == 0 || _completionPosted) return;
        if (CompletionDispatcher is { } dispatcher)
        { _completionPosted = true; _ = DeliverAsync(dispatcher); return; }
        DrainCompletions();
    }
    private async Task DeliverAsync(IMxuiDispatcher dispatcher)
    {
        await Task.Yield();
        try { await dispatcher.InvokeAsync(DrainCompletions); }
        catch (Exception error) { LastCallbackError = error; }
    }
    private void DrainCompletions()
    {
        _completionPosted = false;
        if (_disposed) { _completions.Clear(); return; }
        var actions = _completions.ToArray(); _completions.Clear();
        foreach (var action in actions)
        {
            if (_disposed) break;
            try { action(); } catch (Exception error) { LastCallbackError = error; CallbackFailed?.Invoke(this, EventArgs.Empty); }
        }
    }
    internal DrawingAnimationClock(DrawingScene scene) => _scene = scene;
    internal bool HasWorkFor(DrawingElement target) =>
        _handles.Any(handle => ReferenceEquals(handle.Target, target) && !handle.IsDisposed) ||
        _valueHandles.Any(handle => ReferenceEquals(handle.Target, target) && !handle.IsDisposed) ||
        _propertyTransitions.Any(state => ReferenceEquals(state.Target, target) && state.HasWork);
    public bool HasActiveAnimations
    {
        get
        {
            if (_propertyTransitions.Any(state => state.HasWork)) return true;
            for (var i = 0; i < _handles.Count; i++)
            { var handle = _handles[i]; if (!handle.IsCompleted && !handle.IsDisposed && !handle.IsPaused) return true; }
            for (var i = 0; i < _valueHandles.Count; i++)
            { var handle = _valueHandles[i]; if (!handle.IsCompleted && !handle.IsDisposed && !handle.IsPaused && !handle.IsHeldHidden) return true; }
            return false;
        }
    }

    public DrawingAnimationHandle Start(DrawingElement target,
        BindableProperty<DrawingElement, double> property, DrawingDoubleTimeline timeline)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        if (target.IsDisposed || !BelongsToScene(target))
            throw new InvalidOperationException("Animation target must belong to this live scene.");
        if (target.GetValueSourceWithoutAnimation(property) is ValueSource.Local or ValueSource.Binding)
            throw new InvalidOperationException("Animation cannot override a local value or binding.");
        foreach (var old in _handles.ToArray())
            if (ReferenceEquals(old.Target, target) && ReferenceEquals(old.Property, property)) old.Dispose();
        foreach (var old in _valueHandles.ToArray())
            if (ReferenceEquals(old.Target, target) && ReferenceEquals(old.Property, property)) old.Dispose();
        CancelPropertyTransition(target, property);
        var handle = new DrawingAnimationHandle(this, target, property, timeline);
        _handles.Add(handle);
        try { handle.Apply(timeline.Evaluate(TimeSpan.Zero)); }
        catch { handle.Dispose(); throw; }
        if (!target.IsMotionEnabled) MotionPolicyChanged(target);
        RequestFrame(target);
        return handle;
    }

    /// <summary>Animate a validated affine transform on the scene clock.</summary>
    public DrawingValueAnimationHandle StartTransform(DrawingElement target,
        BindableProperty<DrawingElement, DrawingTransform> property, DrawingTransformTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline, elapsed => timeline.Evaluate(elapsed));
    }

    /// <summary>Animate a nullable color property from explicit non-null endpoints.</summary>
    public DrawingValueAnimationHandle StartColor<TOwner>(DrawingElement target,
        BindableProperty<TOwner, Color?> property, DrawingColorTimeline timeline) where TOwner : class
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline, elapsed => timeline.Evaluate(elapsed));
    }

    /// <summary>Animate the solid-color portion of a brush-valued property.</summary>
    public DrawingValueAnimationHandle StartColor<TOwner>(DrawingElement target,
        BindableProperty<TOwner, Brush?> property, DrawingColorTimeline timeline) where TOwner : class
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline,
            elapsed => new SolidColorBrush(timeline.Evaluate(elapsed)));
    }

    /// <summary>Run absolute double keyframes, holding the final value until disposed.</summary>
    public DrawingValueAnimationHandle StartKeyframes(DrawingElement target,
        BindableProperty<DrawingElement, double> property, DrawingDoubleKeyframeTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline, elapsed => timeline.Evaluate(elapsed));
    }

    /// <summary>Run validated affine keyframes on the scene clock.</summary>
    public DrawingValueAnimationHandle StartKeyframes(DrawingElement target,
        BindableProperty<DrawingElement, DrawingTransform> property, DrawingTransformKeyframeTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline, elapsed => timeline.Evaluate(elapsed));
    }

    /// <summary>Run straight-alpha color keyframes on a nullable color property.</summary>
    public DrawingValueAnimationHandle StartKeyframes<TOwner>(DrawingElement target,
        BindableProperty<TOwner, Color?> property, DrawingColorKeyframeTimeline timeline) where TOwner : class
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline, elapsed => timeline.Evaluate(elapsed));
    }

    public DrawingValueAnimationHandle StartKeyframes<TOwner>(DrawingElement target,
        BindableProperty<TOwner, Brush?> property, DrawingColorKeyframeTimeline timeline) where TOwner : class
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, timeline,
            elapsed => new SolidColorBrush(timeline.Evaluate(elapsed)));
    }

    private DrawingValueAnimationHandle StartValue<T>(DrawingElement target, BindableProperty property,
        T? timeline, Func<TimeSpan, object?>? evaluate, BindableObject? valueOwner = null) where T : class
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (timeline is null || evaluate is null) throw new ArgumentNullException(nameof(timeline));
        property.ValidateOwner(valueOwner ?? target);
        if (target.IsDisposed || !BelongsToScene(target))
            throw new InvalidOperationException("Animation target must belong to this live scene.");
        // An element property keeps its local value or binding. A projection (the element's RenderTransformSource) is
        // defined by its local values, which stay the base under the animation; only a binding owns it.
        if (valueOwner is null ? target.GetValueSourceWithoutAnimation(property) is ValueSource.Local or ValueSource.Binding
            : valueOwner.GetValueSourceWithoutAnimation(property) == ValueSource.Binding)
            throw new InvalidOperationException("Animation cannot override a local value or binding.");
        foreach (var old in _handles.ToArray())
            if (ReferenceEquals(old.Target, target) && ReferenceEquals(old.Property, property)) old.Dispose();
        foreach (var old in _valueHandles.ToArray())
            if (ReferenceEquals(old.Target, target) && ReferenceEquals(old.Property, property)) old.Dispose();
        var duration = timeline switch
        {
            TimelineDuration custom => custom.Duration,
            DrawingTransformTimeline transform => transform.TotalDuration,
            DrawingColorTimeline color => color.TotalDuration,
            DrawingDoubleKeyframeTimeline doubles => doubles.TotalDuration,
            DrawingTransformKeyframeTimeline transforms => transforms.TotalDuration,
            DrawingColorKeyframeTimeline colors => colors.TotalDuration,
            _ => throw new NotSupportedException("Unknown animation timeline.")
        };
        CancelPropertyTransition(target, property);
        var infinite = timeline switch
        {
            TimelineDuration custom => custom.Infinite,
            DrawingTransformTimeline t => t.IsInfinite, DrawingColorTimeline t => t.IsInfinite,
            DrawingDoubleKeyframeTimeline t => t.IsInfinite, DrawingTransformKeyframeTimeline t => t.IsInfinite,
            DrawingColorKeyframeTimeline t => t.IsInfinite, _ => false
        };
        var delay = timeline switch
        {
            TimelineDuration t => t.Delay, DrawingTransformTimeline t => t.Delay, DrawingColorTimeline t => t.Delay,
            DrawingDoubleKeyframeTimeline t => t.Delay, DrawingTransformKeyframeTimeline t => t.Delay,
            DrawingColorKeyframeTimeline t => t.Delay, _ => TimeSpan.Zero
        };
        var handle = new DrawingValueAnimationHandle(this, target, property, evaluate, duration, infinite, delay, valueOwner);
        _valueHandles.Add(handle);
        try { handle.Apply(evaluate(TimeSpan.Zero)); }
        catch { handle.Dispose(); throw; }
        if (!target.IsMotionEnabled) MotionPolicyChanged(target);
        RequestFrame(target);
        return handle;
    }

    /// <summary>Typed arbitrary-value animation without reflection. The interpolator is supplied at construction.</summary>
    public DrawingValueAnimationHandle StartKeyframes<TOwner, TValue>(DrawingElement target,
        BindableProperty<TOwner, TValue> property, DrawingKeyframeTimeline<TValue> timeline) where TOwner : class
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, new TimelineDuration(timeline.TotalDuration, timeline.IsInfinite, timeline.Delay), elapsed => timeline.Evaluate(elapsed));
    }

    private sealed record TimelineDuration(TimeSpan Duration, bool Infinite, TimeSpan Delay);

    public DrawingValueAnimationHandle StartRotation(DrawingElement target, DrawingRotationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, DrawingElement.RenderTransformProperty,
            new TimelineDuration(timeline.TotalDuration, timeline.IsInfinite, timeline.Delay), elapsed => timeline.Evaluate(elapsed));
    }

    public DrawingValueAnimationHandle StartKeyframes<TOwner>(DrawingElement target,
        BindableProperty<TOwner, double> property, DrawingDoubleKeyframeTimeline timeline) where TOwner : class
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return StartValue(target, property, new TimelineDuration(timeline.TotalDuration, timeline.IsInfinite, timeline.Delay), elapsed => timeline.Evaluate(elapsed));
    }

    /// <summary>Run double keyframes on a property of the target's <see cref="Rotate3DTransform"/> (its RenderTransformSource),
    /// held until disposed. The transform's local values are the base under the animation; replacing the RenderTransformSource
    /// or binding the property ends it. Lifetime, motion policy and frame requests follow the target element.</summary>
    public DrawingValueAnimationHandle StartProjectionKeyframes(DrawingElement target,
        BindableProperty<Rotate3DTransform, double> property, DrawingDoubleKeyframeTimeline timeline)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        if (target.RenderTransformSource is not Rotate3DTransform transform)
            throw new InvalidOperationException("The target has no Rotate3DTransform RenderTransformSource.");
        return StartValue(target, property, new TimelineDuration(timeline.TotalDuration, timeline.IsInfinite, timeline.Delay),
            elapsed => timeline.Evaluate(elapsed), transform);
    }

    /// <summary>Animate from the current effective value to an explicit end value, held until disposed.</summary>
    public DrawingAnimationHandle TransitionTo(DrawingElement target,
        BindableProperty<DrawingElement, double> property, double to, TimeSpan duration,
        DrawingEasing easing = DrawingEasing.Linear)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        return Start(target, property,
            new DrawingDoubleTimeline(target.GetValue(property), to, duration, easing: easing));
    }

    /// <summary>Observe changes beneath the Animation priority and animate between effective values.</summary>
    public IDrawingTransitionWatch WatchTransition(DrawingElement target,
        BindableProperty<DrawingElement, double> property, TimeSpan duration,
        DrawingEasing easing = DrawingEasing.Linear)
    {
        ValidateWatch(target, property, duration, easing);
        var watch = new DrawingTransitionWatch(this, target, property, duration, easing);
        _watches.Add(watch);
        return watch;
    }

    /// <summary>Observe style-provided affine transforms; unsafe interpolation paths apply immediately.</summary>
    public IDrawingTransitionWatch WatchTransformTransition(DrawingElement target,
        BindableProperty<DrawingElement, DrawingTransform> property, TimeSpan duration,
        DrawingEasing easing = DrawingEasing.Linear)
    {
        ValidateWatch(target, property, duration, easing);
        var watch = new DrawingValueTransitionWatch<DrawingTransform>(this, target, property,
            () => target.GetValue(property),
            handle => (DrawingTransform)target.GetValueExcludingProvider(property, handle)!,
            (from, to) =>
            {
                DrawingTransformTimeline timeline;
                try { timeline = new DrawingTransformTimeline(from, to, duration, easing: easing); }
                catch (ArgumentOutOfRangeException) { return null; }
                return StartTransform(target, property, timeline);
            });
        _watches.Add(watch);
        return watch;
    }

    /// <summary>Observe nullable color changes; null endpoints apply without interpolation.</summary>
    public IDrawingTransitionWatch WatchColorTransition<TOwner>(DrawingElement target,
        BindableProperty<TOwner, Color?> property, TimeSpan duration,
        DrawingEasing easing = DrawingEasing.Linear) where TOwner : class
    {
        ValidateWatch(target, property, duration, easing);
        var watch = new DrawingValueTransitionWatch<Color?>(this, target, property,
            () => target.GetValue(property),
            handle => (Color?)target.GetValueExcludingProvider(property, handle),
            (from, to) => from.HasValue && to.HasValue
                ? StartColor(target, property, new DrawingColorTimeline(from.Value, to.Value, duration, easing: easing))
                : null);
        _watches.Add(watch);
        return watch;
    }

    /// <summary>Interpolate only when both effective brush values are solid; otherwise apply immediately.</summary>
    public IDrawingTransitionWatch WatchColorTransition<TOwner>(DrawingElement target,
        BindableProperty<TOwner, Brush?> property, TimeSpan duration,
        DrawingEasing easing = DrawingEasing.Linear) where TOwner : class
    {
        ValidateWatch(target, property, duration, easing);
        var watch = new DrawingValueTransitionWatch<Brush?>(this, target, property,
            () => target.GetValue(property),
            handle => (Brush?)target.GetValueExcludingProvider(property, handle),
            (from, to) => from is SolidColorBrush first && to is SolidColorBrush second
                ? StartColor(target, property, new DrawingColorTimeline(first.Color, second.Color, duration, easing: easing))
                : null);
        _watches.Add(watch);
        return watch;
    }

    private void ValidateWatch(DrawingElement target, BindableProperty property,
        TimeSpan duration, DrawingEasing easing)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (duration <= TimeSpan.Zero || !Enum.IsDefined(typeof(DrawingEasing), easing))
            throw new ArgumentOutOfRangeException(nameof(duration));
        property.ValidateOwner(target);
        if (target.IsDisposed || !BelongsToScene(target))
            throw new InvalidOperationException("Transition target must belong to this live scene.");
        if (_watches.Any(watch => ReferenceEquals(watch.Target, target) &&
            ReferenceEquals(watch.Property, property)))
            throw new InvalidOperationException("A transition is already watching this property.");
    }

    public void Tick(TimeSpan delta)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
        if (_ticking) throw new InvalidOperationException("Animation Tick cannot reenter.");
        _ticking = true;
        try
        {
            // Refresh 可能再入 QueueStyleRefresh —— 先换出再遍历，新入队的留给下一帧。
            _swapStyles.Clear(); _swapStyles.AddRange(_pendingStyleRefreshes.Keys);
            ClearPendingStyleRefreshes();
            foreach (var cascade in _swapStyles)
            {
                if (_disposed) break;
                cascade.Refresh();
            }
            if (_disposed) return;
            TickPropertyTransitions(delta);
            if (_disposed) return;
            // 快照时机与原 ToArray 语义逐位一致：各自循环开始时取（样式刷新期间
            // 新启动的动画仍会被本帧推进）。
            _swapWatches.Clear(); _swapWatches.AddRange(_watches);
            foreach (var watch in _swapWatches)
            {
                if (_disposed) break;
                if (watch.Target.IsDisposed || !BelongsToScene(watch.Target)) watch.Dispose();
                else watch.ProcessPending();
            }
            _swapHandles.Clear(); _swapHandles.AddRange(_handles);
            foreach (var handle in _swapHandles)
            {
                if (_disposed) break;
                if (handle.IsDisposed) continue;
                if (handle.Target.IsDisposed || !BelongsToScene(handle.Target)) { handle.Dispose(); continue; }
                if (handle.Target.GetValueSourceWithoutAnimation(handle.Property) is ValueSource.Local or ValueSource.Binding)
                { handle.Dispose(); continue; }
                if (handle.IsCompleted) continue;
                if (!handle.Target.IsMotionEnabled) { MotionPolicyChanged(handle.Target); continue; }
                handle.Advance(delta);
            }
            _swapValueHandles.Clear(); _swapValueHandles.AddRange(_valueHandles);
            foreach (var handle in _swapValueHandles)
            {
                if (_disposed) break;
                if (handle.IsDisposed) continue;
                if (handle.Target.IsDisposed || !BelongsToScene(handle.Target)) { handle.Dispose(); continue; }
                if (handle.HasLostControl()) { handle.Dispose(); continue; }
                if (handle.IsCompleted) continue;
                if (!handle.Target.IsMotionEnabled) { MotionPolicyChanged(handle.Target); continue; }
                if (handle.OnlyWhileVisible)
                {
                    // Hidden: hold the position. The first visible frame afterwards does not catch up the hidden time.
                    if (handle.IsHeldHidden) { handle.HeldWhileHidden = true; continue; }
                    if (handle.HeldWhileHidden) { handle.HeldWhileHidden = false; handle.Advance(TimeSpan.Zero); continue; }
                }
                handle.Advance(delta);
            }
        }
        finally
        {
            _swapHandles.Clear(); _swapValueHandles.Clear(); _swapWatches.Clear(); _swapStyles.Clear();
            _ticking = false; QueueIdleCheck(); DeliverCompletions();
        }
    }
    internal void RequestNextFrame()
    {
        var any = false;
        foreach (var state in _propertyTransitions)
            if (state.HasWork) { _scene.RecordDamage(state.Target); any = true; }
        foreach (var handle in _handles)
            if (!handle.IsCompleted && !handle.IsDisposed && !handle.IsPaused)
            { _scene.RecordDamage(handle.Target); any = true; }
        foreach (var handle in _valueHandles)
            if (!handle.IsCompleted && !handle.IsDisposed && !handle.IsPaused && !handle.IsHeldHidden)
            { _scene.RecordDamage(handle.Target); any = true; }
        if (any) _scene.RequestContinuationFrame(animation: true);
    }

    internal void QueueStyleRefresh(DrawingStyleCascade cascade, DrawingElement target)
    {
        if (_disposed || target.IsDisposed || !BelongsToScene(target)) return;
        if (!_pendingStyleRefreshes.ContainsKey(cascade))
        {
            _pendingStyleRefreshes.Add(cascade, target);
            target.Disposed += PendingStyleTargetEnded;
            target.Unloaded += PendingStyleTargetEnded;
            target.VisualRootChanged += PendingStyleRootChanged;
            target.AncestryChanged += PendingStyleAncestryChanged;
        }
        _scene.InvalidateFor(target);
    }

    private void PendingStyleRootChanged(object? sender, DrawingRootChangedEventArgs args)
    { if (!ReferenceEquals(args.NewRoot, _scene)) PendingStyleTargetEnded(sender, EventArgs.Empty); }
    private void PendingStyleAncestryChanged(object? sender, EventArgs args)
    {
        foreach (var pair in _pendingStyleRefreshes.ToArray())
            if (ReferenceEquals(pair.Value, sender) && !BelongsToScene(pair.Value))
            { _pendingStyleRefreshes.Remove(pair.Key); StopPendingStyleObservation(pair.Value); }
    }
    private void PendingStyleTargetEnded(object? sender, EventArgs args)
    {
        foreach (var pair in _pendingStyleRefreshes.ToArray())
            if (ReferenceEquals(pair.Value, sender))
            { _pendingStyleRefreshes.Remove(pair.Key); StopPendingStyleObservation(pair.Value); }
    }
    private void ClearPendingStyleRefreshes()
    {
        foreach (var target in _pendingStyleRefreshes.Values) StopPendingStyleObservation(target);
        _pendingStyleRefreshes.Clear();
    }
    private void StopPendingStyleObservation(DrawingElement target)
    {
        target.Disposed -= PendingStyleTargetEnded; target.Unloaded -= PendingStyleTargetEnded;
        target.VisualRootChanged -= PendingStyleRootChanged;
        target.AncestryChanged -= PendingStyleAncestryChanged;
    }

    private bool BelongsToScene(IDrawingElement target)
    {
        for (IDrawingElement? current = target; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, _scene)) return true;
        return false;
    }
    internal void Remove(DrawingAnimationHandle handle) => _handles.Remove(handle);
    /// <summary>The element and all its visual ancestors are visible (standard IsEffectivelyVisible).</summary>
    internal static bool IsShown(IDrawingElement element)
    {
        for (IDrawingElement? node = element; node is not null; node = node.VisualParent) if (!node.IsVisible) return false;
        return true;
    }
    internal void Remove(DrawingValueAnimationHandle handle) => _valueHandles.Remove(handle);
    internal static void ClearAnimationProvider(BindableObject owner, BindableProperty property, object provider)
    {
        if (owner is not DrawingElement target) { owner.ClearValueFromProvider(property, provider); return; }
        if (target.IsDisposed) return;
        if (!target.IsPropertySetting(property)) { target.ClearValueFromProvider(property, provider); return; }
        // Contributor callbacks run inside the property's assignment guard. Removing a
        // provider there is a no-op; retain its identity until the guard has been released.
        void Completed(BindableProperty completed)
        {
            if (!ReferenceEquals(completed, property)) return;
            target.BindablePropertySetCompleted -= Completed;
            if (!target.IsDisposed) target.ClearValueFromProvider(property, provider);
        }
        target.BindablePropertySetCompleted += Completed;
    }
    internal void Remove(IClockTransitionWatch watch) => _watches.Remove(watch);
    public void Dispose()
    {
        CheckThread();
        if (_disposed) return;
        _disposed = true;
        foreach (var state in _propertyTransitions.ToArray()) state.Dispose();
        _propertyTransitions.Clear();
        foreach (var watch in _watches.ToArray()) watch.Dispose();
        foreach (var handle in _handles.ToArray()) handle.Dispose();
        foreach (var handle in _valueHandles.ToArray()) handle.Dispose();
        ClearPendingStyleRefreshes();
        ReleaseIdleWaiters();
        _completions.Clear(); CallbackFailed = null;
        if (!_ticking) { _swapHandles.Clear(); _swapValueHandles.Clear(); _swapWatches.Clear(); _swapStyles.Clear(); }
    }

    internal interface IClockTransitionWatch : IDrawingTransitionWatch
    {
        void ProcessPending();
        bool HasPendingWork { get; }
    }

    internal sealed class DrawingTransitionWatch : IClockTransitionWatch
    {
        private readonly DrawingAnimationClock _owner;
        private readonly BindableProperty<DrawingElement, double> _property;
        private readonly TimeSpan _duration;
        private readonly DrawingEasing _easing;
        private DrawingAnimationHandle? _handle;
        private double _underlying, _presented;
        private bool _mutating, _disposed, _pending;
        public DrawingElement Target { get; }
        IDrawingElement IDrawingTransitionWatch.Target => Target;
        public BindableProperty<DrawingElement, double> Property => _property;
        BindableProperty IDrawingTransitionWatch.Property => _property;
        public bool IsDisposed => _disposed;
        public bool HasPendingWork => !_disposed && _pending;
        public DrawingTransitionWatch(DrawingAnimationClock owner, DrawingElement target,
            BindableProperty<DrawingElement, double> property, TimeSpan duration, DrawingEasing easing)
        {
            _owner = owner; Target = target; _property = property; _duration = duration; _easing = easing;
            _underlying = _presented = target.GetValue(property);
            target.BindableContributorsChanged += Changed;
        }
        private void Changed(BindableProperty property)
        {
            if (_disposed || _mutating || !ReferenceEquals(property, _property)) return;
            var next = _handle is { IsDisposed: false } active
                ? (double)Target.GetValueExcludingProvider(_property, active)!
                : Target.GetValue(_property);
            if (next.Equals(_underlying)) { _presented = Target.GetValue(_property); return; }
            _underlying = next;
            _pending = true;
            _owner._scene.InvalidateFor(Target);
        }
        public void ProcessPending()
        {
            if (!Target.IsMotionEnabled && _handle is not null) { _pending = true; }
            if (_disposed || !_pending) return;
            _pending = false;
            _mutating = true;
            try
            {
                var from = _presented;
                // Retargeting replaces the handle; the transition continues and reports its end once.
                var previous = _handle;
                if (previous is not null) previous.SuppressEnded = true;
                previous?.Dispose();
                _handle = null;
                if (Target.IsMotionEnabled && Target.GetValueSourceWithoutAnimation(_property) is not (ValueSource.Local or ValueSource.Binding) &&
                    !double.IsNaN(from) && !double.IsInfinity(from) &&
                    !double.IsNaN(_underlying) && !double.IsInfinity(_underlying) && from != _underlying)
                    _handle = _owner.Start(Target, _property,
                        new DrawingDoubleTimeline(from, _underlying, _duration, easing: _easing));
                if (_handle is not null) _handle.IsTransition = true;
                else if (previous is { IsCompleted: false }) _owner.NotifyEnded(Target, _property, transition: true, canceled: true);
                _presented = _handle is null ? _underlying : from;
            }
            finally { _mutating = false; }
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Target.BindableContributorsChanged -= Changed;
            _owner.Remove(this);
            _handle?.Dispose();
        }
    }

    internal sealed class DrawingValueTransitionWatch<T> : IClockTransitionWatch
    {
        private readonly DrawingAnimationClock _owner;
        private readonly Func<T> _current;
        private readonly Func<DrawingValueAnimationHandle, T> _withoutAnimation;
        private readonly Func<T, T, DrawingValueAnimationHandle?> _start;
        private DrawingValueAnimationHandle? _handle;
        private T _underlying, _presented;
        private bool _mutating, _disposed, _pending;
        public DrawingElement Target { get; }
        IDrawingElement IDrawingTransitionWatch.Target => Target;
        public BindableProperty Property { get; }
        public bool IsDisposed => _disposed;
        public bool HasPendingWork => !_disposed && _pending;

        public DrawingValueTransitionWatch(DrawingAnimationClock owner, DrawingElement target,
            BindableProperty property,
            Func<T> current, Func<DrawingValueAnimationHandle, T> withoutAnimation,
            Func<T, T, DrawingValueAnimationHandle?> start)
        {
            _owner = owner; Target = target; Property = property;
            _current = current; _withoutAnimation = withoutAnimation; _start = start;
            _underlying = _presented = current();
            target.BindableContributorsChanged += Changed;
        }
        private void Changed(BindableProperty property)
        {
            if (_disposed || _mutating || !ReferenceEquals(property, Property)) return;
            var next = _handle is { IsDisposed: false } active
                ? _withoutAnimation(active) : _current();
            if (EqualityComparer<T>.Default.Equals(next, _underlying))
            {
                _presented = _current();
                return;
            }
            _underlying = next;
            _pending = true;
            _owner._scene.InvalidateFor(Target);
        }
        public void ProcessPending()
        {
            if (!Target.IsMotionEnabled && _handle is not null) { _pending = true; }
            if (_disposed || !_pending) return;
            _pending = false;
            _mutating = true;
            try
            {
                var from = _presented;
                var previous = _handle;
                if (previous is not null) previous.SuppressEnded = true;
                previous?.Dispose();
                _handle = null;
                if (Target.IsMotionEnabled && Target.GetValueSourceWithoutAnimation(Property) is not (ValueSource.Local or ValueSource.Binding) &&
                    !EqualityComparer<T>.Default.Equals(from, _underlying))
                    _handle = _start(from, _underlying);
                if (_handle is not null) _handle.IsTransition = true;
                else if (previous is { IsCompleted: false }) _owner.NotifyEnded(Target, Property, transition: true, canceled: true);
                _presented = _handle is null ? _underlying : from;
            }
            finally { _mutating = false; }
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Target.BindableContributorsChanged -= Changed;
            _owner.Remove(this);
            _handle?.Dispose();
        }
    }
}

/// <summary>Cancelable, controllable provider. Completion holds the final value until disposal.</summary>
public sealed class DrawingAnimationHandle : AnimationPlayback
{
    private readonly DrawingAnimationClock _owner;
    private readonly DrawingDoubleTimeline _timeline;
    private DrawingAnimationFillMode _fillMode = DrawingAnimationFillMode.Both;
    public DrawingAnimationFillMode FillMode
    {
        get => _fillMode;
        set
        {
            CheckPlaybackAccess();
            if (!Enum.IsDefined(typeof(DrawingAnimationFillMode), value)) throw new ArgumentOutOfRangeException(nameof(value));
            _fillMode = value; Sample(Position); RequestFrame();
        }
    }
    public DrawingElement Target { get; }
    public BindableProperty<DrawingElement, double> Property { get; }
    public bool IsDisposed => IsCanceled;
    internal bool IsTransition { get; set; }
    internal bool SuppressEnded { get; set; }
    protected override void OnPlaybackEnded(bool canceled)
    { if (!SuppressEnded) _owner.NotifyEnded(Target, Property, IsTransition, canceled); }
    internal DrawingAnimationHandle(DrawingAnimationClock owner, DrawingElement target,
        BindableProperty<DrawingElement, double> property, DrawingDoubleTimeline timeline)
        : base(timeline.TotalDuration, timeline.IsInfinite, owner.DispatchCompletion)
    { _owner = owner; Target = target; Property = property; _timeline = timeline; }
    internal void Apply(double value) => Target.SetValueFromProvider(Property, value, BindableValuePriority.Animation, this);
    protected override void Sample(TimeSpan position)
    {
        if (position < _timeline.Delay && (_fillMode & DrawingAnimationFillMode.Backward) == 0 ||
            !IsInfinite && position >= TotalDuration && (_fillMode & DrawingAnimationFillMode.Forward) == 0)
        { if (!Target.IsDisposed) Target.ClearValueFromProvider(Property, this); return; }
        Apply(_timeline.Evaluate(position));
    }
    protected override void RequestFrame() => _owner.RequestFrame(Target);
    protected override void CheckPlaybackAccess()
    { if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingAnimationHandle)); _owner.CheckPlayback(Target, Property); }
    internal void Advance(TimeSpan delta) => AdvancePlayback(delta);
    public override void Dispose()
    {
        if (IsDisposed) return;
        _owner.CheckThread();
        CancelPlayback(); _owner.Remove(this);
        DrawingAnimationClock.ClearAnimationProvider(Target, Property, this);
    }
}

/// <summary>Playback/provider for keyframes, transforms and brushes.</summary>
public sealed class DrawingValueAnimationHandle : AnimationPlayback
{
    private readonly DrawingAnimationClock _owner;
    private readonly Func<TimeSpan, object?> _evaluate;
    private readonly TimeSpan _delay;
    private Func<TimeSpan>? _firstAdvance;
    internal void SynchronizeFirstAdvance(Func<TimeSpan> elapsed)
    { if (!IsDisposed && !IsCompleted) _firstAdvance = elapsed; }
    private DrawingAnimationFillMode _fillMode = DrawingAnimationFillMode.Both;
    public DrawingAnimationFillMode FillMode
    {
        get => _fillMode;
        set
        {
            CheckPlaybackAccess();
            if (!Enum.IsDefined(typeof(DrawingAnimationFillMode), value)) throw new ArgumentOutOfRangeException(nameof(value));
            _fillMode = value; Sample(Position); RequestFrame();
        }
    }
    public DrawingElement Target { get; }
    public BindableProperty Property { get; }
    public bool IsDisposed => IsCanceled;
    internal bool IsTransition { get; set; }
    /// <summary>Standard PlaybackBehavior OnlyIfVisible: time stands still while the target or an ancestor is not visible.</summary>
    internal bool OnlyWhileVisible { get; set; }
    internal bool HeldWhileHidden { get; set; }
    internal bool IsHeldHidden => OnlyWhileVisible && !DrawingAnimationClock.IsShown(Target);
    internal bool SuppressEnded { get; set; }
    protected override void OnPlaybackEnded(bool canceled)
    { if (!SuppressEnded) _owner.NotifyEnded(Target, Property, IsTransition, canceled); }
    /// <summary>The object whose property is animated: the target itself, or its RenderTransformSource for a projection.</summary>
    internal BindableObject ValueOwner { get; }
    internal DrawingValueAnimationHandle(DrawingAnimationClock owner, DrawingElement target,
        BindableProperty property, Func<TimeSpan, object?> evaluate, TimeSpan duration, bool infinite, TimeSpan delay, BindableObject? valueOwner = null)
        : base(duration, infinite, owner.DispatchCompletion)
    { _owner = owner; Target = target; Property = property; _evaluate = evaluate; _delay = delay; ValueOwner = valueOwner ?? target; }
    internal void Apply(object? value) => ValueOwner.SetValueFromProvider(Property, value, BindableValuePriority.Animation, this);
    /// <summary>A local value or binding now owns an element property, or the projection was replaced or bound.</summary>
    internal bool HasLostControl() => ReferenceEquals(ValueOwner, Target)
        ? Target.GetValueSourceWithoutAnimation(Property) is ValueSource.Local or ValueSource.Binding
        : ValueOwner.GetValueSourceWithoutAnimation(Property) == ValueSource.Binding || !ReferenceEquals(Target.RenderTransformSource, ValueOwner);
    protected override void Sample(TimeSpan position)
    {
        if (position < _delay && (_fillMode & DrawingAnimationFillMode.Backward) == 0 ||
            !IsInfinite && position >= TotalDuration && (_fillMode & DrawingAnimationFillMode.Forward) == 0)
        { if (!Target.IsDisposed) ValueOwner.ClearValueFromProvider(Property, this); return; }
        Apply(_evaluate(position));
    }
    protected override void RequestFrame() => _owner.RequestFrame(Target);
    protected override void CheckPlaybackAccess()
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingValueAnimationHandle));
        if (ReferenceEquals(ValueOwner, Target)) { _owner.CheckPlayback(Target, Property); return; }
        _owner.CheckPlayback(Target);
        if (HasLostControl()) throw new InvalidOperationException("Animation target is detached or its value is no longer animation-controlled.");
    }
    internal void Advance(TimeSpan delta)
    {
        var synchronize = _firstAdvance; _firstAdvance = null;
        AdvancePlayback(synchronize is null ? delta : synchronize());
    }
    public override void Dispose()
    {
        if (IsDisposed) return;
        _owner.CheckThread();
        _firstAdvance = null; CancelPlayback(); _owner.Remove(this);
        DrawingAnimationClock.ClearAnimationProvider(ValueOwner, Property, this);
    }
}
