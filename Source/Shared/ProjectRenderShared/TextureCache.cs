using System.Collections.Generic;

namespace MicroSugar.Mxui.Rendering;

// Each device stamps both queues with one clock. Only their heads need comparing.
internal sealed class TextureCache<TKey, TValue> where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value, long Stamp)>> _entries = new();
    private readonly LinkedList<(TKey Key, TValue Value, long Stamp)> _order = new();

    internal long Oldest => _order.First?.Value.Stamp ?? long.MaxValue;
    internal int Count => _entries.Count;
    internal Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value, long Stamp)>>.KeyCollection Keys => _entries.Keys;
    internal TValue this[TKey key] => _entries[key].Value.Value;
    internal IEnumerable<TValue> Values
    {
        get { foreach (var item in _order) yield return item.Value; }
    }

    internal bool TryGetValue(TKey key, ref long clock, out TValue value)
    {
        if (!_entries.TryGetValue(key, out var node))
        {
            value = default!;
            return false;
        }
        value = node.Value.Value;
        node.Value = (key, value, ++clock);
        if (node != _order.Last)
        {
            _order.Remove(node);
            _order.AddLast(node);
        }
        return true;
    }

    internal void Add(TKey key, TValue value, long stamp) =>
        _entries.Add(key, _order.AddLast((key, value, stamp)));

    internal void Remove(TKey key)
    {
        _order.Remove(_entries[key]);
        _entries.Remove(key);
    }

    internal TValue TakeOldest()
    {
        var entry = _order.First!.Value;
        _entries.Remove(entry.Key);
        _order.RemoveFirst();
        return entry.Value;
    }

    internal void Clear()
    {
        _entries.Clear();
        _order.Clear();
    }
}
