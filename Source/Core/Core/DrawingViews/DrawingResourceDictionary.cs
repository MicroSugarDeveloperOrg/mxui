using System.Collections;
using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Platform-independent resources for drawing elements. Local entries are enumerated through
/// <see cref="IDictionary{TKey,TValue}"/>; resolved lookup additionally considers the selected
/// theme dictionary and merged dictionaries, with later merged dictionaries taking precedence.
/// </summary>
public sealed partial class DrawingResourceDictionary : IDictionary<object, object?>
{
    private Dictionary<object, object?>? _entries;
    private MergedDictionaryCollection? _merged;
    private ThemeDictionaryMap? _themes;
    private bool? _containsResources = false;
    // Reverse graph edges have the same lifetime as the existing forwarding event
    // subscriptions. Counts cover shared/duplicate merged and theme references.
    private Dictionary<long, ParentLink>? _parents;
    private int _nextParentPrune = 64;
    private static long _nextIdentity;
    private readonly long _identity = System.Threading.Interlocked.Increment(ref _nextIdentity);
    private sealed class ParentLink(DrawingResourceDictionary parent)
    { internal readonly WeakReference<DrawingResourceDictionary> Parent = new(parent); internal int Count = 1; }
    private long _invalidationVersion;
    private static long _nextInvalidationVersion;

    public DrawingResourceDictionary() { }

    private Dictionary<object, object?> EnsureEntries() => _entries ??= new();
    private MergedDictionaryCollection EnsureMerged() => _merged ??= new MergedDictionaryCollection(this);
    private ThemeDictionaryMap EnsureThemes() => _themes ??= new ThemeDictionaryMap(this);

    public event EventHandler<DrawingResourceChangedEventArgs>? Changed;
    public IList<DrawingResourceDictionary> MergedDictionaries => EnsureMerged();
    public IDictionary<object, DrawingResourceDictionary> ThemeDictionaries => EnsureThemes();

    internal IReadOnlyList<DrawingResourceDictionary> ExistingMergedDictionaries
        => (IReadOnlyList<DrawingResourceDictionary>?)_merged ?? Array.Empty<DrawingResourceDictionary>();
    internal bool HasThemeDictionaries => _themes is { Count: > 0 };
    internal IEnumerable<DrawingResourceDictionary> ExistingThemeDictionaries
        => _themes is { Count: > 0 } ? _themes.Values : Array.Empty<DrawingResourceDictionary>();
    internal bool TryGetThemeDictionary(object theme, out DrawingResourceDictionary dictionary)
    {
        if (_themes is { Count: > 0 }) return _themes.TryGetValue(theme, out dictionary);
        dictionary = null!;
        return false;
    }

    // A generated template publishes one resolved ancestry, not each intermediate
    // remove/insert. Public collection mutations keep their immediate semantics.
    internal void ReplaceMergedScope(IReadOnlyList<DrawingResourceDictionary> dictionaries)
    {
        if (_merged is null && dictionaries.Count == 0) return;
        EnsureMerged().ReplaceScope(dictionaries);
    }

    public object? this[object key]
    {
        get
        {
            key = ValidateKey(key);
            return _entries is not null ? _entries[key] : throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary.");
        }
        set
        {
            key = ValidateKey(key);
            var entries = EnsureEntries();
            if (entries.TryGetValue(key, out var oldValue) && Equals(oldValue, value)) return;
            DrawingSourceMap.InvalidateResource(this, key);
            entries[key] = value;
            RaiseChanged(new DrawingResourceChangedEventArgs(key));
        }
    }

    public ICollection<object> Keys => EnsureEntries().Keys;
    public ICollection<object?> Values => EnsureEntries().Values;
    public int Count => _entries?.Count ?? 0;
    public bool IsReadOnly => false;

    public void Add(object key, object? value)
    {
        key = ValidateKey(key);
        EnsureEntries().Add(key, value);
        DrawingSourceMap.InvalidateResource(this, key);
        RaiseChanged(new DrawingResourceChangedEventArgs(key));
    }

