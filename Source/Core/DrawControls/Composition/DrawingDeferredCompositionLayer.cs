using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Pixels are already hidden by the registered backend. Defer baselines AND clocks
/// until a successful shared removal frame. Owned only by the normal publication playback.</summary>
internal class DrawingDeferredCompositionLayer(IIndependentCompositionLayer inner) : IDeferredMotionLayer, IIndependentCompositionTransactionLayer, IIndependentCompositionVisibilityLayer, IIndependentCompositionGroupLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionSpringLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
{
    internal static DrawingDeferredCompositionLayer Create(IIndependentCompositionLayer inner)
        => inner is IIndependentCompositionRasterizationLayer raster ? new Raster(raster) : inner is IIndependentCompositionMutableContentLayer mutable ? new Mutable(mutable) : new DrawingDeferredCompositionLayer(inner);
    protected IIndependentCompositionLayer Inner => inner;
    private class Mutable(IIndependentCompositionMutableContentLayer inner) : DrawingDeferredCompositionLayer(inner), IIndependentCompositionMutableContentLayer
    {
        public void UpdateContent(Action<IDrawingContext> painter) { Check(); ((IIndependentCompositionMutableContentLayer)Inner).UpdateContent(painter); }
    }
    private sealed class Raster(IIndependentCompositionRasterizationLayer inner) : Mutable(inner), IIndependentCompositionRasterizationLayer
    {
        public Point RasterScale { get { Check(); return ((IIndependentCompositionRasterizationLayer)Inner).RasterScale; } }
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) { Check(); ((IIndependentCompositionRasterizationLayer)Inner).RasterizeContent(scale, painter); }
    }
    private readonly Dictionary<CompositionProperty<double>, double> _values = new();
    private readonly List<DeferredAnimation> _animations = new();
    private DeferredSpring? _spring;
    private bool _disposed, _active;
    public long Generation => inner.Generation;
    public Rect Bounds => inner.Bounds;
    public long ContentVersion => (inner as IIndependentCompositionContentVersionLayer)?.ContentVersion ?? 0;
    public bool IsDisposed => _disposed || inner.IsDisposed;
    public Exception? LastCallbackError => inner.LastCallbackError;
    public bool SupportsPresentedTransforms => inner is IIndependentCompositionPresentedInputCapabilities { SupportsPresentedTransforms: true };
    public bool SupportsPresentedProjections => inner is IIndependentCompositionPresentedProjectionCapabilities { SupportsPresentedProjections: true };
    public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
    {
        Check(); if (inner is IIndependentCompositionPresentationLayer source) return source.TryGetPresentation(out presentation);
        presentation = default; return false;
    }
    protected void Check() { if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingDeferredCompositionLayer)); }
    public void Update(Rect bounds, Action<IDrawingContext> painter)
        => throw new NotSupportedException("Subtree snapshots are immutable; withdraw before republishing.");
    public void SetValue(CompositionProperty<double> property, double value)
    { Check(); if (_active) inner.SetValue(property, value); else _values[property] = value; }
    public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation)
    {
        Check(); if (_active) throw new InvalidOperationException("The fixed snapshot group is already active.");
        var deferred = new DeferredAnimation(this, animation); _animations.Add(deferred); return deferred;
    }
    public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
    {
        Check();
        if (group is null) throw new ArgumentNullException(nameof(group));
        if (_active || _animations.Count != 0 || _values.Count != 0) throw new InvalidOperationException("One deferred atomic group owns the complete snapshot.");
        var deferred = new DeferredAnimation(this, null, group); _animations.Add(deferred); return deferred;
    }
    public IIndependentSpringAnimation StartSpring(IndependentSpringAnimation request)
    {
        Check(); if (_active || _animations.Count != 0 || _spring is not null) throw new InvalidOperationException("One spring owns the deferred snapshot.");
        return _spring = new DeferredSpring(this, request);
    }
    IIndependentSpringAnimation IDeferredMotionLayer.StartDeferred(IndependentSpringAnimation request, double scale)
    {
        var spring = (DeferredSpring)StartSpring(request);
        spring.Scale = scale;
        return spring;
    }
    public void InOneCommit(Action action) => inner.InOneCommit(action);
    public bool ConfirmsVisibility => SupportsPresentedTransforms && inner is IIndependentCompositionVisibilityLayer { ConfirmsVisibility: true };
    public bool IsShown => (inner as IIndependentCompositionVisibilityLayer)?.IsShown ?? true;
    public void MarkSharedFrame() => (inner as IIndependentCompositionVisibilityLayer)?.MarkSharedFrame();
    public long LastWrite => (inner as IIndependentCompositionVisibilityLayer)?.LastWrite ?? 0;
    public bool IsOnScreen(long write) => (inner as IIndependentCompositionVisibilityLayer)?.IsOnScreen(write) ?? true;
    /// <summary>Show the still pixels at the model baselines (exactly where the shared subtree is) in front of it, before
    /// a shared frame leaves the subtree out. Opacity is written last: nothing is visible halfway.</summary>
    internal void Reveal()
    {
        Check(); if (_active || _spring is not null) return;
        var baselines = _values.Select(value => new IndependentCompositionBaseline(value.Key, value.Value))
            .Concat(_animations.SelectMany(animation => animation.Baselines)).ToArray();
        if (!baselines.Any(value => ReferenceEquals(value.Property, CompositionVisual.OpacityProperty))) return;
        foreach (var value in baselines.OrderBy(value => ReferenceEquals(value.Property, CompositionVisual.OpacityProperty)))
        { inner.SetValue(value.Property, value.Value); Check(); }
    }
    internal TimeSpan InitialPosition { get; set; }
    internal void Activate()
    {
        Check(); if (_active) return;
        // Any failure tears down the complete lease and restores the shared subtree.
        foreach (var value in _values) { inner.SetValue(value.Key, value.Value); Check(); }
        foreach (var animation in _animations.ToArray()) { animation.Activate(inner); Check(); }
        _spring?.Activate(inner); Check();
        _active = true; _values.Clear();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        var cleanup = new DrawingNotificationBatch();
        foreach (var animation in _animations.ToArray()) cleanup.Run(animation.Dispose);
        if (_spring is { } spring) { _spring = null; cleanup.Run(spring.Dispose); }
        _animations.Clear(); _values.Clear(); cleanup.Run(inner.Dispose); cleanup.ThrowIfAny();
    }
    private sealed class DeferredSpring(DrawingDeferredCompositionLayer owner, IndependentSpringAnimation request) : IIndependentSpringStateAnimation
    {
        internal double Scale;
        private IIndependentSpringAnimation? _inner;
        private bool _disposed, _paused;
        public bool IsCanceled => _disposed || _inner?.IsCanceled == true;
        public bool IsCompleted => _inner?.IsCompleted == true;
        public bool IsPaused => _inner?.IsPaused ?? _paused;
        public MicroSugar.Mxui.Animations.SpringMotionSample CurrentState => (_inner as IIndependentSpringStateAnimation)?.CurrentState ?? request.Sample(TimeSpan.Zero);
        public TimeSpan RemainingDelay => (_inner as IIndependentSpringStateAnimation)?.RemainingDelay ?? request.Delay;
        public event EventHandler? Completed;
        internal void Activate(IIndependentCompositionLayer layer)
        {
            IIndependentSpringAnimation animation = Scale > 0 ? new ClockSpring(layer, request, Scale, MotionTracks.Spring(request, Scale) ?? throw new NotSupportedException("Spring exceeds the key frame budget.")) :
                (layer as IIndependentCompositionSpringLayer ?? throw new NotSupportedException("The layer has no exact spring consumer.")).StartSpring(request);
            if (_disposed || owner.IsDisposed) { animation.Dispose(); return; }
            _inner = animation; animation.Completed += Finished; if (_paused) animation.Pause();
        }
        private void Finished(object? sender, EventArgs args) => Completed?.Invoke(this, args);
        public void Retarget(double target)
        { owner.Check(); if (_inner is { } animation) animation.Retarget(target); else request = new(request.Property, request.From, target, request.Parameters, request.Velocity, request.Delay, request.SettleAtTolerance); }
        public void Pause() { owner.Check(); _paused = true; _inner?.Pause(); }
        public void Resume() { owner.Check(); _paused = false; _inner?.Resume(); }
        public void Dispose()
        { if (_disposed) return; _disposed = true; var animation = _inner; _inner = null; Completed = null; if (animation is not null) { animation.Completed -= Finished; animation.Dispose(); } }
    }
    private sealed class DeferredAnimation(DrawingDeferredCompositionLayer owner, IndependentDoubleAnimation? request,
        IndependentCompositionAnimationGroup? group = null) : IIndependentCompositionAnimation
    {
        private IIndependentCompositionAnimation? _inner;
        private bool _disposed, _paused;
        public bool IsCanceled => _disposed || (_inner?.IsCanceled ?? false);
        public bool IsCompleted => _inner?.IsCompleted ?? false;
        public bool IsPaused => _inner?.IsPaused ?? _paused;
        public event EventHandler? Completed;
        internal IReadOnlyList<IndependentCompositionBaseline> Baselines => group?.Baselines ?? [];
        internal void Activate(IIndependentCompositionLayer layer)
        {
            if (_disposed) return;
            var animation = group is null ? layer.StartAnimation(request!.FromPosition(owner.InitialPosition)) :
                (layer as IIndependentCompositionGroupLayer ?? throw new NotSupportedException("Atomic snapshot group is not implemented.")).StartAnimationGroup(
                    owner.InitialPosition != TimeSpan.Zero
                        ? new(group.Animations.Select(item => item.FromPosition(owner.InitialPosition)).ToArray(),
                            group.Baselines, startsPaused: _paused || group.StartsPaused)
                        : _paused ? new(group.Animations, group.Baselines, startsPaused: true) : group);
            // Native callbacks can synchronously revoke the whole lease during StartAnimation.
            if (_disposed || owner.IsDisposed) { animation.Dispose(); return; }
            _inner = animation; animation.Completed += Finished;
            if (_paused && group is null) animation.Pause();
        }
        private void Finished(object? sender, EventArgs e) => Completed?.Invoke(this, e);
        public void Pause() { owner.Check(); if (_disposed) throw new ObjectDisposedException(nameof(DeferredAnimation)); _paused = true; _inner?.Pause(); }
        public void Resume() { owner.Check(); if (_disposed) throw new ObjectDisposedException(nameof(DeferredAnimation)); _paused = false; _inner?.Resume(); }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            var animation = _inner; _inner = null; Completed = null;
            if (animation is not null) { animation.Completed -= Finished; animation.Dispose(); }
        }
    }
}
