using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingAnimationClock
{
    internal DrawingScene Scene => _scene;
    internal DrawingStyleAnimationDispatchInfo? GetTransitionDispatch(DrawingElement target, BindableProperty property)
        => _propertyTransitions.FirstOrDefault(state => ReferenceEquals(state.Target, target) && ReferenceEquals(state.Property, property))?.DispatchInfo;
    private readonly List<DrawingPropertyTransitionState> _propertyTransitions = new();
    private readonly List<DrawingPropertyTransitionState> _swapPropertyTransitions = new();
    internal DrawingPropertyTransitionState ObservePropertyTransition(DrawingElement target, TransitionBase declaration, BindableProperty property)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingAnimationClock));
        var state = new DrawingPropertyTransitionState(this, target, declaration, property);
        _propertyTransitions.Add(state); return state;
    }
    internal void Remove(DrawingPropertyTransitionState state) => _propertyTransitions.Remove(state);
    internal void InvalidatePropertyTransition(DrawingElement target) => _scene.InvalidateFor(target);
    private void CancelPropertyTransition(DrawingElement target, BindableProperty property)
    {
        foreach (var state in _propertyTransitions.ToArray())
            if (ReferenceEquals(state.Target, target) && ReferenceEquals(state.Property, property)) state.Cancel();
    }
    private void TickPropertyTransitions(TimeSpan delta)
    {
        _swapPropertyTransitions.Clear(); _swapPropertyTransitions.AddRange(_propertyTransitions);
        try
        {
            foreach (var state in _swapPropertyTransitions)
                if (!state.IsDisposed)
                {
                    if (state.Target.IsDisposed || !BelongsToScene(state.Target)) state.Dispose();
                    else state.Tick(delta);
                }
        }
        finally { _swapPropertyTransitions.Clear(); }
    }
}