    public bool Remove(object key)
    {
        key = ValidateKey(key);
        if (_entries is null || !_entries.Remove(key)) return false;
        DrawingSourceMap.InvalidateResource(this, key);
        RaiseChanged(new DrawingResourceChangedEventArgs(key));
        return true;
    }

    public bool ContainsKey(object key) => _entries is not null && _entries.ContainsKey(ValidateKey(key));
    public bool TryGetValue(object key, out object? value)
    {
        key = ValidateKey(key);
        if (_entries is not null) return _entries.TryGetValue(key, out value);
        value = null;
        return false;
    }

    /// <summary>Resolve theme, local, then merged resources. A stored null is a successful result.</summary>
    public bool TryFindResource(object key, object? theme, out object? value)
    {
        key = ValidateKey(key);
        // Most element scopes are plain (often empty) dictionaries. A local lookup
        // needs no traversal state.
        if (_themes is not { Count: > 0 } && _merged is not { Count: > 0 })
        {
            if (_entries is not null) return _entries.TryGetValue(key, out value);
            value = null;
            return false;
        }
        if (!ContainsResources()) { value = null; return false; }
        return FindInGraph(key, theme, out value);
    }

    public bool TryFindResource(object key, out object? value) => TryFindResource(key, null, out value);

    private bool TryFindResourceCore(object key, object? theme,
        HashSet<DrawingResourceDictionary> visited, out object? value)
    {
        if (_themes is not { Count: > 0 } && _merged is not { Count: > 0 })
        {
            if (_entries is not null) return _entries.TryGetValue(key, out value);
            value = null;
            return false;
        }
        if (!ContainsResources()) { value = null; return false; }
        if (!visited.Add(this))
        {
            value = null;
            return false;
        }
        if (theme is not null && _themes is not null && _themes.TryGetValue(theme, out var themed) &&
            themed.TryFindResourceCore(key, null, visited, out value)) return true;
        if (_themes is not null && _themes.TryGetValue("default", out var fallback) &&
            fallback.TryFindResourceCore(key, null, visited, out value)) return true;
        if (_entries is not null && _entries.TryGetValue(key, out value)) return true;
        if (_merged is not null)
        {
            for (var index = _merged.Count - 1; index >= 0; index--)
                if (_merged[index].TryFindResourceCore(key, theme, visited, out value)) return true;
        }
        value = null;
        return false;
    }

    public void Clear()
    {
        if (_entries is not { Count: > 0 }) return;
        _entries.Clear();
        DrawingSourceMap.InvalidateResource(this, null);
        RaiseChanged(new DrawingResourceChangedEventArgs(null));
    }

    public void Add(KeyValuePair<object, object?> item) => Add(item.Key, item.Value);
    public bool Contains(KeyValuePair<object, object?> item)
        => _entries is not null && ((ICollection<KeyValuePair<object, object?>>)_entries).Contains(item);
    public void CopyTo(KeyValuePair<object, object?>[] array, int arrayIndex)
    {
        if (_entries is not null) ((ICollection<KeyValuePair<object, object?>>)_entries).CopyTo(array, arrayIndex);
        else ((ICollection<KeyValuePair<object, object?>>)Array.Empty<KeyValuePair<object, object?>>()).CopyTo(array, arrayIndex);
    }
    public bool Remove(KeyValuePair<object, object?> item)
    {
        if (_entries is null || !((ICollection<KeyValuePair<object, object?>>)_entries).Remove(item)) return false;
        DrawingSourceMap.InvalidateResource(this, item.Key);
        RaiseChanged(new DrawingResourceChangedEventArgs(item.Key));
        return true;
    }
    public IEnumerator<KeyValuePair<object, object?>> GetEnumerator()
        => _entries is not null
            ? _entries.GetEnumerator()
            : ((IEnumerable<KeyValuePair<object, object?>>)Array.Empty<KeyValuePair<object, object?>>()).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static object ValidateKey(object? key)
        => key ?? throw new ArgumentNullException(nameof(key));

