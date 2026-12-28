using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

[Flags]
public enum DrawingInteractionAxes { None = 0, X = 1, Y = 2, Scale = 4 }

/// <summary>What currently moves a <see cref="DrawingInteractionTracker"/>: nothing, the fingers, the release, or a call.</summary>
public enum DrawingInteractionState { Idle, Interacting, Inertia, Animating }

public enum DrawingInteractionValue { PositionX, PositionY, Scale }

/// <summary>Straight pieces between points, constant outside them: (0, 0), (200, 1) goes from 0 to 1 over 200 DIP.</summary>
public sealed class DrawingInteractionCurve
{
    private readonly (double Input, double Output)[] _points;
    private readonly double _factor, _offset;

    public DrawingInteractionCurve(params (double Input, double Output)[] points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Length == 0) throw new ArgumentException("A curve needs at least one point.", nameof(points));
        for (var index = 0; index < points.Length; index++)
        {
            CompositionVisual.Finite(points[index].Input); CompositionVisual.Finite(points[index].Output);
            if (index > 0 && points[index].Input <= points[index - 1].Input)
                throw new ArgumentException("The inputs must increase.", nameof(points));
        }
        _points = points.ToArray();
    }

    private DrawingInteractionCurve(double factor, double offset)
    {
        CompositionVisual.Finite(factor); CompositionVisual.Finite(offset);
        _points = []; _factor = factor; _offset = offset;
    }

    /// <summary>input × factor + offset, without limits.</summary>
    public static DrawingInteractionCurve Linear(double factor, double offset = 0) => new(factor, offset);

    internal IReadOnlyList<(double Input, double Output)> Points => _points;

    internal double Evaluate(double input)
    {
        if (_points.Length == 0) return input * _factor + _offset;
        if (input <= _points[0].Input) return _points[0].Output;
        for (var index = 1; index < _points.Length; index++)
        {
            if (input > _points[index].Input) continue;
            var (a, b) = (_points[index - 1], _points[index]);
            return a.Output + (b.Output - a.Output) * (input - a.Input) / (b.Input - a.Input);
        }
        return _points[^1].Output;
    }
}

/// <summary>
/// Turns drag, pinch and touchpad input on one element into a position and a scale, with inertia, snap points and springs
/// at the limits, and moves other elements with them. The position works like a scroll offset: dragging up or left
/// increases it. It changes composition values only, so nothing is measured or arranged.
/// </summary>
public sealed class DrawingInteractionTracker : IDisposable
{
    private const double StartDistance = 4;
    private static readonly TimeSpan WheelRest = TimeSpan.FromMilliseconds(120);
    private readonly DrawingElement _source;
    private readonly DrawingGestureRecognizer _gestures;
    private readonly IDisposable _wheel;
    private readonly List<Binding> _bindings = new();
    private DrawingInteractionAxes _axes;
    private Point _minPosition, _maxPosition, _position, _velocity, _pull, _travel;
    private double _minScale = 1, _maxScale = 1, _scale = 1, _friction = 8, _rawScale = 1;
    private IReadOnlyList<Point>? _snapPoints;
    private Point _center;
    private long _stamp;
    private bool _panning, _disposed;
    private IDisposable? _frames;
    private InteractionTrajectory? _x, _y, _zoom;
    private double _time, _wheelTime;
    private Point _zoomPosition; private double _zoomScale;

    public DrawingInteractionTracker(DrawingElement source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _gestures = new DrawingGestureRecognizer(source);
        _gestures.Gesture += OnGesture;
        _wheel = DrawingTree.AddHandler(source, DrawingInputRoutedEvents.PointerWheelChanged, OnWheel);
        source.Disposed += OnSourceDisposed;
    }

