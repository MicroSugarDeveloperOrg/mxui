using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Shares an ancestor's event without copying its multicast list for every retiring target.
/// The consuming cascade owns the lease; a live ancestor does not own detached controls.</summary>
internal sealed class DrawingStyleInputObserver
{
    private static readonly ConditionalWeakTable<IStyleable, DrawingStyleInputObserver> Sources = new();
    [ThreadStatic] private static HashSet<(DrawingStyleSheet Sheet, IStyleable? Scope)>? _checkedSheets;
    [ThreadStatic] private static bool _evaluatingStateEligibility;
    private readonly IStyleable _source;
    private Entry? _first, _last;
    private Entry[]? _snapshot;
    private int _count, _nextPrune = 64;
    private readonly bool _builtInSource;
    private bool _stateEligibilityDirty = true, _needsStateSnapshot;
    private long _metadataVersion;

    private DrawingStyleInputObserver(IStyleable source)
    {
        _source = source;
        _builtInSource = source is DrawingControl control && control.HasFrameworkStatePolicy;
    }
    internal void InvalidateStateEligibility() => _stateEligibilityDirty = true;
    internal static void InvalidateEligibility(IDisposable? subscription)
    {
        if (subscription is Registration registration) registration.InvalidateSourceEligibility();
    }
    internal bool NeedsStateSnapshot
    {
        get
        {
            if (!_builtInSource) return true;
            var source = (DrawingControl)_source;
            if (!_stateEligibilityDirty && _metadataVersion == source.StyleMetadataVersion)
                return _needsStateSnapshot;
            _stateEligibilityDirty = false; _metadataVersion = source.StyleMetadataVersion;
            using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Input.StateEligibility", nameof(DrawingStyleInputObserver));
            return _needsStateSnapshot = EvaluateNeedsStateSnapshot();
        }
    }

    private bool EvaluateNeedsStateSnapshot()
    {
        HashSet<(DrawingStyleSheet Sheet, IStyleable? Scope)>? checkedSheets = null;
        var ownsGuard = false;
        if (!_evaluatingStateEligibility)
        {
            _evaluatingStateEligibility = true;
            ownsGuard = true;
            checkedSheets = _checkedSheets ??= new();
            checkedSheets.Clear();
        }
        try
        {
            for (var item = _first; item is not null; )
            {
                var next = item.Next;
                if (item.NeedsStates(_source, checkedSheets)) return true;
                item = next;
            }
            return false;
        }
        finally
        {
            if (ownsGuard)
            {
                checkedSheets?.Clear();
                _evaluatingStateEligibility = false;
            }
        }
    }

    internal static IDisposable Attach(IStyleable source, EventHandler changed)
        => Sources.GetValue(source, static key => new(key)).Add(changed);

    internal static void NotifyConditionalClassesChanged(IStyleable source)
    {
        if (Sources.TryGetValue(source, out var observer)) observer.Changed(source, EventArgs.Empty);
    }

    private Registration Add(EventHandler changed)
    {
        _stateEligibilityDirty = true;
        if (_count >= _nextPrune)
        {
            for (var entry = _first; entry is not null; )
            {
                var next = entry.Next;
                entry.Prune();
                entry = next;
            }
            _nextPrune = (int)Math.Min(int.MaxValue, Math.Max(64L, _count * 2L));
        }
        var registration = new Registration(this, changed);
        var item = registration.Entry;
        item.Previous = _last;
        if (_last is null) _first = item; else _last.Next = item;
        _last = item; _snapshot = null;
        var first = _count++ == 0;
        try { if (first) _source.StyleChanged += Changed; }
        catch { registration.Dispose(); throw; }
        return registration;
    }

    private void Remove(Entry entry)
    {
        _stateEligibilityDirty = true;
        if (entry.Previous is { } previous) previous.Next = entry.Next; else _first = entry.Next;
        if (entry.Next is { } next) next.Previous = entry.Previous; else _last = entry.Previous;
        entry.Previous = entry.Next = null; _snapshot = null;
        if (--_count == 0) _source.StyleChanged -= Changed;
    }

    private Entry[] Snapshot()
    {
        if (_snapshot is not null) return _snapshot;
        if (_count == 0) return _snapshot = Array.Empty<Entry>();
        var snapshot = new Entry[_count]; var index = 0;
        for (var item = _first; item is not null; item = item.Next) snapshot[index++] = item;
        return _snapshot = snapshot;
    }

    private void Changed(object? sender, EventArgs args)
    {
        // Keep source/args and event exception behavior. Mutations affect the next
        // notification; an in-flight ordered snapshot never traverses removed links.
        foreach (var entry in Snapshot()) entry.Invoke(sender, args);
    }

    private sealed class Entry(DrawingStyleInputObserver owner, Registration registration)
    {
        internal Entry? Previous, Next;
        private readonly WeakReference<Registration> _registration = new(registration);
        private bool _removed;
        internal void Invoke(object? sender, EventArgs args)
        { if (_registration.TryGetTarget(out var lease)) lease.Invoke(sender, args); else Remove(); }
        internal bool NeedsStates(IStyleable source, HashSet<(DrawingStyleSheet Sheet, IStyleable? Scope)>? checkedSheets)
        {
            if (_registration.TryGetTarget(out var lease)) return lease.NeedsStates(source, checkedSheets);
            Remove(); return false;
        }
        internal void Prune() { if (!_registration.TryGetTarget(out _)) Remove(); }
        internal void Remove() { if (_removed) return; _removed = true; owner.Remove(this); }
    }

    private sealed class Registration : IDisposable
    {
        private readonly DrawingStyleInputObserver _owner;
        private EventHandler? _changed;
        internal Entry Entry { get; }
        internal Registration(DrawingStyleInputObserver owner, EventHandler changed)
        { _owner = owner; _changed = changed; Entry = new Entry(owner, this); }
        internal void Invoke(object? sender, EventArgs args) => _changed?.Invoke(sender, args);
        internal void InvalidateSourceEligibility() { if (_changed is not null) _owner.InvalidateStateEligibility(); }
        internal bool NeedsStates(IStyleable source, HashSet<(DrawingStyleSheet Sheet, IStyleable? Scope)>? checkedSheets)
            => _changed is { } changed && (changed.Target is not DrawingStyleCascade cascade || cascade.CanObserveSourceStates(source, checkedSheets));
        public void Dispose()
        {
            if (_changed is null) return;
            _changed = null; Entry.Remove();
        }
    }
}