    private void ValidateNested(DrawingResourceDictionary dictionary)
    {
        if (dictionary is null) throw new ArgumentNullException(nameof(dictionary));
        // Every merged/theme edge already maintains a counted reverse link.
        // An unreferenced scope cannot be reached from any other dictionary:
        // adding its first dependency only needs the direct-self check. This
        // is the common fresh-template case, regardless of the theme's size.
        // Dead weak parent links conservatively take the complete graph walk.
        if (ReferenceEquals(dictionary, this) || _parents is { Count: > 0 } &&
            dictionary.ContainsDictionary(this, new HashSet<DrawingResourceDictionary>()))
            throw new InvalidOperationException("Resource dictionary cycles are not allowed.");
    }

    private bool ContainsDictionary(DrawingResourceDictionary sought, HashSet<DrawingResourceDictionary> visited)
    {
        if (ReferenceEquals(this, sought)) return true;
        if (!visited.Add(this)) return false;
        if (_merged is not null)
            foreach (var dictionary in _merged)
                if (dictionary.ContainsDictionary(sought, visited)) return true;
        if (_themes is not null)
            foreach (var dictionary in _themes.Values)
                if (dictionary.ContainsDictionary(sought, visited)) return true;
        return false;
    }

    private void NestedChanged(object? sender, DrawingResourceChangedEventArgs e) => RaiseChanged(e);
    private void ThemeChanged(object theme, DrawingResourceChangedEventArgs e)
        => RaiseChanged(new DrawingResourceChangedEventArgs(e.Key, theme, e.MayChangeLookup));

