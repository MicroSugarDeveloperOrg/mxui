using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A contextual used color, evaluated at each target rather than at variable declaration.</summary>
public sealed class DrawingCurrentColor : IBindableValueFactory
{
    public static DrawingCurrentColor Instance { get; } = new();
    private DrawingCurrentColor() { }
    public object Evaluate(BindableObject target, BindableProperty property)
        => target is DrawingElement element ? new Stream(element, property) :
            throw new ArgumentException("currentColor needs a drawing target.", nameof(target));

    private sealed class Stream(DrawingElement target, BindableProperty property) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            var lease = new Lease(target, property, publish);
            try { lease.Start(); return lease; } catch { lease.Dispose(); throw; }
        }
    }
    private sealed class Lease(DrawingElement target, BindableProperty property, Action<bool, object?> publish) : IDisposable
    {
        private readonly List<IDisposable> _subscriptions = new();
        private readonly List<(BindableObject Owner, BindableProperty? Foreground)> _owners = new();
        private bool _disposed, _hasColor;
        private Color _color;
        internal void Start()
        {
            if (property.PropertyType != typeof(Color) && property.PropertyType != typeof(Color?) &&
                !(typeof(Brush).IsAssignableFrom(property.PropertyType) && property.PropertyType.IsAssignableFrom(typeof(SolidColorBrush))))
                throw new ArgumentException("currentColor requires a Color or Brush property.");
            target.AncestryChanged += AncestryChanged;
            Rebuild();
        }
        private void AncestryChanged(object? sender, EventArgs args) { if (!_disposed) Rebuild(); }
        private void Rebuild()
        {
            foreach (var subscription in _subscriptions) subscription.Dispose();
            _subscriptions.Clear();
            _owners.Clear();
            var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
            for (IDrawingElement? node = target; node is not null && seen.Add(node); node = node.LogicalParent ?? node.TemplatedParent)
                if (node is BindableObject observable)
                {
                    if (!ReferenceEquals(node, target) || property.Name != "Foreground")
                        _owners.Add((observable, BindableProperty.FindRegistered(observable.GetType(), "Foreground")));
                    _subscriptions.Add(new DrawingWeakPropertySubscription<Lease>(observable, this,
                        static (lease, _, args, _) => { if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == "Foreground") lease.Refresh(); }));
                }
            Refresh();
        }
        private void Refresh()
        {
            if (_disposed || target.IsDisposed) return;
            var color = Colors.Black;
            // color:currentColor computes to the inherited color, avoiding a self cycle.
            for (var index = 0; index < _owners.Count; index++)
            {
                var owner = _owners[index];
                var foreground = owner.Foreground ?? BindableProperty.FindRegistered(owner.Owner.GetType(), "Foreground");
                if (foreground is not null && owner.Foreground is null) _owners[index] = (owner.Owner, foreground);
                if (foreground is null) continue;
                var value = owner.Owner.GetValue(foreground);
                if (value is Brush brush)
                { color = DrawingTextBrush.SolidColor(brush); break; }
                if (value is Color direct)
                { color = direct; break; }
            }
            if (_hasColor && color == _color) return;
            _color = color; _hasColor = true;
            publish(true, typeof(Brush).IsAssignableFrom(property.PropertyType) ? new SolidColorBrush(color) : color);
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true; target.AncestryChanged -= AncestryChanged;
            foreach (var subscription in _subscriptions) subscription.Dispose();
            _subscriptions.Clear();
            _owners.Clear();
        }
    }
}
