namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>One UI-thread-owned composition session per surface generation.
/// Keeps one latest immutable commit, never an unbounded frame queue.</summary>
public sealed class MxuiCompositor : IDisposable
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly Dictionary<long, CompositionObject> _objects = new();
    private readonly Dictionary<(CompositionVisual, CompositionProperty<double>), CompositionAnimationHandle> _animations = new();
    private readonly ICompositionBackend? _backend;
    private readonly Dictionary<(CompositionVisual, CompositionProperty<double>), CompositionExpressionHandle> _expressions = new();
    private readonly List<CompositionExpressionHandle> _tickExpressions = new();
    private readonly List<CompositionAnimationHandle> _pendingCompletions = new();
    private readonly List<CompositionAnimationHandle> _tickAnimations = new(), _tickCompleted = new();
    private bool _ticking;
    private IMxuiDispatcher? _completionDispatcher;
    private bool _completionPosted;
    /// <summary>Mounted scenes set this so user completions run after the rendering callback.
    /// A standalone deterministic compositor without a dispatcher delivers during Tick.</summary>
    public IMxuiDispatcher? CompletionDispatcher
    { get { CheckAccess(); return _completionDispatcher; } set { CheckAccess(); _completionDispatcher = value; } }
    public event EventHandler<CompositionCallbackErrorEventArgs>? CallbackFailed;
    public Exception? LastCallbackError { get; private set; }
    private readonly Func<GpuSurfaceDescriptor, bool>? _canImport;
    private long _id, _version, _animationId;
    private int _batchDepth;
    private bool _dirty, _notified;
    private long _surfaceContentBytes;
    public long DrawingSurfaceBudgetBytes { get; } = 16L * 1024 * 1024;
    public long DrawingSurfaceBytes => _surfaceContentBytes;
    internal void ReplaceContent(CompositionCommandList? previous, CompositionCommandList? next)
    {
        CheckAccess();
        var bytes = _surfaceContentBytes - (previous?.EstimatedBytes ?? 0) + (next?.EstimatedBytes ?? 0);
        if (bytes > DrawingSurfaceBudgetBytes) throw new InvalidOperationException("Composition drawing surface budget exceeded.");
        _surfaceContentBytes = bytes;
    }
    public long Generation { get; }
    public bool IsDisposed { get; private set; }
    private bool _paused;
    private bool _animationsEnabled = true;
    /// <summary>Visual motion gate. Disabling retires playback without firing completion callbacks; held finite endpoints remain visible.</summary>
    public bool AnimationsEnabled
    {
        get { CheckAccess(); return _animationsEnabled; }
        set
        {
            CheckAccess(); if (_animationsEnabled == value) return; _animationsEnabled = value;
            using var update = BeginUpdate();
            if (!value)
            {
                foreach (var handle in _animations.Values.ToArray()) if (!handle.IsCompleted && !handle.IsCanceled) SuppressMotion(handle);
                foreach (var expression in _expressions.Values.ToArray()) CancelExpression(expression, restore: true);
            }
            Invalidate();
        }
    }
    private void SuppressMotion(CompositionAnimationHandle handle)
    {
        var hold = handle.Timeline.Iterations != 0 && handle.Timeline.Hold;
        handle.Timeline.Sample(handle.Timeline.TotalDuration.Ticks, out var final);
        Cancel(handle, restore: !hold);
        if (hold && !handle.Visual.IsDisposed) handle.Property.Write(handle.Visual, final);
    }
    public bool IsPaused
    { get { CheckAccess(); return _paused; } set { CheckAccess(); if (_paused == value) return; _paused = value; Invalidate(); } }
    public CompositionCapabilities Capabilities => _backend?.Capabilities ?? CompositionCapabilities.Shared;
    public CompositionContainerVisual Root { get; }
    public CompositionFrame? LastFrame { get; private set; }
    public event EventHandler? FrameRequested;
    public int MaximumObjects { get; } = 16384;
    public bool HasActiveAnimations
    {
        get
        {
            CheckAccess();
            return _animationsEnabled && !_paused && (_animations.Values.Any(h => !h.IsCompleted && !h.IsPaused && !h.IsCanceled) ||
                _expressions.Values.Any(h => !h.IsCanceled && !h.IsPaused));
        }
    }
    public MxuiCompositor(long generation = 0, ICompositionBackend? backend = null, Func<GpuSurfaceDescriptor, bool>? canImport = null)
    {
        if (generation < 0) throw new ArgumentOutOfRangeException(nameof(generation));
        Generation = generation; _backend = backend; _canImport = canImport; Root = new(this);
        // Factory construction has no observers yet. The first subsequent mutation must still
        // notify a caller that subscribes after creating the session.
        _notified = false;
    }
    internal bool CanImport(GpuSurfaceDescriptor descriptor) => Capabilities.GpuSurfaceImport && (_canImport?.Invoke(descriptor) ?? false);
    internal void CheckThread()
    { if (_threadId != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Composition belongs to its UI thread."); }
    public void CheckAccess()
    { CheckThread(); if (IsDisposed) throw new ObjectDisposedException(nameof(MxuiCompositor)); }
    internal long Register(CompositionObject value)
    {
        CheckAccess(); if (_objects.Count >= MaximumObjects) throw new InvalidOperationException("Composition object budget exceeded.");
        // Construction alone is not a displayed mutation. Attaching a visual or publishing
        // surface content requests a frame; transient animation builders do not.
        var id = checked(++_id); _objects.Add(id, value); return id;
    }
    internal void Unregister(CompositionObject value)
    { _objects.Remove(value.Id); if (value is CompositionVisual or CompositionDrawingSurface) Invalidate(); }
    internal void Invalidate()
    {
        CheckThread(); if (IsDisposed) return;
        _dirty = true;
        if (_batchDepth == 0 && !_notified) { _notified = true; FrameRequested?.Invoke(this, EventArgs.Empty); }
    }
    public CompositionContainerVisual CreateContainerVisual() { CheckAccess(); return new(this); }
    public CompositionLayerVisual CreateLayerVisual() { CheckAccess(); return new(this); }
    public CompositionSurfaceVisual CreateSurfaceVisual() { CheckAccess(); return new(this); }
    public CompositionGpuSurfaceVisual CreateGpuSurfaceVisual() { CheckAccess(); return new(this); }
    public CompositionDrawingSurface CreateDrawingSurface() { CheckAccess(); return new(this); }
    public CompositionPointKeyFrameAnimation CreatePointKeyFrameAnimation()
    {
        CheckAccess();
        // Reserve the builder and both axes before construction can register a partial object.
        if (_objects.Count > MaximumObjects - 3)
            throw new InvalidOperationException("Composition object budget exceeded.");
        return new(this);
    }
    public CompositionDoubleKeyFrameAnimation CreateDoubleKeyFrameAnimation() { CheckAccess(); return new(this); }
    /// <summary>Coalesce notifications. Commit cannot observe a partially constructed batch.
    /// This is not rollback of arbitrary user mutations.</summary>
    public IDisposable BeginUpdate()
    { CheckAccess(); _batchDepth++; return new UpdateScope(this); }
    private sealed class UpdateScope(MxuiCompositor owner) : IDisposable
    {
        private bool _closed;
        public void Dispose()
        {
            if (_closed) return; owner.CheckThread(); _closed = true;
            if (--owner._batchDepth == 0 && owner._dirty) owner.Invalidate();
        }
    }
    public CompositionFrame Commit()
    {
        CheckAccess();
        if (_batchDepth != 0) throw new InvalidOperationException("Close the composition update before committing.");
        if (!_dirty && LastFrame is not null) return LastFrame;
        var snapshots = new List<CompositionVisualSnapshot>();
        Visit(Root, snapshots, 0);
        var frame = new CompositionFrame(checked(++_version), Generation, snapshots.ToArray(),
            _animations.Values.Select(handle => new CompositionAnimationSnapshot(handle)).ToArray(), _paused);
        _backend?.Commit(frame);
        LastFrame = frame; _dirty = _notified = false; return frame;
    }
    private static void Visit(CompositionVisual visual, List<CompositionVisualSnapshot> snapshots, int depth)
    {
        if (depth > 256) throw new InvalidOperationException("Composition tree depth exceeded.");
        snapshots.Add(new(visual));
        if (visual is CompositionContainerVisual container)
            foreach (var child in container.Children) Visit(child, snapshots, depth + 1);
    }
    public void Tick(TimeSpan delta)
    {
        CheckAccess(); if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
        if (IsPaused || !AnimationsEnabled) return;
        using var update = BeginUpdate();
        if (_ticking) throw new InvalidOperationException("Composition Tick cannot reenter.");
        _ticking = true;
        try
        {
            var completed = _tickCompleted; completed.Clear();
            var sampled = false;
            _tickAnimations.Clear(); _tickAnimations.AddRange(_animations.Values);
            foreach (var handle in _tickAnimations)
            {
                if (IsDisposed) break;
                if (handle.IsCompleted || handle.IsCanceled || handle.IsPaused) continue;
                sampled = true;
                handle.Advance(delta);
                var complete = handle.Timeline.Sample(handle.Elapsed, out var value);
                handle.Property.Write(handle.Visual, value);
                if (!complete) continue;
                handle.IsCompleted = true;
                if (!handle.Timeline.Hold) Cancel(handle, restore: true, canceled: false);
                completed.Add(handle);
            }
            _tickExpressions.Clear(); _tickExpressions.AddRange(_expressions.Values);
            foreach (var expression in _tickExpressions) if (!expression.IsCanceled && !expression.IsPaused) expression.Capture();
            foreach (var expression in _tickExpressions)
            {
                if (expression.IsCanceled || expression.IsPaused) continue;
                try { expression.Advance(delta); sampled = true; }
                catch { expression.Dispose(); throw; }
            }
            // Elapsed/completion metadata changes even for a constant-value animation.
            if (sampled) Invalidate();
            // All properties have sampled the same timestamp before user callbacks can observe them.
            foreach (var handle in completed)
            {
                if (IsDisposed) break;
                if (handle.IsCanceled || handle.Visual.IsDisposed) { handle.ReleaseCallbacks(); continue; }
                if (_completionDispatcher is null)
                { try { handle.RaiseCompleted(); } finally { handle.ReleaseCallbacks(); } }
                else
                {
                    if (_pendingCompletions.Count >= MaximumObjects) throw new InvalidOperationException("Composition completion queue budget exceeded.");
                    _pendingCompletions.Add(handle);
                }
            }
            if (_pendingCompletions.Count > 0 && !_completionPosted)
            { _completionPosted = true; _ = DeliverCompletionsAsync(_completionDispatcher!); }
        }
        finally { _tickAnimations.Clear(); _tickCompleted.Clear(); _tickExpressions.Clear(); _ticking = false; }
    }
    internal void SampleAnimation(CompositionAnimationHandle handle)
    {
        var complete = handle.Timeline.Sample(handle.Elapsed, out var value);
        handle.Property.Write(handle.Visual, value);
        if (!complete) return;
        handle.IsCompleted = true;
        if (!handle.Timeline.Hold) Cancel(handle, restore: true, canceled: false);
        if (_completionDispatcher is null) { try { handle.RaiseCompleted(); } finally { handle.ReleaseCallbacks(); } }
        else { _pendingCompletions.Add(handle); if (!_completionPosted) { _completionPosted = true; _ = DeliverCompletionsAsync(_completionDispatcher); } }
    }
    private async Task DeliverCompletionsAsync(IMxuiDispatcher dispatcher)
    {
        // IMxuiDispatcher may execute inline on its UI thread. Yield first, then marshal the
        // continuation; even a missing SynchronizationContext cannot turn this into render reentry.
        await Task.Yield();
        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                if (IsDisposed) return;
                var pending = _pendingCompletions.ToArray(); _pendingCompletions.Clear(); _completionPosted = false;
                List<Exception>? errors = null;
                foreach (var handle in pending)
                {
                    if (IsDisposed || handle.IsCanceled || handle.Visual.IsDisposed) { handle.ReleaseCallbacks(); continue; }
                    try { handle.RaiseCompleted(); } catch (Exception error) { (errors ??= new()).Add(error); }
                    finally { handle.ReleaseCallbacks(); }
                }
                if (errors is not null && !IsDisposed)
                { LastCallbackError = new AggregateException("Composition completion callback failed.", errors); CallbackFailed?.Invoke(this, new(LastCallbackError)); }
            });
        }
        catch (Exception error)
        {
            // A dispatcher can be shut down before delivery. No task fault is left unobserved,
            // and no stale control callback is executed on the continuation thread.
            try
            {
                await dispatcher.InvokeAsync(() =>
                {
                    if (IsDisposed) return;
                    _completionPosted = false;
                    foreach (var handle in _pendingCompletions) handle.ReleaseCallbacks(); _pendingCompletions.Clear();
                    LastCallbackError = error; CallbackFailed?.Invoke(this, new(error));
                });
            }
            catch { /* Dispatcher lifetime is owned by the application; session disposal clears callbacks. */ }
        }
    }
    internal CompositionAnimationHandle StartAnimation(CompositionVisual visual, CompositionProperty<double> property,
        CompositionDoubleKeyFrameAnimation animation)
    {
        visual.CheckAccess(); if (property is null) throw new ArgumentNullException(nameof(property));
        if (animation is null) throw new ArgumentNullException(nameof(animation));
        if (!ReferenceEquals(visual.Compositor, this) || !ReferenceEquals(animation.Compositor, this))
            throw new InvalidOperationException("Animations and visuals must share one compositor.");
        var initial = property.Read(visual);
        var timeline = animation.Freeze(property, initial);
        var baseline = _animations.TryGetValue((visual, property), out var previous) ? previous.BaseValue :
            _expressions.TryGetValue((visual, property), out var expression) ? expression.BaseValue : initial;
        StopAnimation(visual, property, false);
        var handle = new CompositionAnimationHandle(checked(++_animationId), visual, property, timeline, baseline);
        _animations.Add((visual, property), handle);
        if (!_animationsEnabled) { SuppressMotion(handle); return handle; }
        timeline.Sample(0, out var value); property.Write(visual, value); Invalidate(); return handle;
    }
    internal CompositionExpressionHandle StartExpression(CompositionVisual visual, CompositionProperty<double> property, CompositionExpressionAnimation animation)
    {
        visual.CheckPublicAccess();
        if (property is null || animation is null) throw new ArgumentNullException(nameof(animation));
        foreach (var input in animation.References)
        { input.Visual.CheckPublicAccess(); if (!ReferenceEquals(input.Visual.Compositor, this)) throw new InvalidOperationException("Expression inputs must share one compositor."); }
        if (!ReferenceEquals(visual.Compositor, this)) throw new InvalidOperationException("Expression target must share one compositor.");
        var initial = property.Read(visual);
        var baseline = _animations.TryGetValue((visual, property), out var prior) ? prior.BaseValue :
            _expressions.TryGetValue((visual, property), out var old) ? old.BaseValue : initial;
        // Evaluate/validate once before replacing a working animation.
        var inputs = animation.References.Select(r => r.Property.Read(r.Visual)).ToArray();
        var value = animation.Evaluate(new(inputs, TimeSpan.Zero));
        CompositionVisual.Validate(property, value);
        StopAnimation(visual, property, false);
        var handle = new CompositionExpressionHandle(visual, property, animation, baseline);
        _expressions.Add((visual, property), handle);
        if (!_animationsEnabled) { CancelExpression(handle, restore: true); return handle; }
        property.Write(visual, value); Invalidate(); return handle;
    }
    internal void CancelExpression(CompositionExpressionHandle handle, bool restore)
    {
        CheckAccess();
        if (!_expressions.TryGetValue((handle.Visual, handle.Property), out var current) || !ReferenceEquals(current, handle)) return;
        _expressions.Remove((handle.Visual, handle.Property));
        handle.CancelWithoutRestore();
        if (restore && !handle.Visual.IsDisposed) handle.Property.Write(handle.Visual, handle.BaseValue);
        Invalidate();
    }
    internal void StopAnimation(CompositionVisual visual, CompositionProperty<double> property, bool restore)
    {
        if (_animations.TryGetValue((visual, property), out var handle)) Cancel(handle, restore);
        if (_expressions.TryGetValue((visual, property), out var expression)) CancelExpression(expression, restore);
    }
    internal void Cancel(CompositionAnimationHandle handle, bool restore, bool canceled = true)
    {
        CheckAccess();
        if (!_animations.TryGetValue((handle.Visual, handle.Property), out var current) || !ReferenceEquals(current, handle))
        {
            // A non-holding completed provider was already removed, but its deferred callback
            // may still be queued. Dispose must suppress that callback without touching a new provider.
            if (canceled) { handle.IsCanceled = true; handle.ReleaseCallbacks(); _pendingCompletions.Remove(handle); }
            return;
        }
        _animations.Remove((handle.Visual, handle.Property)); handle.IsCanceled = canceled;
        if (restore && !handle.Visual.IsDisposed) handle.Property.Write(handle.Visual, handle.BaseValue);
        if (canceled) handle.ReleaseCallbacks(); Invalidate();
    }
    internal void CancelAnimations(CompositionVisual visual)
    {
        foreach (var handle in _animations.Values.Where(h => ReferenceEquals(h.Visual, visual)).ToArray()) Cancel(handle, false);
        foreach (var handle in _expressions.Values.Where(h => ReferenceEquals(h.Visual, visual) || h.ReferencesVisual(visual)).ToArray()) CancelExpression(handle, !ReferenceEquals(handle.Visual, visual));
    }
    public void Dispose()
    {
        CheckThread(); if (IsDisposed) return;
        FrameRequested = null;
        CallbackFailed = null;
        foreach (var handle in _animations.Values) { handle.IsCanceled = true; handle.ReleaseCallbacks(); }
        _animations.Clear();
        foreach (var expression in _expressions.Values) expression.CancelWithoutRestore();
        _expressions.Clear();
        foreach (var handle in _pendingCompletions) handle.ReleaseCallbacks();
        _pendingCompletions.Clear();
        List<Exception>? errors = null;
        foreach (var value in _objects.Values.ToArray())
            try { value.Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
        IsDisposed = true; LastFrame = null;
        try { _backend?.Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors is not null) throw new AggregateException("Failed to release composition resources.", errors);
    }
}
