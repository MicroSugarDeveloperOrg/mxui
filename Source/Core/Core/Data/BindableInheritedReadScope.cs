using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>UI-thread, single-read-pass reuse of ancestor contributions, never defaults or user policies.</summary>
internal sealed class BindableInheritedReadScope : IDisposable
{
    [ThreadStatic] internal static BindableInheritedReadScope? Current;
    private Dictionary<Key, Contribution> _values = new();
    // Direct slots avoid repeated struct-key and property-version dictionary
    // lookups on hot reads in the Wasm interpreter. Wide passes retain their
    // selective dictionary behind this front cache; collisions are only misses.
    private const int SlotCapacity = 128;
    private readonly Slot[] _slots = new Slot[SlotCapacity];
    private readonly bool _bounded;
    private readonly int _maximumEntries;
    private int _slotCount;
    private struct Slot
    {
        internal BindableObject? Owner;
        internal BindableProperty? Property;
        internal Contribution Value;
    }
    private readonly Dictionary<BindableProperty, long> _propertyVersions = new();
    private BindableInheritedReadScope? _previous;
    private bool _entered;
    private int _thread;
    internal long Version { get; private set; }
    internal int Count => _bounded ? _slotCount : _values.Count;
    internal BindableInheritedReadScope(bool bounded = false, int maximumEntries = int.MaxValue)
    {
        _bounded = bounded;
        _maximumEntries = maximumEntries;
    }
    private static int SlotIndex(BindableObject owner, BindableProperty property)
    {
        var hash = unchecked((uint)(owner.ReferenceHash * 397 ^ property.ReferenceHash));
        return (int)(hash ^ (hash >> 16)) & (SlotCapacity - 1);
    }

    internal BindableInheritedReadScope Enter()
    {
        if (_entered) throw new InvalidOperationException("Inherited read scope is already active.");
        _entered = true;
        _thread = Environment.CurrentManagedThreadId;
        _previous = Current;
        Current = this;
        Reset();
        return this;
    }

    internal bool TryGet(BindableObject owner, BindableProperty property, out bool found, out object? value)
    {
        ref var slot = ref _slots[SlotIndex(owner, property)];
        if (ReferenceEquals(slot.Owner, owner) && ReferenceEquals(slot.Property, property) && slot.Value.Version == Version)
        { found = slot.Value.Found; value = slot.Value.Value; return true; }
        if (_bounded) { found = false; value = null; return false; }
        if (_values.TryGetValue(new Key(owner, property), out var contribution) && contribution.Version == PropertyVersion(property))
        {
            found = contribution.Found; value = contribution.Value;
            StoreSlot(ref slot, owner, property, found, value);
            return true;
        }
        found = false; value = null; return false;
    }
    internal void Store(BindableObject owner, BindableProperty property, bool found, object? value, long version)
    {
        // GetInheritedParent is virtual and may commit a write while being read.
        if (Version != version) return;
        StoreSlot(ref _slots[SlotIndex(owner, property)], owner, property, found, value);
        if (_bounded || _values.Count >= _maximumEntries) return;
        _values[new Key(owner, property)] = new Contribution(found, value, PropertyVersion(property));
    }
    private void StoreSlot(ref Slot slot, BindableObject owner, BindableProperty property, bool found, object? value)
    {
        if (slot.Owner is null) _slotCount++;
        slot = new Slot { Owner = owner, Property = property, Value = new Contribution(found, value, Version) };
    }
    // A contribution is current while its version equals its property's version. Versions are unique and increasing: an
    // untouched property shares the epoch of the last full invalidation, a selectively invalidated one gets its own.
    private long _epoch;
    private long PropertyVersion(BindableProperty property) => _propertyVersions.TryGetValue(property, out var version) ? version : _epoch;
    private void InvalidateProperty(BindableProperty property)
    {
        // Broad read passes keep selective invalidation. Short style passes can
        // cheaply retire every slot, avoiding a second version dictionary.
        if (_bounded) { Clear(); return; }
        _propertyVersions[property] = ++Version;
    }
    // A full invalidation (one per ancestry change while items are realized) retires every contribution by advancing the
    // epoch. Discarding a large dictionary each time made each realized item regrow it on the large object heap, and
    // clearing it each time cost its whole capacity per change. Retired entries are cleared in place only once they reach
    // the size bound, which spreads that cost over at least as many stores.
    internal void Clear()
    {
        _epoch = ++Version;
        _propertyVersions.Clear();
        Array.Clear(_slots, 0, _slots.Length); _slotCount = 0;
        if (_values.Count >= RetainedEntryLimit) _values.Clear();
    }
    internal const int RetainedEntryLimit = 4096;
    // Nothing survives a pass; a large pass releases its storage instead of keeping it for every later pass.
    private void Reset()
    {
        if (_values.Count > RetainedEntryLimit) _values = new();
        else _values.Clear();
        Clear();
    }
    internal static void Invalidate(BindableProperty? property = null)
    {
        // All value contributors commit here before invoking user callbacks.
        if (property is null || (property.Options & BindablePropertyOptions.AffectsInputPolicy) != 0)
            DrawingInputPolicyRevision.Invalidate();
        if (property is not null && !property.Inherits) return;
        for (var scope = Current; scope is not null; scope = scope._previous)
            if (property is null) scope.Clear(); else scope.InvalidateProperty(property);
    }
    public void Dispose()
    {
        if (!_entered) return;
        if (_thread != Environment.CurrentManagedThreadId || !ReferenceEquals(Current, this))
            throw new InvalidOperationException("Inherited read scopes must end on their owning thread in LIFO order.");
        Current = _previous;
        _previous = null;
        _entered = false;
        Reset(); // No element or property value survives the read pass, including exceptions.
    }
    private readonly struct Contribution
    {
        internal readonly bool Found;
        internal readonly object? Value;
        internal readonly long Version;
        internal Contribution(bool found, object? value, long version) { Found = found; Value = value; Version = version; }
    }
    private readonly struct Key : IEquatable<Key>
    {
        private readonly BindableObject _owner;
        private readonly BindableProperty _property;
        internal Key(BindableObject owner, BindableProperty property) { _owner = owner; _property = property; }
        public bool Equals(Key other) => ReferenceEquals(_owner, other._owner) && ReferenceEquals(_property, other._property);
        public override bool Equals(object? obj) => obj is Key other && Equals(other);
        public override int GetHashCode() => unchecked(_owner.ReferenceHash * 397 ^ _property.ReferenceHash);
    }
}