    /// <summary>The input that this tracker takes. Nothing by default.</summary>
    public DrawingInteractionAxes Axes
    {
        get => _axes;
        set
        {
            if ((value & ~(DrawingInteractionAxes.X | DrawingInteractionAxes.Y | DrawingInteractionAxes.Scale)) != 0) throw new ArgumentOutOfRangeException(nameof(value));
            _axes = value;
        }
    }
    public Point MinPosition { get => _minPosition; set { Finite(value); _minPosition = value; KeepWithinLimits(); } }
    public Point MaxPosition { get => _maxPosition; set { Finite(value); _maxPosition = value; KeepWithinLimits(); } }
    public double MinScale { get => _minScale; set { Positive(value); _minScale = value; KeepWithinLimits(); } }
    public double MaxScale { get => _maxScale; set { Positive(value); _maxScale = value; KeepWithinLimits(); } }
    /// <summary>How fast a released movement slows down, as in <see cref="DrawingScrollViewer.InertiaFriction"/>.</summary>
    public double Friction { get => _friction; set { Positive(value); _friction = value; } }
    /// <summary>Whether a drag can pull past a limit. It springs back when it is released.</summary>
    public bool IsOverpanEnabled { get; set; }
    /// <summary>Positions where a released movement can rest. It goes to the one nearest to where it would have stopped.</summary>
    public IReadOnlyList<Point>? SnapPoints
    {
        get => _snapPoints;
        set
        {
            if (value is not null) foreach (var point in value) Finite(point);
            _snapPoints = value?.ToArray();
        }
    }

    public Point Position => _position;
    public double Scale => _scale;
    /// <summary>DIP per second.</summary>
    public Point Velocity => _velocity;
    public DrawingInteractionState State { get; private set; }
    public event EventHandler? StateChanged;
    public event EventHandler? Changed;

    public void MoveTo(Point position, bool animated = false)
    {
        Check(); Finite(position);
        var target = new Point(Clamp(position.X, _minPosition.X, _maxPosition.X), Clamp(position.Y, _minPosition.Y, _maxPosition.Y));
        if (!animated) { Stop(); Show(target, _scale); return; }
        _zoom = null;
        Play(InteractionTrajectory.To(_position.X, _velocity.X, target.X), InteractionTrajectory.To(_position.Y, _velocity.Y, target.Y), null,
            DrawingInteractionState.Animating);
    }

    /// <summary>Change the scale around a point of the source element, which stays where it is.</summary>
    public void ScaleTo(double scale, Point center, bool animated = false)
    {
        Check(); Positive(scale); Finite(center);
        var target = Clamp(scale, _minScale, _maxScale);
        _center = center;
        if (!animated) { Stop(); Show(Around(_position, _scale, target), target); return; }
        BeginZoom();
        Play(null, null, InteractionTrajectory.To(_scale, 0, target, ZoomSpring), DrawingInteractionState.Animating);
    }

    /// <summary>Stop where it is. A value past a limit goes to the limit.</summary>
    public void Stop()
    {
        Check();
        StopFrames();
        _velocity = default;
        KeepWithinLimits(force: true);
        SetState(DrawingInteractionState.Idle);
    }

    /// <summary>Map a tracked value to a composition value of an element. Disposing the result ends the binding and leaves
    /// the element as it is.</summary>
    public IDisposable Bind(DrawingInteractionValue value, DrawingElement target, CompositionProperty<double> property, DrawingInteractionCurve curve)
    {
        Check();
        if (value is not (DrawingInteractionValue.PositionX or DrawingInteractionValue.PositionY or DrawingInteractionValue.Scale)) throw new ArgumentOutOfRangeException(nameof(value));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        foreach (var point in curve.Points) CompositionVisual.Validate(property, point.Output);
        CompositionVisual.Validate(property, curve.Evaluate(Read(value)));
        var binding = new Binding(this, value, target, property, curve);
        _bindings.RemoveAll(existing => ReferenceEquals(existing.Target, target) && ReferenceEquals(existing.Property, property) && existing.End());
        _bindings.Add(binding);
        binding.Apply();
        return binding;
    }

    private double Read(DrawingInteractionValue value) => value switch
    {
        DrawingInteractionValue.PositionX => _position.X,
        DrawingInteractionValue.PositionY => _position.Y,
        _ => _scale
    };

