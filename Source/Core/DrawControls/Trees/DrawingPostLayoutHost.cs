namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reusable UI-thread registry for optional post-layout work. Registrations do not own their elements.</summary>
public sealed class DrawingPostLayoutHost(IDrawingRoot root) : IDisposable
{
    private readonly IDrawingRoot _root = root ?? throw new ArgumentNullException(nameof(root));
    private readonly HashSet<Registration> _registrations = new();
    private Registration[]? _snapshot;
    private bool _disposed, _refreshing;
    public IDisposable Register(IDrawingElement owner, Action refresh)
    {
        if (_disposed || _root.IsDisposed) throw new ObjectDisposedException(nameof(DrawingPostLayoutHost));
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        if (refresh is null) throw new ArgumentNullException(nameof(refresh));
        if (owner.IsDisposed || !ReferenceEquals(DrawingTree.GetVisualRoot(owner), _root))
            throw new InvalidOperationException("The owner must belong to this root.");
        var registration = new Registration(this, owner, refresh);
        _registrations.Add(registration); _snapshot = null; return registration;
    }
    public void Refresh()
    {
        if (_disposed || _root.IsDisposed || _refreshing) return;
        _refreshing = true;
        try
        {
            var notifications = new DrawingNotificationBatch();
            foreach (var registration in _snapshot ??= _registrations.ToArray())
                if (registration.IsCurrent) notifications.Run(registration.Refresh);
                else notifications.Dispose(registration);
            notifications.ThrowIfAny();
        }
        finally { _refreshing = false; }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        var cleanup = new DrawingNotificationBatch();
        foreach (var registration in _registrations.ToArray()) cleanup.Dispose(registration);
        cleanup.ThrowIfAny();
    }
    private sealed class Registration : IDisposable
    {
        private DrawingPostLayoutHost? _host;
        private IDrawingElement? _owner;
        private Action? _refresh;
        internal Registration(DrawingPostLayoutHost host, IDrawingElement owner, Action refresh)
        {
            _host = host; _owner = owner; _refresh = refresh;
            try
            {
                owner.Disposed += Removed; owner.AncestryChanged += Removed;
                if (owner is IDrawingRootAware aware) aware.VisualRootChanged += RootChanged;
            }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(Dispose); cleanup.ThrowIfAny(); throw;
            }
        }
        internal bool IsCurrent => _host is { _disposed: false } host && _owner is { IsDisposed: false } owner &&
            ReferenceEquals(DrawingTree.GetVisualRoot(owner), host._root);
        // The host checks this registration immediately before invoking it.
        // No application callback runs between that check and this call.
        internal void Refresh() => _refresh?.Invoke();
        private void Removed(object? sender, EventArgs e) { if (!IsCurrent) Dispose(); }
        private void RootChanged(object? sender, DrawingRootChangedEventArgs e) => Removed(sender, EventArgs.Empty);
        public void Dispose()
        {
            var host = _host; var owner = _owner; _host = null; _owner = null; _refresh = null;
            if (owner is null) return;
            if (host is not null) { host._registrations.Remove(this); host._snapshot = null; }
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => owner.Disposed -= Removed);
            cleanup.Run(() => owner.AncestryChanged -= Removed);
            if (owner is IDrawingRootAware aware) cleanup.Run(() => aware.VisualRootChanged -= RootChanged);
            cleanup.ThrowIfAny();
        }
    }
}
