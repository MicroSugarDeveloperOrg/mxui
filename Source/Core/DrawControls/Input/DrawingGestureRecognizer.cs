using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Opt-in local touch manipulation. No synthetic contacts on single-pointer platforms.</summary>
public sealed class DrawingGestureRecognizer : IDisposable
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IDrawingElement, List<WeakReference<DrawingGestureRecognizer>>> Registrations = new();
    internal static bool HasContacts(IDrawingElement target) => Registrations.TryGetValue(target, out var registrations) && registrations.Any(reference => reference.TryGetTarget(out var recognizer) && recognizer._contacts.Count > 0);
    private readonly DrawingElement _target;
    private readonly Dictionary<int, Point> _contacts = new();
    private readonly IDisposable[] _handlers;
    private bool _disposed;
    public event EventHandler<DrawingGestureEventArgs>? Gesture;
    public DrawingGestureRecognizer(DrawingElement target)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        if (target.IsDisposed) throw new ObjectDisposedException(nameof(target));
        var registrations = Registrations.GetOrCreateValue(target);
        registrations.RemoveAll(reference => !reference.TryGetTarget(out _)); registrations.Add(new(this));
        _handlers = new[] {
            DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerPressed, Changed),
            DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerMoved, Changed),
            DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerReleased, Changed, handledEventsToo: true),
            DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerCancelled, Changed, handledEventsToo: true) };
        target.VisualRootChanged += RootChanged; target.Disposed += Disposed;
        target.LostFocus += Disposed;
    }
    private (Point Center, double Distance, double Angle) Metrics()
    {
        var points = _contacts.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray();
        var center = new Point(points.Average(p => p.X), points.Average(p => p.Y));
        if (points.Length < 2) return (center, 0, 0);
        var dx = points[1].X - points[0].X; var dy = points[1].Y - points[0].Y;
        return (center, Math.Sqrt(dx * dx + dy * dy), Math.Atan2(dy, dx));
    }
    private void Changed(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (_disposed) return;
        if (args.Pointer.Phase == PointerPhase.Cancelled) { Cancel(); return; }
        if (args.Pointer.Device != PointerDeviceType.Touch || args.Pointer.PointerId is not int id) return;
        if (!_target.IsInputEnabled) { Cancel(); return; }
        if (args.Pointer.Phase == PointerPhase.Released)
        {
            if (!_contacts.ContainsKey(id)) return;
            var metrics = Metrics(); _contacts.Remove(id);
            args.Handled |= Emit(_contacts.Count == 0 ? DrawingGesturePhase.Completed : DrawingGesturePhase.Started, metrics.Center, default, 1, 0).Handled;
            return;
        }
        if (args.Handled || args.GetPosition(_target) is not Point point || !DrawingRangeBase.Finite(point.X) || !DrawingRangeBase.Finite(point.Y)) return;
        if (args.Pointer.Phase == PointerPhase.Pressed)
        { _contacts[id] = point; var current = Metrics(); args.Handled |= Emit(DrawingGesturePhase.Started, current.Center, default, 1, 0).Handled; return; }
        if (!_contacts.ContainsKey(id)) return;
        var previous = Metrics(); _contacts[id] = point; var next = Metrics();
        var rotation = next.Angle - previous.Angle;
        while (rotation > Math.PI) rotation -= Math.PI * 2;
        while (rotation < -Math.PI) rotation += Math.PI * 2;
        var e = Emit(DrawingGesturePhase.Updated, next.Center, new(next.Center.X - previous.Center.X, next.Center.Y - previous.Center.Y),
            previous.Distance > .001 ? next.Distance / previous.Distance : 1, rotation);
        args.Handled |= e.Handled;
    }
    private DrawingGestureEventArgs Emit(DrawingGesturePhase phase, Point center, Point delta, double scale, double rotation)
    { var e = new DrawingGestureEventArgs(phase, center, delta, scale, rotation, _contacts.Count); Gesture?.Invoke(this, e); return e; }
    public void Cancel()
    { if (_contacts.Count == 0) return; var metrics = Metrics(); _contacts.Clear(); Emit(DrawingGesturePhase.Cancelled, metrics.Center, default, 1, 0); }
    private void RootChanged(object? sender, DrawingRootChangedEventArgs e) => Cancel();
    private void Disposed(object? sender, EventArgs e) { if (_target.IsDisposed) Dispose(); else Cancel(); }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        if (Registrations.TryGetValue(_target, out var registrations)) registrations.RemoveAll(reference => !reference.TryGetTarget(out var recognizer) || ReferenceEquals(recognizer, this));
        foreach (var handler in _handlers) handler.Dispose();
        _target.VisualRootChanged -= RootChanged; _target.Disposed -= Disposed; _target.LostFocus -= Disposed;
        try { Cancel(); } finally { Gesture = null; }
    }
}
