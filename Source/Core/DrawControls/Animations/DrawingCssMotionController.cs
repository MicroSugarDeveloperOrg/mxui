using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Per-target CSS playback. The scene owns scheduling and unload cancellation.</summary>
internal sealed class DrawingCssMotionController : IDisposable
{
    private sealed class Animation
    {
        internal DrawingCssAnimationName Name = null!;
        internal double Elapsed, Duration, Delay, Count;
        internal IAnimationEasing Easing = null!;
        internal string Direction = "normal";
        internal DrawingAnimationFillMode Fill;
        internal bool Paused;
    }
    private sealed class Transition
    {
        internal DrawingCssProperty Descriptor = null!;
        internal object? Base, From, ReverseStart;
        internal double Duration, Delay, Elapsed, Factor = 1, ConfiguredDuration, ConfiguredDelay;
        internal IAnimationEasing ConfiguredEasing = null!;
        internal IAnimationEasing Easing = null!;
        internal bool Active, ConfiguredAllowDiscrete, Discrete;
    }
    private static readonly IAnimationEasing DefaultEasing = new CubicBezierEasing(.25, .1, .25, 1);
    private readonly DrawingControl _target;
    private readonly object _provider = new();
    private readonly List<Animation> _animations = new();
    private readonly List<(Animation State, double Progress)> _samples = new();
    private readonly Dictionary<BindableProperty, Transition> _transitions = new();
    private readonly HashSet<BindableProperty> _provided = new();
    private readonly Dictionary<BindableProperty, object?> _values = new();
    private readonly List<BindableProperty> _clear = new();
    private DrawingScene? _scene;
    private IDisposable? _frames;
    private DrawingFontMetrics? _contextFonts;
    private IDisposable? _colorContext, _inheritedColorContext;
    private void ContextSizeChanged(object? sender, EventArgs e) => Apply();
    private DrawingStyleAnimation[]? _nativeDeclarations;
    private DrawingDecorationAnimation? _nativePlayback;
    private bool _nativeRouted, _nativeBlocked;
    private bool _strictBlocked;
    private TimeSpan? _sharedHandoff;
    private bool _mutating, _disposed;
    internal DrawingCssMotionController(DrawingControl target)
    {
        _target = target;
        target.BindableContributorsChanged += ContributorsChanged;
        target.BindablePropertySetCompleted += ContributorsChanged;
        target.Disposed += Disposed;
        target.PropertyChanged += ContextPropertyChanged;
        target.Unloaded += Unloaded; target.Loaded += Loaded;
    }
    private static T At<T>(IReadOnlyList<T>? list, int i, T fallback) => list is { Count: > 0 } ? list[i % list.Count] : fallback;
    internal void Configure(IReadOnlyList<DrawingCssMotion> declarations)
    {
        if (_disposed) return;
        DrawingScene? scene = null;
        for (IDrawingElement? node = _target; node is not null; node = node.VisualParent)
            if (node is DrawingScene root) { scene = root; break; }
        if (!ReferenceEquals(scene, _scene)) { Release(); _scene = scene; }
        IReadOnlyList<DrawingCssAnimationName>? names = null;
        IReadOnlyList<double>? durations = null, delays = null, counts = null, td = null, tl = null;
        IReadOnlyList<IAnimationEasing>? easings = null, te = null;
        IReadOnlyList<string>? directions = null;
        IReadOnlyList<DrawingAnimationFillMode>? fills = null;
        IReadOnlyList<bool>? paused = null, behaviors = null;
        IReadOnlyList<DrawingCssProperty>? properties = null;
        IReadOnlyList<DrawingCssProperty>? defaultProperties = null;
        foreach (var d in declarations)
        {
            names = d.Names ?? names; durations = d.Durations ?? durations; delays = d.Delays ?? delays;
            counts = d.Iterations ?? counts; easings = d.Easings ?? easings; directions = d.Directions ?? directions;
            fills = d.Fills ?? fills; paused = d.Paused ?? paused;
            properties = d.TransitionProperties ?? properties; td = d.TransitionDurations ?? td;
            defaultProperties = d.DefaultTransitionProperties ?? defaultProperties;
            tl = d.TransitionDelays ?? tl; te = d.TransitionEasings ?? te; behaviors = d.TransitionBehaviors ?? behaviors;
        }
        properties ??= defaultProperties;
        // CSS matches existing animation names from the end, including duplicate names.
        var nativePosition = _nativePlayback?.Position.TotalMilliseconds ?? 0;
        var remaining = new List<Animation>(_animations);
        var changed = remaining.Count != (names?.Count ?? 0);
        _animations.Clear();
        for (var i = (names?.Count ?? 0) - 1; i >= 0; i--)
        {
            var name = names![i]; var found = remaining.FindLastIndex(a => a.Name.Name == name.Name);
            var state = found < 0 ? new Animation() : remaining[found];
            if (found >= 0) remaining.RemoveAt(found);
            if (_nativeRouted) state.Elapsed = nativePosition;
            changed |= !ReferenceEquals(state.Name, name) || state.Duration != At(durations, i, 0) ||
                state.Delay != At(delays, i, 0) || state.Count != At(counts, i, 1) ||
                !ReferenceEquals(state.Easing, At(easings, i, DefaultEasing)) || state.Direction != At(directions, i, "normal") ||
                state.Fill != At(fills, i, DrawingAnimationFillMode.None) || state.Paused != At(paused, i, false);
            state.Name = name; state.Duration = At(durations, i, 0); state.Delay = At(delays, i, 0);
            state.Count = At(counts, i, 1); state.Easing = At(easings, i, DefaultEasing);
            state.Direction = At(directions, i, "normal"); state.Fill = At(fills, i, DrawingAnimationFillMode.None);
            state.Paused = At(paused, i, false);
            _animations.Insert(0, state);
        }
        if (changed) { _nativeBlocked |= _nativeRouted; _nativeDeclarations = null; }
        var retained = new HashSet<BindableProperty>();
        for (var i = 0; i < (properties?.Count ?? 0); i++)
        {
            var descriptor = properties![i]; var property = descriptor.Property;
            if (!property.IsValidOwner(_target.GetType())) continue;
            retained.Add(property);
            if (!_transitions.TryGetValue(property, out var state))
                _transitions.Add(property, state = new Transition { Base = _target.CssMotionBaseValue(property) });
            state.Descriptor = descriptor;
            // Changing a transition declaration does not retime an already running transition.
            state.ConfiguredDuration = At(td, descriptor.ListIndex, 0); state.ConfiguredDelay = At(tl, descriptor.ListIndex, 0);
            state.ConfiguredEasing = At(te, descriptor.ListIndex, DefaultEasing); state.ConfiguredAllowDiscrete = At(behaviors,descriptor.ListIndex,false);
            if (!state.Active) { state.Duration = state.ConfiguredDuration; state.Delay = state.ConfiguredDelay; state.Easing = state.ConfiguredEasing; }
        }
        foreach (var property in _transitions.Keys.Where(p => !retained.Contains(p)).ToArray()) _transitions.Remove(property);
        var contextual = _animations.Any(animation => animation.Name.Tracks.Any(track => track.RequiresContext || _target.CssMotionBaseValue(track.Descriptor.Property) is IDrawingCssContextValue)) ||
            _transitions.Values.Any(transition => transition.Base is IDrawingCssContextValue || transition.From is IDrawingCssContextValue ||
                transition.Descriptor.Property == DrawingCssBackground.PositionProperty || transition.Descriptor.Property == DrawingCssBackground.SizeProperty);
        if (contextual && _contextFonts is null)
        {
            _target.SizeChanged += ContextSizeChanged;
            _target.CssMotionBasisChanged += Apply;
            _contextFonts = new DrawingFontMetrics(_target, false, Apply,true);
        }
        else if (!contextual && _contextFonts is not null)
        { _target.SizeChanged -= ContextSizeChanged; _target.CssMotionBasisChanged -= Apply; _contextFonts.Dispose(); _contextFonts = null; }
        var colorTracks=_animations.SelectMany(animation=>animation.Name.Tracks).Where(track=>track.Inputs.Any(input=>input is DrawingCssColorValue)).ToArray();
        ObserveColor(ref _colorContext,colorTracks.Any(track=>track.Descriptor.Property.Name!="Foreground"),DrawingElement.BorderBrushProperty);
        var foreground=colorTracks.FirstOrDefault(track=>track.Descriptor.Property.Name=="Foreground")?.Descriptor.Property;
        ObserveColor(ref _inheritedColorContext,foreground is not null,foreground??DrawingElement.BorderBrushProperty);
    }
    private void ObserveColor(ref IDisposable? observer,bool enabled,BindableProperty property)
    {
        if(enabled&&observer is null)
            observer=((IBindableValueSource)DrawingCurrentColor.Instance.Evaluate(_target,property)).Subscribe((_,_)=>Apply());
        else if(!enabled){observer?.Dispose();observer=null;}
    }
    internal bool HasMotion => _animations.Any(state => state.Name.Tracks.Count > 0) || _transitions.Values.Any(state => state.Duration > 0);
    internal IReadOnlyList<DrawingStyleAnimation> NativeDeclarations()
    {
        if (_nativeBlocked || !_target.IsMotionEnabled || DrawingComposition.GetAnimationMode(_target) == DrawingAnimationMode.Shared ||
            _transitions.Count > 0 || _animations.Count == 0) return Array.Empty<DrawingStyleAnimation>();
        if (_nativeDeclarations is not null) return _nativeDeclarations;
        var result = new List<DrawingStyleAnimation>(); var properties = new HashSet<BindableProperty>();
        foreach (var state in _animations)
        {
            if (state.Elapsed > 0 || state.Duration <= 0 || state.Delay < 0 ||
                !double.IsPositiveInfinity(state.Count) && (state.Count <= 0 || state.Count > int.MaxValue || state.Count % 1 != 0))
                return Array.Empty<DrawingStyleAnimation>();
            foreach (var track in state.Name.Tracks)
            {
                var declaration = track.Native(state.Duration, state.Delay, double.IsPositiveInfinity(state.Count) ? 0 : (int)state.Count,
                    state.Direction is "alternate" or "alternate-reverse", state.Direction is "reverse" or "alternate-reverse",
                    state.Easing, state.Fill, state.Paused);
                if (declaration is null || !properties.Add(declaration.Property)) return Array.Empty<DrawingStyleAnimation>();
                result.Add(declaration);
            }
        }
        return _nativeDeclarations = result.ToArray();
    }
    internal void SetNativePlayback(bool routed, DrawingDecorationAnimation? playback)
    {
        if (_nativeRouted && !routed)
        {
            _nativeBlocked = true; _nativeDeclarations = null;
            _sharedHandoff = _scene?.Decorations.Now();
        }
        _nativeRouted = routed && _nativeDeclarations is { Length: > 0 };
        _nativePlayback = _nativeRouted ? playback : null;
        if (!_nativeRouted) return;
        var mutating = _mutating; _mutating = true;
        try {
            var frames = _frames; _frames = null; frames?.Dispose();
            foreach (var property in _provided) _target.ClearValueFromProvider(property, _provider);
            _provided.Clear();
        } finally { _mutating = mutating; }
    }
    internal void Apply() { if (!_disposed && !_nativeRouted) Sample(0); }
    private void ContextPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_mutating && e.PropertyName == "Foreground" && (_transitions.ContainsKey(DrawingBorder.BoxShadowProperty) ||
            _animations.Any(animation => animation.Name.Tracks.Any(track => track.RequiresContext || track.Descriptor.Property == DrawingBorder.BoxShadowProperty)))) Apply();
    }
    private void ContributorsChanged(BindableProperty property)
    {
        if (_mutating || _disposed || _nativeRouted || _target.IsPropertySetting(property)) return;
        if (_transitions.ContainsKey(property) || _provided.Contains(property) ||
            _transitions.Keys.Any(key => DrawingElement.BoxLengthProperty(key) == property || DrawingElement.ConstraintProperty(key) == property) ||
            _animations.Any(animation => animation.Name.Tracks.Any(track => track.Descriptor.Property == property ||
                DrawingElement.BoxLengthProperty(track.Descriptor.Property) == property || DrawingElement.ConstraintProperty(track.Descriptor.Property) == property)) ||
            ReferenceEquals(property, DrawingElement.AreAnimationsEnabledProperty) ||
            ReferenceEquals(property, DrawingElement.IsReducedMotionPreferredProperty)) Sample(0);
    }
    private void Sample(double delta)
    {
        if (_mutating || _disposed) return;
        if (DrawingComposition.GetAnimationMode(_target) == DrawingAnimationMode.IndependentRequired)
        {
            // An unsupported CSS track/transition must not silently acquire a UI frame clock.
            // Keep declarations for a later explicit policy change; expose the style/base value.
            _mutating = true;
            try
            {
                _strictBlocked = true; _sharedHandoff = null;
                var frames = _frames; _frames = null; frames?.Dispose();
                foreach (var property in _provided) _target.ClearValueFromProvider(property, _provider);
                _provided.Clear();
            }
            finally { _mutating = false; }
            return;
        }
        if (_strictBlocked)
        {
            _strictBlocked = false; _sharedHandoff = _scene?.Decorations.Now();
        }
        _mutating = true;
        try
        {
            var values = _values; values.Clear();
            _samples.Clear();
            var work = false; var enabled = _scene is not null && _target.IsMotionEnabled;
            foreach (var state in _animations)
            {
                if (_scene is null) break;
                if (!state.Paused) state.Elapsed += delta;
                var activeDuration = state.Duration == 0 ? 0 : state.Duration * state.Count;
                var elapsed = state.Elapsed - state.Delay;
                if (!enabled) elapsed = double.IsPositiveInfinity(activeDuration) ? -1 : activeDuration;
                if (!enabled && double.IsPositiveInfinity(state.Count)) continue;
                var before = elapsed < 0; var after = elapsed >= activeDuration;
                work |= enabled && !state.Paused && !after && state.Name.Tracks.Count > 0;
                if (before && (state.Fill & DrawingAnimationFillMode.Backward) == 0 ||
                    after && (state.Fill & DrawingAnimationFillMode.Forward) == 0) continue;
                double iteration, progress;
                if (before) { iteration = 0; progress = 0; }
                else if (after) {
                    var count = double.IsPositiveInfinity(state.Count) ? 1 : state.Count;
                    iteration = Math.Max(0, Math.Ceiling(count) - 1);
                    progress = count == 0 ? 0 : count % 1 == 0 ? 1 : count % 1;
                }
                else { var p = elapsed / state.Duration; iteration = Math.Floor(p); progress = p - iteration; }
                var reverse = state.Direction is "reverse" or "alternate-reverse";
                if (state.Direction is "alternate" or "alternate-reverse" && iteration % 2 == 1) reverse = !reverse;
                if (reverse) progress = 1 - progress;
                _samples.Add((state, progress));
            }
            void SampleAnimations(bool fontOnly)
            {
                foreach (var (state, progress) in _samples)
                foreach (var track in state.Name.Tracks)
                {
                    var property = track.Descriptor.Property;
                    if ((property == DrawingElement.FontSizeProperty) != fontOnly) continue;
                    property.ValidateOwner(_target);
                    if (_target.CssMotionValueSource(property) is ValueSource.Local or ValueSource.Binding ||
                        _target.HasOtherAnimation(property, _provider)) continue;
                    try { values[property] = track.Sample(_target, values.TryGetValue(property, out var lower) ? lower : _target.CssMotionBaseValue(property), progress, state.Easing); }
                    catch(ArgumentOutOfRangeException) { /* An invalid computed endpoint contributes no value; its timeline continues. */ }
                }
            }
            void SampleTransitions(bool fontOnly)
            {
              foreach (var pair in _transitions)
              {
                var property = pair.Key; var state = pair.Value;
                if ((property == DrawingElement.FontSizeProperty) != fontOnly) continue;
                var next = _target.CssMotionBaseValue(property);
                if (!Equals(next, state.Base))
                {
                    var oldBase = state.Base;
                    var from = state.Active && _provided.Contains(property) ? _target.GetValue(property) : oldBase;
                    var factor = 1d;
                    if (state.Active && Equals(next, state.ReverseStart))
                        factor = Math.Min(1, Math.Abs(Progress(state) * state.Factor + 1 - state.Factor));
                    state.ReverseStart = state.Active && Equals(next, state.ReverseStart) ? oldBase : from;
                    state.From = from; state.Base = next; state.Elapsed = 0;
                    state.Duration = state.ConfiguredDuration * factor;
                    state.Delay = state.ConfiguredDelay < 0 ? state.ConfiguredDelay * factor : state.ConfiguredDelay;
                    state.Easing = state.ConfiguredEasing;
                    state.Factor = factor;
                    var equal = Equals(from, next) || property != DrawingElement.RenderTransformProperty &&
                        (from is IDrawingCssContextValue) != (next is IDrawingCssContextValue) &&
                        Equals(state.Descriptor.ResolveValue(_target, from), state.Descriptor.ResolveValue(_target, next));
                    state.Discrete = !state.Descriptor.CanTransition(_target,from,next);
                    state.Active = !equal && state.Duration + state.Delay > 0 && (!state.Discrete || state.ConfiguredAllowDiscrete) &&
                        !state.Descriptor.IsDerivedBackground(_target,state.Descriptor.ResolveValue(_target,from),state.Descriptor.ResolveValue(_target,next));
                }
                if (!enabled || values.ContainsKey(property) || _target.CssMotionValueSource(property) is ValueSource.Local or ValueSource.Binding ||
                    _target.HasOtherAnimation(property, _provider))
                    state.Active = false;
                if (!state.Active) continue;
                state.Elapsed += delta;
                if (state.Elapsed >= state.Duration + state.Delay) { state.Active = false; continue; }
                values[property] = state.Discrete ? state.Descriptor.ResolveValue(_target,Progress(state)<.5?state.From:state.Base) : state.Descriptor.Interpolate(_target, state.From, state.Base, Progress(state)); work = true;
              }
            }
            // Publish typography first: em/rem consumers in this same frame must
            // read the actual coerced font, not the previous animation frame.
            SampleAnimations(true); SampleTransitions(true);
            if (values.TryGetValue(DrawingElement.FontSizeProperty, out var font))
            {
                _provided.Add(DrawingElement.FontSizeProperty);
                _target.SetValueFromProvider(DrawingElement.FontSizeProperty, font, BindableValuePriority.Animation, _provider);
            }
            else if (_provided.Remove(DrawingElement.FontSizeProperty)) _target.ClearValueFromProvider(DrawingElement.FontSizeProperty, _provider);
            SampleAnimations(false); SampleTransitions(false);
            _clear.Clear();
            foreach (var property in _provided) if (!values.ContainsKey(property)) _clear.Add(property);
            foreach (var property in _clear)
            { _target.ClearValueFromProvider(property, _provider); _provided.Remove(property); }
            foreach (var pair in values)
            {
                if (pair.Key == DrawingElement.FontSizeProperty) continue;
                _provided.Add(pair.Key);
                _target.SetValueFromProvider(pair.Key, pair.Value, BindableValuePriority.Animation, _provider);
            }
            if (work && _frames is null) _frames = _scene?.SubscribeFrames(_target, Advance, Cancelled);
            else if (!work && _frames is { } frames) { _frames = null; frames.Dispose(); }
            if (!work) _sharedHandoff = null;
        }
        finally { _samples.Clear(); _mutating = false; }
    }
    private static double Progress(Transition t) => t.Elapsed < t.Delay ? 0 : DrawingCssInterpolation.Ease(t.Easing,
        Math.Max(0, Math.Min(1, (t.Elapsed - t.Delay) / t.Duration)));
    private bool Advance(TimeSpan delta)
    {
        if (_sharedHandoff is { } handoff && _scene is { } scene)
        {
            _sharedHandoff = null;
            delta = scene.Decorations.Now() - handoff;
        }
        Sample(Math.Max(0, delta.TotalMilliseconds)); return _frames is not null;
    }
    private void Cancelled()
    {
        _frames = null;
        if (!_mutating) { Release(); _scene = null; }
    }
    private void Unloaded(object? sender, EventArgs e) { Release(); _scene = null; }
    private void Loaded(object? sender, EventArgs e) => DrawingStyleCascade.For(_target).Refresh();
    private void Release()
    {
        var mutating = _mutating; _mutating = true;
        try
        {
            var frames = _frames; _frames = null; frames?.Dispose();
            _target.SizeChanged -= ContextSizeChanged; _target.CssMotionBasisChanged -= Apply; _contextFonts?.Dispose(); _contextFonts = null;
            _colorContext?.Dispose();_colorContext=null;_inheritedColorContext?.Dispose();_inheritedColorContext=null;
            _animations.Clear(); _transitions.Clear();
            _samples.Clear();
            _nativeDeclarations = null; _nativePlayback = null; _nativeRouted = _nativeBlocked = false;
            _strictBlocked = false; _sharedHandoff = null;
            foreach (var property in _provided) if (!_target.IsDisposed) _target.ClearValueFromProvider(property, _provider);
            _provided.Clear();
            _values.Clear(); _clear.Clear();
        }
        finally { _mutating = mutating; }
    }
    private void Disposed(object? sender, EventArgs e) => Dispose();
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _target.BindableContributorsChanged -= ContributorsChanged;
        _target.BindablePropertySetCompleted -= ContributorsChanged; _target.Disposed -= Disposed;
        _target.Unloaded -= Unloaded; _target.Loaded -= Loaded;
        _target.PropertyChanged -= ContextPropertyChanged;
        Release(); _scene = null;
    }
}
