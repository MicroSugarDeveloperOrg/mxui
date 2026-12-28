using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

/// <summary>
/// UI-thread-only bounded LRU. Eviction releases cache ownership, not live layout leases.
/// </summary>
internal sealed class WasmTextLayoutCache
{
    private const int Capacity = 512;

    internal sealed class Entry
    {
        private int _references = 1;
        internal JSObject Native { get; }
        internal TextLayoutMetrics Metrics { get; }
        internal Entry(JSObject native, TextLayoutMetrics metrics) { Native = native; Metrics = metrics; }
        internal void Retain()
        {
            if (_references == 0) throw new ObjectDisposedException(nameof(Entry));
            _references++;
        }
        internal void Release()
        {
            if (--_references != 0) return;
            try { WasmDrawingInterop.DisposeTextLayout(Native); }
            finally { Native.Dispose(); }
        }
    }

    private readonly Dictionary<WasmTextLayoutKey, LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _recent = new();
    private readonly Dictionary<Entry, WasmTextLayoutKey> _keys = new();

    public WasmTextLayoutCache(object owner) { _ = owner ?? throw new ArgumentNullException(nameof(owner)); }

    public bool TryGet(
        WasmTextLayoutKey key,
        out Entry entry)
    {
        if (_entries.TryGetValue(key, out var node))
        {
            _recent.Remove(node);
            _recent.AddLast(node);
            entry = node.Value;
            return true;
        }
        entry = null!;
        return false;
    }

    public Entry Add(
        WasmTextLayoutKey key,
        JSObject native, TextLayoutMetrics metrics)
    {
        if (_entries.TryGetValue(key, out var existing)) Remove(existing);
        if (_entries.Count >= Capacity) Remove(_recent.First!);
        var entry = new Entry(native, metrics);
        _entries.Add(key, _recent.AddLast(entry));
        _keys.Add(entry, key);
        return entry;
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        _entries.Remove(_keys[node.Value]);
        _keys.Remove(node.Value);
        _recent.Remove(node);
        node.Value.Release();
    }

    /// <summary>Release cache references on generation changes and host disposal.</summary>
    public void Clear()
    {
        var entries = _recent.ToArray();
        _entries.Clear(); _keys.Clear(); _recent.Clear();
        DrawingSessionCleanup.Run(entries.Select<Entry, Action>(entry => entry.Release).ToArray());
    }
}