    private void OnGesture(object? sender, DrawingGestureEventArgs e)
    {
        if (_axes == DrawingInteractionAxes.None) return;
        switch (e.Phase)
        {
            case DrawingGesturePhase.Started:
                // Another finger, or one of them lifted: the movement goes on from here.
                if (State is DrawingInteractionState.Inertia or DrawingInteractionState.Animating) Hold();
                if (!_panning) _travel = default;
                _stamp = MxuiApplication.Timestamp();
                break;
            case DrawingGesturePhase.Updated:
                _travel = new(_travel.X + e.Translation.X, _travel.Y + e.Translation.Y);
                var pinch = e.Contacts > 1 && Has(DrawingInteractionAxes.Scale);
                if (!_panning)
                {
                    // Leave a tap, and a drag along an axis that is not ours, to the content and the containers around it.
                    var along = Has(DrawingInteractionAxes.X) && Math.Abs(_travel.X) > StartDistance && (Has(DrawingInteractionAxes.Y) || Math.Abs(_travel.X) >= Math.Abs(_travel.Y)) ||
                        Has(DrawingInteractionAxes.Y) && Math.Abs(_travel.Y) > StartDistance && (Has(DrawingInteractionAxes.X) || Math.Abs(_travel.Y) >= Math.Abs(_travel.X));
                    if (!along && !pinch) return;
                    Hold();
                }
                Drag(e.Translation, pinch ? e.Scale : 1, e.Center);
                e.Handled = true;
                break;
            default:
                if (!_panning) return;
                _panning = false;
                e.Handled = true;
                if (e.Phase == DrawingGesturePhase.Cancelled) _velocity = default;
                // A finger that rested before it was lifted throws nothing.
                else if (Seconds(MxuiApplication.Timestamp() - _stamp) > .1) _velocity = default;
                Release();
                break;
        }
    }

    private void Hold()
    {
        StopFrames();
        _panning = true; _velocity = default; _stamp = MxuiApplication.Timestamp();
        _pull = IsOverpanEnabled
            ? new(InteractionOverpan.Grab(_position.X, _minPosition.X, _maxPosition.X, Extent(true)),
                InteractionOverpan.Grab(_position.Y, _minPosition.Y, _maxPosition.Y, Extent(false)))
            : _position;
        _rawScale = _scale;
        SetState(DrawingInteractionState.Interacting);
    }

    private void Drag(Point delta, double factor, Point center)
    {
        var now = MxuiApplication.Timestamp(); var seconds = Seconds(now - _stamp); _stamp = now;
        var step = new Point(Has(DrawingInteractionAxes.X) ? -delta.X : 0, Has(DrawingInteractionAxes.Y) ? -delta.Y : 0);
        if (seconds > 0) _velocity = new(step.X / seconds * .6 + _velocity.X * .4, step.Y / seconds * .6 + _velocity.Y * .4);
        _pull = new(_pull.X + step.X, _pull.Y + step.Y);
        var scale = _scale;
        if (factor != 1 && factor > 0)
        {
            _center = center;
            _rawScale = Clamp(_rawScale * factor, _minScale / 4, _maxScale * 4);
            var limit = Clamp(_rawScale, _minScale, _maxScale);
            scale = IsOverpanEnabled ? limit * Math.Pow(_rawScale / limit, .35) : limit;
            _pull = Around(_pull, _scale, scale);
        }
        var shown = IsOverpanEnabled
            ? new Point(InteractionOverpan.Show(_pull.X, _minPosition.X, _maxPosition.X, Extent(true)),
                InteractionOverpan.Show(_pull.Y, _minPosition.Y, _maxPosition.Y, Extent(false)))
            : new(Clamp(_pull.X, _minPosition.X, _maxPosition.X), Clamp(_pull.Y, _minPosition.Y, _maxPosition.Y));
        if (!IsOverpanEnabled) _pull = shown;
        Show(shown, scale);
    }

    private void OnWheel(object? sender, DrawingRoutedPointerEventArgs e)
    {
        // Notches belong to scroll viewers. A touchpad reports distances, with its own inertia.
        if (e.Handled || !e.Pointer.IsPreciseWheel || _panning) return;
        var target = new Point(
            Has(DrawingInteractionAxes.X) ? Clamp(_position.X - (e.Pointer.DeltaX ?? 0), _minPosition.X, _maxPosition.X) : _position.X,
            Has(DrawingInteractionAxes.Y) ? Clamp(_position.Y - (e.Pointer.DeltaY ?? 0), _minPosition.Y, _maxPosition.Y) : _position.Y);
        if (target.Equals(_position)) return;
        _x = _y = _zoom = null; _velocity = default;
        SetState(DrawingInteractionState.Interacting);
        Show(target, _scale);
        e.Handled = true;
        _wheelTime = WheelRest.TotalSeconds;
        if (!StartFrames()) { _wheelTime = 0; Release(); }
    }