    private bool ContainsResources(HashSet<DrawingResourceDictionary>? seen = null)
    {
        if (_containsResources is { } cached) return cached;
        if (_entries is { Count: > 0 }) return CacheContainsResources(true);
        if (_merged is not { Count: > 0 } && _themes is not { Count: > 0 }) return CacheContainsResources(false);
        seen ??= new HashSet<DrawingResourceDictionary>();
        if (!seen.Add(this)) return false;
        if (_merged is not null)
            foreach (var dictionary in _merged)
                if (dictionary.ContainsResources(seen)) return CacheContainsResources(true);
        if (_themes is not null)
            foreach (var dictionary in _themes.Values)
                if (dictionary.ContainsResources(seen)) return CacheContainsResources(true);
        return CacheContainsResources(false);
    }
    private bool CacheContainsResources(bool value)
    {
        _containsResources = value;
        return value;
    }
    private void AddParent(DrawingResourceDictionary parent)
    {
        _parents ??= new();
        if (_parents.TryGetValue(parent._identity, out var link)) link.Count++;
        else
        {
            if (_parents.Count >= _nextParentPrune)
            {
                var expired = _parents.Where(pair => !pair.Value.Parent.TryGetTarget(out _)).Select(pair => pair.Key).ToArray();
                foreach (var key in expired) _parents.Remove(key);
                _nextParentPrune = Math.Max(64, _parents.Count * 2);
            }
            _parents.Add(parent._identity, new ParentLink(parent));
        }
    }
    private void RemoveParent(DrawingResourceDictionary parent)
    {
        if (_parents is null || !_parents.TryGetValue(parent._identity, out var link)) return;
        if (--link.Count == 0) _parents.Remove(parent._identity);
    }
    private void InvalidateResourcePresence(long version)
    {
        if (_invalidationVersion == version) return;
        _invalidationVersion = version; _containsResources = null;
        _lookups?.Clear();
        if (_parents is null) return;
        List<long>? expired = null;
        foreach (var pair in _parents)
            if (pair.Value.Parent.TryGetTarget(out var parent)) parent.InvalidateResourcePresence(version);
            else (expired ??= new()).Add(pair.Key);
        if (expired is not null) foreach (var key in expired) _parents.Remove(key);
    }
    private void RaiseChanged(DrawingResourceChangedEventArgs e)
    {
        // Invalidate only this graph and its parents, before any user callback.
        // A child observer can read its parent before the forwarding handler runs.
        // Unrelated template-scope mutations must not discard every warm empty
        // resource graph in the application. Clear graph lookup results before
        // any observer can read the changed dictionary or its parents.
        InvalidateResourcePresence(unchecked(++_nextInvalidationVersion));
        var handlers = Changed;
        var observers = SnapshotObservers();
        List<Exception>? errors = null;
        // Settle framework bindings before application observers inspect them.
        NotifyObservers(observers, e, ref errors);
        if (handlers is not null)
        foreach (EventHandler<DrawingResourceChangedEventArgs> handler in handlers.GetInvocationList())
        {
            try { handler(this, e); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        if (errors is null) return;
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        throw new AggregateException(errors);
    }

    private sealed class MergedDictionaryCollection : Collection<DrawingResourceDictionary>
    {
        private readonly DrawingResourceDictionary _owner;
        internal MergedDictionaryCollection(DrawingResourceDictionary owner) => _owner = owner;
        internal void ReplaceScope(IReadOnlyList<DrawingResourceDictionary> dictionaries)
        {
            if (this.SequenceEqual(dictionaries)) return;
            var differences = new Dictionary<DrawingResourceDictionary, int>();
            var lookupChanged = false;
            foreach (var dictionary in this)
            {
                lookupChanged |= dictionary.ContainsResources();
                differences.TryGetValue(dictionary, out var count); differences[dictionary] = count + 1;
            }
            foreach (var dictionary in dictionaries)
            {
                _owner.ValidateNested(dictionary); // Validate the whole replacement before withdrawing anything.
                lookupChanged |= dictionary.ContainsResources();
                differences.TryGetValue(dictionary, out var count); differences[dictionary] = count - 1;
            }
            foreach (var pair in differences)
                for (var count = pair.Value; count > 0; count--)
                { DrawingResourceSubscriptions.Remove(pair.Key, _owner.NestedChanged); pair.Key.RemoveParent(_owner); }
            Items.Clear();
            foreach (var dictionary in dictionaries) Items.Add(dictionary);
            foreach (var pair in differences)
                for (var count = pair.Value; count < 0; count++)
                { pair.Key.AddParent(_owner); DrawingResourceSubscriptions.Add(pair.Key, _owner.NestedChanged); }
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, lookupChanged));
        }
        protected override void InsertItem(int index, DrawingResourceDictionary item)
        {
            _owner.ValidateNested(item);
            base.InsertItem(index, item);
            item.AddParent(_owner);
            DrawingResourceSubscriptions.Add(item, _owner.NestedChanged);
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, item.ContainsResources()));
        }
        protected override void SetItem(int index, DrawingResourceDictionary item)
        {
            _owner.ValidateNested(item);
            var old = this[index];
            if (ReferenceEquals(old, item)) return;
            var lookupChanged = old.ContainsResources() || item.ContainsResources();
            DrawingResourceSubscriptions.Remove(old, _owner.NestedChanged);
            old.RemoveParent(_owner);
            base.SetItem(index, item);
            item.AddParent(_owner);
            DrawingResourceSubscriptions.Add(item, _owner.NestedChanged);
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, lookupChanged));
        }
        protected override void RemoveItem(int index)
        {
            var lookupChanged = this[index].ContainsResources();
            DrawingResourceSubscriptions.Remove(this[index], _owner.NestedChanged);
            this[index].RemoveParent(_owner);
            base.RemoveItem(index);
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, lookupChanged));
        }
        protected override void ClearItems()
        {
            if (Count == 0) return;
            var lookupChanged = this.Any(dictionary => dictionary.ContainsResources());
            foreach (var dictionary in this)
            { DrawingResourceSubscriptions.Remove(dictionary, _owner.NestedChanged); dictionary.RemoveParent(_owner); }
            base.ClearItems();
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, lookupChanged));
        }
    }

    private sealed class ThemeDictionaryMap : IDictionary<object, DrawingResourceDictionary>
    {
        private static object ThemeKey(object key) => ValidateKey(key is ThemeVariant variant ? variant.Key : key);
        private readonly DrawingResourceDictionary _owner;
        private readonly Dictionary<object, DrawingResourceDictionary> _items = new();
        private readonly Dictionary<object, EventHandler<DrawingResourceChangedEventArgs>> _handlers = new();
        internal ThemeDictionaryMap(DrawingResourceDictionary owner) => _owner = owner;
        public DrawingResourceDictionary this[object key]
        {
            get => _items[ThemeKey(key)];
            set
            {
                key = ThemeKey(key);
                _owner.ValidateNested(value);
                var lookupChanged = value.ContainsResources();
                if (_items.TryGetValue(key, out var old))
                {
                    if (ReferenceEquals(old, value)) return;
                    lookupChanged |= old.ContainsResources();
                    DrawingResourceSubscriptions.Remove(old, _handlers[key]);
                    old.RemoveParent(_owner);
                }
                _items[key] = value;
                EventHandler<DrawingResourceChangedEventArgs> handler = (_, e) => _owner.ThemeChanged(key, e);
                _handlers[key] = handler;
                value.AddParent(_owner);
                DrawingResourceSubscriptions.Add(value, handler);
                _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, lookupChanged));
            }
        }
        public ICollection<object> Keys => _items.Keys;
        public ICollection<DrawingResourceDictionary> Values => _items.Values;
        public int Count => _items.Count;
        public bool IsReadOnly => false;
        public void Add(object key, DrawingResourceDictionary value)
        {
            key = ThemeKey(key);
            if (_items.ContainsKey(key)) throw new ArgumentException("The theme key already exists.", nameof(key));
            this[key] = value;
        }
        public bool ContainsKey(object key) => _items.ContainsKey(ThemeKey(key));
        public bool Remove(object key)
        {
            key = ThemeKey(key);
            if (!_items.TryGetValue(key, out var value)) return false;
            DrawingResourceSubscriptions.Remove(value, _handlers[key]);
            value.RemoveParent(_owner);
            _handlers.Remove(key);
            _items.Remove(key);
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, value.ContainsResources()));
            return true;
        }
        public bool TryGetValue(object key, out DrawingResourceDictionary value)
            => _items.TryGetValue(ThemeKey(key), out value!);
        public void Add(KeyValuePair<object, DrawingResourceDictionary> item) => Add(item.Key, item.Value);
        public void Clear()
        {
            if (_items.Count == 0) return;
            var lookupChanged = _items.Values.Any(dictionary => dictionary.ContainsResources());
            foreach (var pair in _items)
            { DrawingResourceSubscriptions.Remove(pair.Value, _handlers[pair.Key]); pair.Value.RemoveParent(_owner); }
            _items.Clear();
            _handlers.Clear();
            _owner.RaiseChanged(new DrawingResourceChangedEventArgs(null, null, lookupChanged));
        }
        public bool Contains(KeyValuePair<object, DrawingResourceDictionary> item)
            => _items.TryGetValue(ThemeKey(item.Key), out var value) && ReferenceEquals(value, item.Value);
        public void CopyTo(KeyValuePair<object, DrawingResourceDictionary>[] array, int arrayIndex)
            => ((ICollection<KeyValuePair<object, DrawingResourceDictionary>>)_items).CopyTo(array, arrayIndex);
        public bool Remove(KeyValuePair<object, DrawingResourceDictionary> item)
            => Contains(item) && Remove(item.Key);
        public IEnumerator<KeyValuePair<object, DrawingResourceDictionary>> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
