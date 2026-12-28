namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional implementation helper for functional editor parts. This owns only
/// key predicates, not an editor or a composite. Use on the UI thread.</summary>
public sealed class DrawingTextEditorKeyReservations : IDisposable
{
    private readonly List<Registration> _registrations = [];
    private Registration[] _snapshot = [];
    private bool _disposed;

    public IDisposable Register(Func<KeyEventArgs, bool> reservation)
    {
        if (reservation is null) throw new ArgumentNullException(nameof(reservation));
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingTextEditorKeyReservations));
        var registration = new Registration(this, reservation);
        _registrations.Add(registration);
        try { _snapshot = _registrations.ToArray(); }
        catch { _registrations.Remove(registration); registration.Clear(); throw; }
        return registration;
    }

    /// <summary>Call before editor key handling, never for an independent nested input.
    /// A true result does not set Handled; the existing route executes the composite action.</summary>
    public bool IsReserved(KeyEventArgs key)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (_disposed || key.IsComposing) return false;
        // Callbacks may retire/register leases. New registrations wait for the next key.
        foreach (var registration in _snapshot)
            if (!_disposed && registration.Predicate is { } predicate && predicate(key) &&
                !_disposed && registration.Predicate is not null) return true;
        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var registration in _registrations) registration.Clear();
        _registrations.Clear();
        _snapshot = [];
    }

    private sealed class Registration(DrawingTextEditorKeyReservations owner, Func<KeyEventArgs, bool> predicate) : IDisposable
    {
        private DrawingTextEditorKeyReservations? _owner = owner;
        internal Func<KeyEventArgs, bool>? Predicate { get; private set; } = predicate;
        internal void Clear() { _owner = null; Predicate = null; }
        public void Dispose()
        {
            var owner = _owner;
            Clear();
            owner?._registrations.Remove(this);
            if (owner is not null) owner._snapshot = owner._registrations.ToArray();
        }
    }
}