    private void Release()
    {
        var velocity = _velocity;
        InteractionTrajectory x, y;
        if (_snapPoints is { Count: > 0 } points)
        {
            var rest = new Point(Clamp(InteractionTrajectory.Project(_position.X, velocity.X, _friction), _minPosition.X, _maxPosition.X),
                Clamp(InteractionTrajectory.Project(_position.Y, velocity.Y, _friction), _minPosition.Y, _maxPosition.Y));
            var nearest = points.OrderBy(point => Square(point.X - rest.X, Has(DrawingInteractionAxes.X)) + Square(point.Y - rest.Y, Has(DrawingInteractionAxes.Y))).First();
            x = InteractionTrajectory.To(_position.X, velocity.X, Has(DrawingInteractionAxes.X) ? Clamp(nearest.X, _minPosition.X, _maxPosition.X) : _position.X);
            y = InteractionTrajectory.To(_position.Y, velocity.Y, Has(DrawingInteractionAxes.Y) ? Clamp(nearest.Y, _minPosition.Y, _maxPosition.Y) : _position.Y);
        }
        else
        {
            x = InteractionTrajectory.Release(_position.X, velocity.X, _minPosition.X, _maxPosition.X, _friction, IsOverpanEnabled);
            y = InteractionTrajectory.Release(_position.Y, velocity.Y, _minPosition.Y, _maxPosition.Y, _friction, IsOverpanEnabled);
        }
        InteractionTrajectory? zoom = null;
        var scale = Clamp(_scale, _minScale, _maxScale);
        if (scale != _scale)
        {
            // The scale and the position return together, around the point between the fingers.
            BeginZoom(); zoom = InteractionTrajectory.To(_scale, 0, scale, ZoomSpring); x = y = null!;
        }
        Play(x, y, zoom, DrawingInteractionState.Inertia);
        static double Square(double value, bool used) => used ? value * value : 0;
    }

    private static readonly Animations.SpringParameters ZoomSpring = new(dampingRatio: 1, positionTolerance: .0005, velocityTolerance: .005);
    private void BeginZoom() { _zoomPosition = _position; _zoomScale = _scale; }

    private void Play(InteractionTrajectory? x, InteractionTrajectory? y, InteractionTrajectory? zoom, DrawingInteractionState state)
    {
        StopFrames();
        _x = x; _y = y; _zoom = zoom; _time = 0;
        if (Length() <= 0) { Finish(); return; }
        SetState(state);
        // A handler can have started something else.
        if (!ReferenceEquals(_x, x) || !ReferenceEquals(_zoom, zoom)) return;
        if (!_source.IsMotionEnabled || !StartFrames()) Finish();
    }

    private double Length() => Math.Max(_x?.Duration ?? 0, Math.Max(_y?.Duration ?? 0, _zoom?.Duration ?? 0));

    private bool StartFrames()
    {
        if (_frames is not null) return true;
        if (_source.VisualRoot is not IDrawingFrameClock clock) return false;
        _frames = clock.SubscribeFrames(_source, Advance, () => { _frames = null; _wheelTime = 0; Finish(); }, DrawingFrameOptions.CancelWhenHidden);
        return _frames is not null;
    }

    private void StopFrames()
    {
        var frames = _frames; _frames = null; _wheelTime = 0;
        _x = _y = _zoom = null;
        frames?.Dispose();
    }

    private bool Advance(TimeSpan delta)
    {
        if (_wheelTime > 0)
        {
            _wheelTime -= delta.TotalSeconds;
            if (_wheelTime > 0) return true;
            _frames = null; _wheelTime = 0;
            Release();
            return false;
        }
        if (_x is null && _y is null && _zoom is null) { _frames = null; return false; }
        _time += delta.TotalSeconds;
        if (_time >= Length()) { _frames = null; Finish(); return false; }
        var (x, y, zoom) = (_x, _y, _zoom);
        ShowAt(_time);
        // A handler can stop this movement or start another one.
        return ReferenceEquals(x, _x) && ReferenceEquals(y, _y) && ReferenceEquals(zoom, _zoom) && _frames is not null;
    }

