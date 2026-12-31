using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One INPC subscription per tree-binding source, with live named dispatch.
/// The binding owns its lease; a long-lived source must not own the binding through this registry.</summary>
internal sealed class DrawingSourcePropertyObserver
{
    private static readonly ConditionalWeakTable<INotifyPropertyChanged, DrawingSourcePropertyObserver> Sources = new();
    private readonly INotifyPropertyChanged _source;
    // Registration churn is common when hundreds of template bindings enter/leave
    // a viewport. Copy on notification, not on every subscription mutation. A local
    // immutable snapshot still isolates callbacks from reentrant add/remove.
    // Each entry links into both ordered groups, so retiring a large subtree
    // doesn't search/shift an ancestor's entire list once per departing lease.
    private sealed class Registrations(bool all = false)
    {
        private Entry? _first, _last;
        private Entry[]? _snapshot;
        internal int Count { get; private set; }
        internal void Add(Entry item)
        {
            ref var links = ref item.Links(all);
            links.Previous = _last;
            if (_last is not null) _last.Links(all).Next = item; else _first = item;
            _last = item; Count++; _snapshot = null;
        }
        internal void Remove(Entry item)
        {
            ref var links = ref item.Links(all);
            if (links.Previous is { } previous) previous.Links(all).Next = links.Next; else _first = links.Next;
            if (links.Next is { } next) next.Links(all).Previous = links.Previous; else _last = links.Previous;
            links = default; Count--; _snapshot = null;
        }
        internal Entry[] Snapshot()
        {
            if (_snapshot is not null) return _snapshot;
            if (Count == 0) return _snapshot = Array.Empty<Entry>();
            var snapshot = new Entry[Count]; var index = 0;
            for (var item = _first; item is not null; item = item.Links(all).Next) snapshot[index++] = item;
            return _snapshot = snapshot;
        }
    }
    private readonly Dictionary<string, Registrations> _named = new(StringComparer.Ordinal);
    private readonly Registrations _all = new(all: true);
    private readonly Registrations _wildcards = new();
    private long _sequence;
    private int _nextPrune = 64;
    private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;

    private DrawingSourcePropertyObserver(INotifyPropertyChanged source) => _source = source;

    internal static IDisposable Attach(INotifyPropertyChanged source, string? property, Action changed)
        => Sources.GetValue(source, key => new(key)).Add(property, changed);

    internal static IDisposable Attach(INotifyPropertyChanged source, Action<PropertyChangedEventArgs> changed)
        => Sources.GetValue(source, key => new(key)).Add(null, null, changed);

    private Registration Add(string? property, Action? changed, Action<PropertyChangedEventArgs>? changedWithArgs = null)
    {
        if (_all.Count >= _nextPrune)
        {
            foreach (var entry in _all.Snapshot()) entry.Prune();
            _nextPrune = (int)Math.Min(int.MaxValue, Math.Max(64L, _all.Count * 2L));
        }
        var registration = new Registration(this, string.IsNullOrEmpty(property) ? null : property, changed, changedWithArgs, System.Threading.Interlocked.Increment(ref _sequence));
        var item = registration.Entry;
        var first = _all.Count == 0;
        _all.Add(item);
        if (item.Property is { } name)
        {
            if (!_named.TryGetValue(name, out var registrations)) _named.Add(name, registrations = new());
            registrations.Add(item);
        }
        else _wildcards.Add(item);
        try { if (first) _source.PropertyChanged += Changed; }
        catch { registration.Dispose(); throw; }
        return registration;
    }

    private void Remove(Entry registration)
    {
        _all.Remove(registration);
        if (registration.Property is { } name)
        {
            var remaining = _named[name]; remaining.Remove(registration);
            if (remaining.Count == 0) _named.Remove(name);
        }
        else _wildcards.Remove(registration);
        if (_all.Count == 0) _source.PropertyChanged -= Changed;
    }

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId &&
            MxuiApplication.SharedApplication?.Dispatcher is { IsInvokeRequired: true } dispatcher)
            Post(dispatcher, args);
        else Notify(args, long.MaxValue);
    }

    private void Post(IMxuiDispatcher dispatcher, PropertyChangedEventArgs args)
    {
        // Only the UI thread may inspect the registration lists. Exclude new
        // subscribers that arrive while this notification is queued.
        var last = System.Threading.Volatile.Read(ref _sequence);
        dispatcher.Invoke(() => Notify(args, last));
    }

    private void Notify(PropertyChangedEventArgs args, long last)
    {
        // Immutable arrays preserve notification order and the invocation snapshot
        // when a callback attaches, removes or reparents another binding.
        if (string.IsNullOrEmpty(args.PropertyName))
        {
            foreach (var registration in _all.Snapshot()) registration.Invoke(args, last);
            return;
        }
        var named = _named.TryGetValue(args.PropertyName, out var registrations)
            ? registrations.Snapshot() : Array.Empty<Entry>();
        var wildcards = _wildcards.Snapshot();
        var namedIndex = 0; var wildcardIndex = 0;
        while (namedIndex < named.Length || wildcardIndex < wildcards.Length)
        {
            if (wildcardIndex == wildcards.Length || namedIndex < named.Length &&
                named[namedIndex].Sequence < wildcards[wildcardIndex].Sequence)
                named[namedIndex++].Invoke(args, last);
            else wildcards[wildcardIndex++].Invoke(args, last);
        }
    }

    private sealed class Entry(DrawingSourcePropertyObserver owner, Registration registration, string? property, long sequence)
    {
        internal struct Link { internal Entry? Previous, Next; }
        private Link _all, _group;
        internal ref Link Links(bool all) { if (all) return ref _all; return ref _group; }
        private readonly WeakReference<Registration> _registration = new(registration);
        private bool _removed;
        internal string? Property => property;
        internal long Sequence => sequence;
        internal void Invoke(PropertyChangedEventArgs args, long last)
        {
            if (_removed || Sequence > last) return;
            if (_registration.TryGetTarget(out var target)) target.Invoke(args); else Remove();
        }
        internal void Prune() { if (!_registration.TryGetTarget(out _)) Remove(); }
        internal void Remove() { if (_removed) return; _removed = true; owner.Remove(this); }
    }
    private sealed class Registration : IDisposable
    {
        private bool _disposed;
        private Action? _changed;
        private Action<PropertyChangedEventArgs>? _changedWithArgs;
        internal Entry Entry { get; }
        internal Registration(DrawingSourcePropertyObserver owner, string? property, Action? changed,
            Action<PropertyChangedEventArgs>? changedWithArgs, long sequence)
        { _changed = changed; _changedWithArgs = changedWithArgs; Entry = new Entry(owner, this, property, sequence); }
        internal void Invoke(PropertyChangedEventArgs args)
        { if (!_disposed) { if (_changedWithArgs is { } notify) notify(args); else _changed!(); } }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _changed = null;
            _changedWithArgs = null;
            Entry.Remove();
        }
    }
}
