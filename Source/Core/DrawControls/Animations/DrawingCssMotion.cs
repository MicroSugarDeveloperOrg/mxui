using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A CSS cue. Its easing belongs to the segment starting at this cue.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public readonly struct DrawingCssKeyframe<T>
{
    public double Position { get; }
    public T Value { get; }
    public IAnimationEasing? Easing { get; }
    public DrawingCssKeyframe(double position, T value, IAnimationEasing? easing = null)
    {
        if (double.IsNaN(position) || position < 0 || position > 1) throw new ArgumentOutOfRangeException(nameof(position));
        Position = position; Value = value; Easing = easing;
    }
}

/// <summary>Build-time CSS motion IR. Null longhands participate in no cascade; empty name lists mean none.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssMotion
{
    public IReadOnlyList<DrawingCssAnimationName>? Names { get; }
    public IReadOnlyList<double>? Durations { get; }
    public IReadOnlyList<double>? Delays { get; }
    public IReadOnlyList<double>? Iterations { get; }
    public IReadOnlyList<IAnimationEasing>? Easings { get; }
    public IReadOnlyList<string>? Directions { get; }
    public IReadOnlyList<DrawingAnimationFillMode>? Fills { get; }
    public IReadOnlyList<bool>? Paused { get; }
    public IReadOnlyList<DrawingCssProperty>? TransitionProperties { get; }
    public IReadOnlyList<DrawingCssProperty>? DefaultTransitionProperties { get; }
    public IReadOnlyList<double>? TransitionDurations { get; }
    public IReadOnlyList<double>? TransitionDelays { get; }
    public IReadOnlyList<IAnimationEasing>? TransitionEasings { get; }
    public IReadOnlyList<bool>? TransitionBehaviors { get; }
    public DrawingCssMotion(DrawingCssAnimationName[]? names = null, double[]? durations = null, double[]? delays = null,
        double[]? iterations = null, IAnimationEasing[]? easings = null, string[]? directions = null,
        DrawingAnimationFillMode[]? fills = null, bool[]? paused = null, DrawingCssProperty[]? transitionProperties = null,
        double[]? transitionDurations = null, double[]? transitionDelays = null, IAnimationEasing[]? transitionEasings = null,
        DrawingCssProperty[]? defaultTransitionProperties = null, bool[]? transitionBehaviors = null)
    {
        Names = Copy(names); Durations = Copy(durations); Delays = Copy(delays); Iterations = Copy(iterations);
        Easings = Copy(easings); Directions = Copy(directions); Fills = Copy(fills); Paused = Copy(paused);
        TransitionProperties = Copy(transitionProperties); TransitionDurations = Copy(transitionDurations);
        TransitionDelays = Copy(transitionDelays); TransitionEasings = Copy(transitionEasings);
        DefaultTransitionProperties = Copy(defaultTransitionProperties);
        TransitionBehaviors = Copy(transitionBehaviors);
    }
    private static IReadOnlyList<T>? Copy<T>(T[]? value) => value is null ? null : Array.AsReadOnly((T[])value.Clone());
    /// <summary>Statically typed standalone declarations for decoration analysis/publication.
    /// Returns no declarations when the CSS program needs implicit cues, fractional timing or list composition.</summary>
    public IReadOnlyList<DrawingStyleAnimation> CreatePlaybackDeclarations()
    {
        var result = new List<DrawingStyleAnimation>(); var properties = new HashSet<BindableProperty>();
        T At<T>(IReadOnlyList<T>? values, int index, T fallback) => values is { Count: > 0 } ? values[index % values.Count] : fallback;
        for (var i = 0; i < (Names?.Count ?? 0); i++)
        {
            var duration = At(Durations, i, 0); var delay = At(Delays, i, 0); var count = At(Iterations, i, 1);
            if (duration <= 0 || delay < 0 || !double.IsPositiveInfinity(count) && (count <= 0 || count % 1 != 0 || count > int.MaxValue)) return Array.Empty<DrawingStyleAnimation>();
            var direction = At(Directions, i, "normal");
            foreach (var track in Names![i].Tracks)
            {
                var declaration = track.Native(duration, delay, double.IsPositiveInfinity(count) ? 0 : (int)count,
                    direction is "alternate" or "alternate-reverse", direction is "reverse" or "alternate-reverse",
                    At(Easings, i, (IAnimationEasing)new CubicBezierEasing(.25, .1, .25, 1)),
                    At(Fills, i, DrawingAnimationFillMode.None), At(Paused, i, false));
                if (declaration is null || !properties.Add(declaration.Property)) return Array.Empty<DrawingStyleAnimation>();
                result.Add(declaration);
            }
        }
        return result.AsReadOnly();
    }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssAnimationName
{
    public string Name { get; }
    public IReadOnlyList<DrawingCssKeyframeTrack> Tracks { get; }
    public DrawingCssAnimationName(string name, params DrawingCssKeyframeTrack[] tracks)
    { Name = name; Tracks = Array.AsReadOnly((DrawingCssKeyframeTrack[])tracks.Clone()); }
}

/// <summary>A statically typed property/interpolator pair; no runtime property discovery.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssProperty
{
    public BindableProperty Property { get; }
    internal int ListIndex { get; }
    internal Func<object?, object?, double, object?> Mix { get; }
    private readonly bool _transformFunctions;
    internal DrawingCssProperty(BindableProperty property, Func<object?, object?, double, object?> mix, int listIndex = 0, bool transformFunctions = false)
    { Property = property; Mix = mix; ListIndex = listIndex; _transformFunctions = transformFunctions; }
    public DrawingCssProperty AtIndex(int index) => index >= 0 ? new(Property, Mix, index, _transformFunctions) : throw new ArgumentOutOfRangeException(nameof(index));
    internal object? ResolveValue(DrawingControl target, object? value) =>
        Property == DrawingElement.RenderTransformOriginProperty && value is RelativePoint point ? new RelativePoint(point.ToPixels(new(target.LayoutRect.Width, target.LayoutRect.Height)).X, point.ToPixels(new(target.LayoutRect.Width, target.LayoutRect.Height)).Y) :
        _transformFunctions && value is DrawingCssTransformValue functions ? functions.ResolveFunctions(target) :
        value is IDrawingCssContextValue context ? context.Resolve(target, Property) : value;
    internal object? Interpolate(DrawingControl target, object? a, object? b, double p)
    {
        if (!_transformFunctions && Property == DrawingElement.RenderTransformProperty && (a is DrawingCssTransformValue || b is DrawingCssTransformValue))
        {
            DrawingCssTransformValue Functions(object? value) => value is DrawingCssTransformValue transform ? transform.ResolveFunctions(target) :
                value is DrawingTransform matrix && !matrix.Equals(DrawingTransform.Identity) ? DrawingCssTransformValue.FromMatrix(matrix) : new();
            return DrawingCssTransformValue.Interpolate(Functions(a), Functions(b), p).Matrix;
        }
        a = ResolveValue(target, a); b = ResolveValue(target, b);
        if (a is DrawingBoxShadowCollection left && b is DrawingBoxShadowCollection right)
        {
            var color = target is DrawingBorder { Foreground: SolidColorBrush solid } ? solid.Color : Colors.Black;
            DrawingBoxShadowCollection Resolve(DrawingBoxShadowCollection shadows) => shadows.All(s => s.Color.HasValue) ? shadows :
                new DrawingBoxShadowCollection(shadows.Select(s => new DrawingBoxShadow(s.OffsetX, s.OffsetY, s.BlurRadius, s.SpreadRadius, s.Color ?? color, s.IsInset)).ToArray());
            return Mix(Resolve(left), Resolve(right), p);
        }
        return Mix(a, b, p);
    }
    internal bool CanTransition(DrawingControl target,object? a,object? b)
    {
        a=ResolveValue(target,a);b=ResolveValue(target,b);
        // The CSS adapter recomposes Background when an animated longhand
        // changes. Do not animate that derived gradient/image a second time:
        // its own discrete Brush value would hide the position/size motion.
        if(IsDerivedBackground(target,a,b))return false;
        if(a is Brush||b is Brush)return a is null or SolidColorBrush&&b is null or SolidColorBrush;
        return (a,b) switch {
            (double x,double y)=>!double.IsNaN(x)&&!double.IsInfinity(x)&&!double.IsNaN(y)&&!double.IsInfinity(y),
            (DrawingBoxShadowCollection x,DrawingBoxShadowCollection y)=>Enumerable.Range(0,Math.Min(x.Count,y.Count)).All(i=>x[i].IsInset==y[i].IsInset),
            (DrawingBrushList<DrawingBrushPosition> x,DrawingBrushList<DrawingBrushPosition> y)=>DrawingBrushInterpolation.CanInterpolatePositions(x,y),
            (DrawingBrushList<DrawingBrushSize> x,DrawingBrushList<DrawingBrushSize> y)=>DrawingBrushInterpolation.CanInterpolateSizes(x,y),
            _=>true };
    }
    internal bool IsDerivedBackground(DrawingControl target,object? a,object? b)=>Property==DrawingElement.BackgroundProperty&&
        target.GetValueFactoryWithoutAnimation(Property) is DrawingCssBackground&&(a is not (null or SolidColorBrush)||b is not (null or SolidColorBrush));
    public static DrawingCssProperty Create<TOwner, TValue>(BindableProperty<TOwner, TValue> property,
        Func<TValue, TValue, double, TValue> interpolate) where TOwner : class
        => new(property, (a, b, p) => interpolate((TValue)a!, (TValue)b!, p));
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public abstract class DrawingCssKeyframeTrack
{
    internal virtual IEnumerable<object?> Inputs=>[];
    internal virtual bool RequiresContext => false;
    public DrawingCssProperty Descriptor { get; }
    protected DrawingCssKeyframeTrack(DrawingCssProperty property) => Descriptor = property;
    internal abstract object? Sample(DrawingControl target, object? underlying, double progress, IAnimationEasing easing);
    internal virtual DrawingStyleAnimation? Native(double duration, double delay, int count, bool alternate, bool reverse,
        IAnimationEasing easing, DrawingAnimationFillMode fill, bool paused) => null;
    public static DrawingCssKeyframeTrack Create<TOwner, TValue>(BindableProperty<TOwner, TValue> property,
        DrawingCssKeyframe<TValue>[] frames, Func<TValue, TValue, double, TValue> interpolate) where TOwner : class
        => new Track<TValue>(DrawingCssProperty.Create(property, interpolate), frames);
    public static DrawingCssKeyframeTrack CreateContextual<TOwner, TValue>(BindableProperty<TOwner, TValue> property,
        DrawingCssKeyframe<object?>[] frames, Func<TValue, TValue, double, TValue> interpolate) where TOwner : class
        => new Track<object?>(DrawingCssProperty.Create(property, interpolate), frames, contextual: true);
    public static DrawingCssKeyframeTrack CreateTransform(BindableProperty<DrawingElement, DrawingTransform> property,
        DrawingCssKeyframe<DrawingCssTransformValue>[] frames) => new TransformTrack(property, frames);
    private sealed class TransformTrack : DrawingCssKeyframeTrack
    {
        private readonly Track<DrawingCssTransformValue> _track;
        private readonly bool _contextual;
        internal override bool RequiresContext => _contextual;
        internal override IEnumerable<object?> Inputs => _track.Inputs;
        internal TransformTrack(BindableProperty<DrawingElement, DrawingTransform> property, DrawingCssKeyframe<DrawingCssTransformValue>[] frames)
            : base(DrawingCssProperty.Create(property, DrawingCssTransformValue.InterpolateMatrix))
        {
            _contextual = frames.Any(frame => frame.Value.Contextual);
            _track = new(new DrawingCssProperty(property, (a, b, p) => DrawingCssTransformValue.Interpolate((DrawingCssTransformValue)a!, (DrawingCssTransformValue)b!, p), transformFunctions: true), frames);
        }
        internal override object? Sample(DrawingControl target, object? underlying, double progress, IAnimationEasing easing)
        {
            try { return ((DrawingCssTransformValue)_track.Sample(target, underlying as DrawingCssTransformValue ?? DrawingCssTransformValue.FromMatrix((DrawingTransform)underlying!), progress, easing)!).ResolveFunctions(target).Matrix; }
            catch (ArgumentOutOfRangeException) { return underlying; } // A singular sample cannot enter the framework's hit-test transform model.
        }
    }
    private sealed class Track<T> : DrawingCssKeyframeTrack
    {
        private readonly DrawingCssKeyframe<T>[] _frames;
        internal override IEnumerable<object?> Inputs=>_frames.Select(frame=>(object?)frame.Value);
        private readonly bool _contextual;
        internal override bool RequiresContext => _contextual;
        internal Track(DrawingCssProperty property, DrawingCssKeyframe<T>[] frames, bool contextual = false) : base(property)
        {
            _contextual = contextual;
            _frames = (DrawingCssKeyframe<T>[])frames.Clone();
            if (_frames.Length == 0 || _frames.Length > 256) throw new ArgumentException("Invalid CSS keyframes.");
            for (var i = 1; i < _frames.Length; i++)
                if (_frames[i].Position <= _frames[i - 1].Position) throw new ArgumentException("CSS cues must increase.");
        }
        internal override object? Sample(DrawingControl target, object? underlying, double p, IAnimationEasing easing)
        {
            double left = 0, right = 1; object? a = underlying, b = underlying;
            IAnimationEasing curve = easing;
            foreach (var frame in _frames)
            {
                if (frame.Position <= p) { left = frame.Position; a = frame.Value; curve = frame.Easing ?? easing; }
                else { right = frame.Position; b = frame.Value; break; }
            }
            if (left == 1) return Descriptor.ResolveValue(target, a);
            return Descriptor.Interpolate(target, a, b, DrawingCssInterpolation.Ease(curve, (p - left) / (right - left)));
        }
        internal override DrawingStyleAnimation? Native(double duration, double delay, int count, bool alternate, bool reverse,
            IAnimationEasing easing, DrawingAnimationFillMode fill, bool paused)
        {
            // Only proven two-cue independent doubles use the existing native dispatcher.
            // All richer CSS semantics keep their complete state on the shared scene clock.
            if (_frames is not DrawingCssKeyframe<double>[] frames || frames.Length != 2 || frames[0].Position != 0 ||
                frames[1].Position != 1 || Descriptor.Property is not BindableProperty<DrawingElement, double> property) return null;
            if (duration + delay > TimeSpan.MaxValue.TotalMilliseconds || count > 0 && duration * count + delay > TimeSpan.MaxValue.TotalMilliseconds) return null;
            easing = frames[0].Easing ?? easing;
            if (easing is CubicBezierEasing bezier && (bezier.Y1 < 0 || bezier.Y1 > 1 || bezier.Y2 < 0 || bezier.Y2 > 1)) return null;
            var cues = frames.Select(f => new DrawingKeyframe<double>(f.Position, f.Value)).ToArray();
            var legacyEasing = easing is QuadraticEasing quadratic ? quadratic.Mode switch {
                QuadraticEasingMode.EaseIn => DrawingEasing.EaseIn, QuadraticEasingMode.EaseOut => DrawingEasing.EaseOut,
                QuadraticEasingMode.EaseInOut => DrawingEasing.EaseInOut, _ => DrawingEasing.Linear } : DrawingEasing.Linear;
            return DrawingStyleAnimation.ForDouble(property, new DrawingDoubleKeyframeTimeline(cues, TimeSpan.FromMilliseconds(duration),
                TimeSpan.FromMilliseconds(delay), count, alternate, easing: legacyEasing, easingFunction: easing is QuadraticEasing ? null : easing,
                iterationsPerLeg: true, reverseDirection: reverse)).WithFillMode(fill).WithPaused(paused);
        }
    }
}

/// <summary>CSS interpolation uses premultiplied sRGB and permits easing overshoot for unconstrained values.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class DrawingCssInterpolation
{
    public static RelativePoint RelativePoint(RelativePoint a, RelativePoint b, double p) => new(a.X + (b.X - a.X) * p, a.Y + (b.Y - a.Y) * p);
    internal static double Ease(IAnimationEasing easing, double p)
    {
        var value = easing.Ease(p);
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidOperationException("Non-finite easing.");
        return value;
    }
    public static double Double(double a, double b, double p) => double.IsNaN(a) || double.IsNaN(b) || double.IsInfinity(a) || double.IsInfinity(b)
        ? p < .5 ? a : b : a + (b - a) * p;
    public static double Opacity(double a, double b, double p) => Math.Max(0, Math.Min(1, Double(a, b, p)));
    public static int Integer(int a, int b, double p) => (int)Math.Round(Double(a, b, p), MidpointRounding.AwayFromZero);
    public static bool Boolean(bool a, bool b, double p) => p < .5 ? a : b;
    public static double? NullableDouble(double? a, double? b, double p) => a.HasValue && b.HasValue ? Double(a.Value, b.Value, p) : p < .5 ? a : b;
    public static int? NullableInteger(int? a, int? b, double p) => a.HasValue && b.HasValue ? Integer(a.Value, b.Value, p) : p < .5 ? a : b;
    public static bool? NullableBoolean(bool? a, bool? b, double p) => p < .5 ? a : b;
    public static Color Color(Color a, Color b, double p)
    {
        var alpha = Math.Max(0, Math.Min(255, Double(a.A, b.A, p)));
        byte Channel(byte x, byte y) => (byte)Math.Round(Math.Max(0, Math.Min(255,
            alpha == 0 ? 0 : Double(x * a.A, y * b.A, p) / alpha)), MidpointRounding.AwayFromZero);
        return Media.Color.FromArgb((byte)Math.Round(alpha), Channel(a.R, b.R), Channel(a.G, b.G), Channel(a.B, b.B));
    }
    public static Color? NullableColor(Color? a, Color? b, double p) => Color(a ?? Media.Color.FromArgb(0, 0, 0, 0), b ?? Media.Color.FromArgb(0, 0, 0, 0), p);
    public static Brush? Brush(Brush? a, Brush? b, double p) =>
        (a is null or SolidColorBrush) && (b is null or SolidColorBrush)
        ? new SolidColorBrush(Color((a as SolidColorBrush)?.Color ?? Media.Color.FromArgb(0, 0, 0, 0),
            (b as SolidColorBrush)?.Color ?? Media.Color.FromArgb(0, 0, 0, 0), p)) : p < .5 ? a : b;
    public static DrawingBoxShadowCollection BoxShadow(DrawingBoxShadowCollection a, DrawingBoxShadowCollection b, double p)
    {
        var result = new DrawingBoxShadow[Math.Max(a.Count, b.Count)];
        for (var i = 0; i < result.Length; i++)
        {
            var x = i < a.Count ? a[i] : new DrawingBoxShadow(0, 0, color: Media.Color.FromArgb(0, 0, 0, 0), isInset: b[i].IsInset);
            var y = i < b.Count ? b[i] : new DrawingBoxShadow(0, 0, color: Media.Color.FromArgb(0, 0, 0, 0), isInset: a[i].IsInset);
            if (x.IsInset != y.IsInset) return p < .5 ? a : b;
            result[i] = new(Double(x.OffsetX, y.OffsetX, p), Double(x.OffsetY, y.OffsetY, p),
                Math.Max(0, Double(x.BlurRadius, y.BlurRadius, p)), Double(x.SpreadRadius, y.SpreadRadius, p),
                NullableColor(x.Color, y.Color, p), x.IsInset);
        }
        return new DrawingBoxShadowCollection(result);
    }
}

