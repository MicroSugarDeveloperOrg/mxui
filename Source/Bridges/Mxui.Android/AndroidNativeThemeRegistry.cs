namespace MicroSugar.Mxui.Android;

/// <summary>One application subscription; connected native controls borrow leases.
/// All registration and rendering callbacks run on the owning UI thread.</summary>
internal sealed class AndroidNativeThemeRegistry(IMxuiApplication app)
{
    // Each connected handler owns its lease and callback. The application must not own the handler.
    private readonly List<WeakReference<Lease>> _leases = new();
    private int _collection;
    private ThemeVariant? _last;
    private bool _queued;
    private bool _refreshing, _dirty;
    private int _generation;
    internal IDisposable Register(Action<ThemeVariant> apply)
    {
        if (apply is null) throw new ArgumentNullException(nameof(apply));
        var collection = GC.CollectionCount(0);
        if (_collection != collection)
        {
            _collection = collection;
            Prune();
        }
        if (_leases.Count == 0)
        { app.RequestedThemeVariantChanged += Requested; app.SystemTheme.Changed += SystemChanged; _last = app.ActualThemeVariant; _generation++; }
        var lease = new Lease(this, apply); _leases.Add(new(lease));
        try { apply(app.ActualThemeVariant); return lease; }
        catch { lease.Dispose(); throw; }
    }
    private ThemeVariant CurrentVariant => app.ActualThemeVariant;
    private void Requested(object? sender, EventArgs args) => Schedule();
    private void SystemChanged(object? sender, ThemeChangedEventArgs args) => Schedule();
    private void Schedule()
    {
        if (_leases.Count == 0) return;
        if (_refreshing && !app.Dispatcher.IsInvokeRequired) { _dirty = true; return; }
        if (!app.Dispatcher.IsInvokeRequired) { Refresh(); return; }
        if (_queued) return; _queued = true; var generation = _generation;
        app.Dispatcher.Invoke(() => { if (generation != _generation) return; _queued = false; Refresh(); });
    }
    private void Refresh()
    {
        if (_leases.Count == 0) return;
        Prune();
        if (_leases.Count == 0) return;
        if (_refreshing) { _dirty = true; return; }
        _refreshing = true;
        try
        {
            var force = false;
            do
            {
                _dirty = false; var variant = app.ActualThemeVariant; if (!force && Equals(variant, _last)) break;
                foreach (var entry in _leases.ToArray())
                { if (entry.TryGetTarget(out var lease) && lease.IsActive) lease.Apply(variant); if (_dirty) break; }
                force = _dirty;
                if (!_dirty) _last = variant;
            } while (_dirty && _leases.Count > 0);
        }
        finally { _refreshing = false; }
    }
    private void Prune()
    {
        if (_leases.RemoveAll(static entry => !entry.TryGetTarget(out _)) != 0) UnsubscribeIfEmpty();
    }

    private void Remove(Lease lease)
    {
        _leases.RemoveAll(entry => !entry.TryGetTarget(out var current) || current == lease);
        UnsubscribeIfEmpty();
    }

    private void UnsubscribeIfEmpty()
    {
        if (_leases.Count != 0) return;
        app.RequestedThemeVariantChanged -= Requested; app.SystemTheme.Changed -= SystemChanged;
        _generation++; _queued = false; _last = null;
    }
    private sealed class Lease(AndroidNativeThemeRegistry owner, Action<ThemeVariant> apply) : IDisposable, INativeThemeScope
    {
        private AndroidNativeThemeRegistry? _owner = owner;
        public bool IsActive => _owner is not null;
        private ThemeVariant? _scope;

        public void Apply(ThemeVariant variant)
        {
            if (_scope is null) apply(variant);
        }

        void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
        {
            if (_owner is null || Equals(_scope, variant)) return;
            _scope = variant;
            apply(variant ?? _owner.CurrentVariant);
        }

        public void Dispose() { var current = _owner; _owner = null; current?.Remove(this); }
    }
}