internal sealed class DrawingPropertyTransitionState : IDisposable
{
    private readonly DrawingAnimationClock _clock;
    private readonly TransitionBase _declaration;
    private object? _baseValue, _from;
    private bool _pending, _active, _mutating, _clearPending, _running;
    private Func<double, object?>? _interpolate;
    private DrawingDoubleTimeline? _progress;
    private MicroSugar.Mxui.Animations.SpringMotion? _spring;
    private TimeSpan _elapsed, _delay;
    private TimeSpan? _resumeDelay;
    private DrawingDecorationAnimation? _native;
    private bool _skipNativeOnce;
    private string _nativeReason = "Shared property transition.";
    private bool _nativeRejected;
    internal DrawingStyleAnimationDispatchInfo DispatchInfo => new(DrawingComposition.GetAnimationMode(Target),
        _native?.State ?? (_nativeRejected ? DrawingDecorationState.Rejected : _active || _pending ? DrawingDecorationState.Shared : DrawingDecorationState.Stopped),
        _native?.Route ?? MicroSugar.Mxui.Rendering.Composition.IndependentCompositionRoute.Shared, _native?.Reason ?? _nativeReason, _native?.LastError);
    internal DrawingElement Target { get; }
    internal DrawingAnimationClock Clock => _clock;
    internal TransitionBase Declaration => _declaration;
    internal BindableProperty Property { get; }
    internal bool IsDisposed { get; private set; }
    internal bool HasWork => !IsDisposed && (_pending || _active);
    internal void RequireIndependent()
    {
        if (_native is { Route: MicroSugar.Mxui.Rendering.Composition.IndependentCompositionRoute.Independent, State: DrawingDecorationState.Native or DrawingDecorationState.AwaitingPresentation }) return;
        _nativeRejected = true; _nativeReason = "Independent transition required; this transition has no active independent consumer."; Cancel();
    }
    internal DrawingPropertyTransitionState(DrawingAnimationClock clock, DrawingElement target, TransitionBase declaration, BindableProperty property)
    {
        _clock = clock; Target = target; _declaration = declaration; Property = property;
        _baseValue = _from = target.GetValueWithoutAnimation(property);
    }
    internal void EffectiveChanged(BindableProperty property, object? oldValue)
    {
        if (IsDisposed || _mutating || !ReferenceEquals(Property, property)) return;
        if (!_active && !_pending) _from = oldValue;
        ContributorsChanged(property);
    }
    internal void ContributorsChanged(BindableProperty property)
    {
        if ((ReferenceEquals(property, DrawingComposition.AnimationModeProperty) || ReferenceEquals(property, DrawingComposition.PreferNativeStyleAnimationsProperty)) &&
            DrawingComposition.GetAnimationMode(Target) != DrawingAnimationMode.IndependentRequired) _nativeRejected = false;
        if (_native is not null && (ReferenceEquals(property, DrawingComposition.AnimationModeProperty) || ReferenceEquals(property, DrawingComposition.PreferNativeStyleAnimationsProperty)) &&
            DrawingComposition.GetAnimationMode(Target) == DrawingAnimationMode.Shared) { RecoverNative(); return; }
        if (IsDisposed || _mutating || !ReferenceEquals(Property, property)) return;
        var next = Target.GetValueWithoutAnimation(Property);
        if (Equals(next, _baseValue)) return;
        _nativeRejected = false;
        if (_native is { State: DrawingDecorationState.Native or DrawingDecorationState.AwaitingPresentation } native && next is double destination)
        {
            _baseValue = next;
            if (Target.GetValueSourceWithoutAnimation(Property) is not (ValueSource.Local or ValueSource.Binding))
            {
                try { native.RetargetSpring(destination); return; }
                catch { RecoverNative(); }
            }
            else RecoverNative();
        }
        if (_active) _from = Target.GetValue(Property);
        _baseValue = next; _pending = true;
        _clock.InvalidatePropertyTransition(Target);
    }
    internal void Tick(TimeSpan delta)
    {
        if (IsDisposed) return;
        _mutating = true;
        try
        {
            if (Target.HasOtherAnimation(Property, this)) { Cancel(); return; }
            if (!Target.IsMotionEnabled) { Cancel(); return; }
            if (_pending)
            {
                _pending = false;
                var duration = _declaration.ResolveDuration(Target);
                var hasMomentum = _declaration is SpringTransition && _spring is { Velocity: not 0 };
                if (Equals(_from, _baseValue) && !hasMomentum || duration == TimeSpan.Zero ||
                    !_declaration.TryCreate(_from, _baseValue, out var interpolate)) { Cancel(finished: _running); return; }
                _interpolate = interpolate;
                if (_declaration is SpringTransition spring && _from is double from && _baseValue is double to)
                    _spring = new(from, to, spring.Parameters(Target), _spring?.Velocity ?? 0);
                else _spring = null;
                _delay = _resumeDelay ?? _declaration.Delay; _resumeDelay = null;
                _progress = _spring is not null ? new DrawingDoubleTimeline(0, 1, duration, _delay) :
                    new DrawingDoubleTimeline(0, 1, duration, _delay, easing: _declaration.Easing, easingFunction: _declaration.EasingFunction);
                _elapsed = TimeSpan.Zero; _active = _running = true;
                if (_spring is not null)
                {
                    _active = false; // Qualification must not see its own transition as competing work.
                    if (!_skipNativeOnce && TryStartNative()) return;
                    _skipNativeOnce = false; _active = true;
                }
                if (DrawingComposition.GetAnimationMode(Target) == DrawingAnimationMode.IndependentRequired) { _nativeRejected = true; Cancel(); return; }
                Target.SetValueFromProvider(Property, ReferenceEquals(Property, DrawingElement.OpacityProperty) && _from is double opacity ? Math.Max(0, Math.Min(1, opacity)) : _from, BindableValuePriority.Animation, this);
            }
            if (!_active || IsDisposed) return;
            if (_spring is { } motion)
            {
                var old = _elapsed;
                var room = _progress!.TotalDuration - _elapsed;
                _elapsed += delta > room ? room : delta;
                var before = old > _delay ? old - _delay : TimeSpan.Zero;
                var after = _elapsed > _delay ? _elapsed - _delay : TimeSpan.Zero;
                motion.Advance(after - before);
                if (motion.IsCompleted) { Cancel(finished: true); return; }
                var value = ReferenceEquals(Property, DrawingElement.OpacityProperty) ? Math.Max(0, Math.Min(1, motion.Position)) : motion.Position;
                Target.SetValueFromProvider(Property, value, BindableValuePriority.Animation, this);
                return;
            }
            var remaining = _progress!.TotalDuration - _elapsed;
            _elapsed += delta > remaining ? remaining : delta;
            if (_elapsed >= _progress.TotalDuration) { Cancel(finished: true); return; }
            Target.SetValueFromProvider(Property, _interpolate!(_progress.Evaluate(_elapsed)), BindableValuePriority.Animation, this);
        }
        finally { _mutating = false; }
    }
    internal void StartPending()
    {
        if (!IsDisposed && !_mutating && _pending) Tick(TimeSpan.Zero);
    }
    private bool TryStartNative()
    {
        if (_declaration is not SpringTransition spring || _spring is not { IsCompleted: false } || !ReferenceEquals(Property, DrawingElement.OpacityProperty) ||
            DrawingComposition.GetAnimationMode(Target) == DrawingAnimationMode.Shared || _from is not double from || _baseValue is not double to ||
            Target.GetValueSourceWithoutAnimation(Property) is ValueSource.Local or ValueSource.Binding) return false;
        var backend = _clock.Scene.GetRenderFeature<MicroSugar.Mxui.Rendering.IRenderSurfaceIndependentCompositionFeature>();
        if (backend is IRenderSurfaceIndependentSpringFeature ?
            backend is not IIndependentSpringStateCapabilitiesProvider { SupportsContinuousSpringState: true } :
            backend is not IIndependentCompositionCapabilitiesProvider caps ||
            (caps.IndependentCapabilities.AnimationFeatures & IndependentCompositionAnimationFeatures.KeyFrames) == 0)
        { _nativeReason = "The selected renderer cannot preserve exact spring state across independent/shared handoff."; return false; }
        var request = new MicroSugar.Mxui.Rendering.Composition.IndependentSpringAnimation(
            MicroSugar.Mxui.Rendering.Composition.CompositionVisual.OpacityProperty, from, to, spring.Parameters(Target), _spring.Velocity, _declaration.Delay, true);
        var declarations = new[] { DrawingStyleAnimation.ForSpringTransition(request) };
        if (Target is DrawingControl control && DrawingStyleCascade.TryGet(control, out var cascade) && cascade!.RequiresAnimatedStyleInputs(declarations))
        { _nativeReason = "Style selectors observe animated model values; preserve shared transitions."; return false; }
        if (DrawingShortAnimation.SharedReason(DrawingComposition.GetAnimationMode(Target), declarations) is { } shortReason)
        { _nativeReason = shortReason; return false; }
        Target.ClearValueFromProvider(Property, this);
        var playback = _clock.Scene.Decorations.TryStartStyleSubtree(Target, declarations, DrawingDecorationMode.RequireIndependent);
        if (playback is null) { _nativeReason = "Another session already owns this target."; return false; }
        _nativeReason = playback.Reason;
        if (playback.State is not (DrawingDecorationState.Native or DrawingDecorationState.AwaitingPresentation)) { playback.Dispose(); return false; }
        _native = playback; playback.StateChanged += NativeChanged; return true;
    }
    private void NativeChanged(object? sender, EventArgs args)
    {
        if (_native is { State: DrawingDecorationState.Native or DrawingDecorationState.AwaitingPresentation }) return;
        RecoverNative();
    }
    private void RecoverNative()
    {
        if (_native is not { } playback) return;
        var sample = playback.SpringState; var remainingDelay = playback.SpringDelay; _native = null; playback.StateChanged -= NativeChanged; playback.Dispose();
        if (IsDisposed || Target.IsDisposed || !ReferenceEquals(Target.VisualRoot, _clock.Scene) || !Target.IsMotionEnabled) return;
        if (DrawingComposition.GetAnimationMode(Target) == DrawingAnimationMode.IndependentRequired) { _nativeRejected = true; _nativeReason = playback.Reason; Cancel(); return; }
        if (sample is { } state && _declaration is SpringTransition spring && _baseValue is double destination)
        { _from = state.Position; _spring = new((double)_from, destination, spring.Parameters(Target), state.Velocity); }
        _resumeDelay = remainingDelay; _skipNativeOnce = true; _pending = true; _clock.InvalidatePropertyTransition(Target);
    }
    private void ClearAfterCompleted(BindableProperty property)
    {
        if (!ReferenceEquals(property, Property)) return;
        _clearPending = false; Target.BindablePropertySetCompleted -= ClearAfterCompleted;
        if (!Target.IsDisposed) Target.ClearValueFromProvider(Property, this);
    }
    internal void Cancel(bool finished = false)
    {
        var native = _native; _native = null;
        if (native is not null) { native.StateChanged -= NativeChanged; native.Dispose(); }
        _pending = _active = false; _resumeDelay = null; _interpolate = null; _progress = null; _spring = null;
        var wasMutating = _mutating; _mutating = true;
        try
        {
            if (!Target.IsDisposed)
            {
                if (Target.IsPropertySetting(Property))
                {
                    if (!_clearPending) { _clearPending = true; Target.BindablePropertySetCompleted += ClearAfterCompleted; }
                }
                else Target.ClearValueFromProvider(Property, this);
            }
        }
        finally { _mutating = wasMutating; }
        _from = _baseValue = Target.GetValueWithoutAnimation(Property);
        if (_running) { _running = false; _clock.NotifyEnded(Target, Property, transition: true, canceled: !finished); }
    }
    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true; _clock.Remove(this); Cancel();
    }
}