    private void ShowAt(double time)
    {
        var x = _x?.At(time); var y = _y?.At(time);
        _velocity = new(x?.Velocity ?? 0, y?.Velocity ?? 0);
        if (_zoom?.At(time) is { } zoom)
        {
            var position = Around(_zoomPosition, _zoomScale, zoom.Position);
            Show(new(Clamp(position.X, _minPosition.X, _maxPosition.X), Clamp(position.Y, _minPosition.Y, _maxPosition.Y)), zoom.Position);
        }
        else Show(new(x?.Position ?? _position.X, y?.Position ?? _position.Y), _scale);
    }

    private void Finish()
    {
        if (_disposed) return;
        var length = Length(); var (x, y, zoom) = (_x, _y, _zoom);
        ShowAt(length);
        if (!ReferenceEquals(x, _x) || !ReferenceEquals(y, _y) || !ReferenceEquals(zoom, _zoom)) return;
        StopFrames(); _velocity = default;
        KeepWithinLimits(force: true);
        if (!_panning) SetState(DrawingInteractionState.Idle);
    }

    private void Show(Point position, double scale)
    {
        if (position.Equals(_position) && scale == _scale) return;
        _position = position; _scale = scale;
        foreach (var binding in _bindings.ToArray()) binding.Apply();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void KeepWithinLimits(bool force = false)
    {
        if (!force && State != DrawingInteractionState.Idle) return;
        Show(new(Clamp(_position.X, _minPosition.X, _maxPosition.X), Clamp(_position.Y, _minPosition.Y, _maxPosition.Y)), Clamp(_scale, _minScale, _maxScale));
    }

    private void SetState(DrawingInteractionState state)
    {
        if (State == state) return;
        State = state; StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The position that keeps the point under <see cref="_center"/> in place when the scale changes.</summary>
    private Point Around(Point position, double from, double to)
        => new((position.X + _center.X) * to / from - _center.X, (position.Y + _center.Y) * to / from - _center.Y);

    private double Extent(bool horizontal)
    {
        var size = horizontal ? _source.LayoutRect.Width : _source.LayoutRect.Height;
        return size > 1 ? size : 400;
    }
    private bool Has(DrawingInteractionAxes axis) => (_axes & axis) != 0;
    private static double Seconds(long ticks) => ticks / (double)System.Diagnostics.Stopwatch.Frequency;
    // Limits are set one after the other, so they can cross for a moment. The minimum wins.
    private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
    private static void Finite(Point value) { CompositionVisual.Finite(value.X); CompositionVisual.Finite(value.Y); }
    private static void Positive(double value) { CompositionVisual.Finite(value); if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value)); }
    private void Check() { if (_disposed) throw new ObjectDisposedException(nameof(DrawingInteractionTracker)); }
    private void OnSourceDisposed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopFrames();
        _source.Disposed -= OnSourceDisposed;
        _gestures.Gesture -= OnGesture; _gestures.Dispose(); _wheel.Dispose();
        foreach (var binding in _bindings.ToArray()) binding.End();
        _bindings.Clear();
        State = DrawingInteractionState.Idle; StateChanged = null; Changed = null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly DrawingInteractionTracker _owner;
        private readonly DrawingInteractionValue _value;
        private readonly DrawingInteractionCurve _curve;
        private bool _ended;
        internal DrawingElement Target { get; }
        internal CompositionProperty<double> Property { get; }

        internal Binding(DrawingInteractionTracker owner, DrawingInteractionValue value, DrawingElement target,
            CompositionProperty<double> property, DrawingInteractionCurve curve)
        {
            _owner = owner; _value = value; Target = target; Property = property; _curve = curve;
            target.AttachedToVisualTree += Attached;
            target.Disposed += Disposed;
        }

        internal void Apply()
        {
            if (!_ended) DrawingComposition.TryGetElementVisual(Target)?.SetPresentation(Property, _curve.Evaluate(_owner.Read(_value)));
        }
        // A new scene gives the element a new visual.
        private void Attached(object? sender, DrawingRootChangedEventArgs e) => Apply();
        private void Disposed(object? sender, EventArgs e) => Dispose();
        internal bool End()
        {
            if (_ended) return true;
            _ended = true; Target.AttachedToVisualTree -= Attached; Target.Disposed -= Disposed;
            return true;
        }
        public void Dispose() { End(); _owner._bindings.Remove(this); }
    }
}
