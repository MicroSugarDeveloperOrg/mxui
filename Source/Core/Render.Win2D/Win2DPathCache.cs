using Microsoft.Graphics.Canvas.Geometry;

namespace MicroSugar.Mxui.Rendering.Win2D;

/// <summary>UI-thread-owned bounded native geometry cache. Immutable DrawingPath instances
/// may be shared by many template parts; arbitrary mutable IDrawingPath implementations are
/// never cached. Native entries cannot outlive their drawing device.</summary>
internal sealed class Win2DPathCache : IDisposable
{
    private readonly Dictionary<(DrawingPath Path, DrawingFillRule Rule), Entry> _entries = new(PathComparer.Instance);
    private readonly LinkedList<(DrawingPath Path, DrawingFillRule Rule)> _lru = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private int _commands;
    internal long BuildCount { get; private set; }
    // Rounded borders and template outlines may construct equivalent immutable snapshots
    // every frame. Identity-only caching misses all of those paths. Compare actual commands
    // after hashing (including collisions); never treat a hash as proof of equality.
    private sealed class PathComparer : IEqualityComparer<(DrawingPath Path, DrawingFillRule Rule)>
    {
        internal static readonly PathComparer Instance = new();
        public bool Equals((DrawingPath Path, DrawingFillRule Rule) x, (DrawingPath Path, DrawingFillRule Rule) y)
        {
            if (x.Rule != y.Rule) return false;
            if (ReferenceEquals(x.Path, y.Path)) return true;
            var a = x.Path.Commands; var b = y.Path.Commands;
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                var first = a[i]; var second = b[i];
                if (first.Kind != second.Kind || first.P1.X != second.P1.X || first.P1.Y != second.P1.Y ||
                    first.P2.X != second.P2.X || first.P2.Y != second.P2.Y || first.P3.X != second.P3.X || first.P3.Y != second.P3.Y) return false;
            }
            return true;
        }
        public int GetHashCode((DrawingPath Path, DrawingFillRule Rule) key)
        {
            var hash = new HashCode(); hash.Add(key.Rule);
            foreach (var command in key.Path.Commands)
            {
                hash.Add(command.Kind); hash.Add(command.P1.X); hash.Add(command.P1.Y);
                hash.Add(command.P2.X); hash.Add(command.P2.Y); hash.Add(command.P3.X); hash.Add(command.P3.Y);
            }
            return hash.ToHashCode();
        }
    }
    private sealed class Entry(CanvasGeometry geometry, int commands,
        LinkedListNode<(DrawingPath Path, DrawingFillRule Rule)> node)
    {
        internal readonly CanvasGeometry Geometry = geometry;
        internal readonly int Commands = commands;
        internal readonly LinkedListNode<(DrawingPath Path, DrawingFillRule Rule)> Node = node;
        internal int Readers;
        internal bool Retired;
        internal void Retire() { Retired = true; if (Readers == 0) Geometry.Dispose(); }
    }
    internal sealed class Lease : IDisposable
    {
        private Entry? _entry;
        private readonly int _thread;
        private Lease(Entry entry, int thread) { _entry = entry; _thread = thread; entry.Readers++; }
        internal CanvasGeometry Geometry => _entry?.Geometry ?? throw new ObjectDisposedException(nameof(Lease));
        public void Dispose()
        {
            if (_entry is not { } entry) return;
            if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Release geometry on its drawing thread.");
            _entry = null;
            if (--entry.Readers == 0 && entry.Retired) entry.Geometry.Dispose();
        }
        internal static Lease Create(CanvasGeometry geometry)
        {
            var entry = new Entry(geometry, 0, new(default((DrawingPath, DrawingFillRule))));
            var lease = new Lease(entry, Environment.CurrentManagedThreadId); entry.Retire(); return lease;
        }
        internal static Lease Borrow(Win2DPathCache cache, (DrawingPath Path, DrawingFillRule Rule) key)
            => new(cache._entries[key], cache._thread);
    }
    internal Lease Acquire(IDrawingPath path, DrawingFillRule rule, Func<IDrawingPath, DrawingFillRule, CanvasGeometry> build)
    {
        Check();
        if (path is not DrawingPath immutable || path.Commands.Count > 4096)
        { BuildCount++; return Lease.Create(build(path, rule)); }
        var key = (immutable, rule);
        if (_entries.TryGetValue(key, out var entry))
        { _lru.Remove(entry.Node); _lru.AddLast(entry.Node); return Lease.Borrow(this, key); }
        // Count and command budgets, not an unbounded global cache retaining page templates.
        while (_entries.Count >= 256 || _commands + path.Commands.Count > 16384) EvictOldest();
        var native = build(path, rule); BuildCount++;
        var node = _lru.AddLast(key);
        _entries.Add(key, new(native, path.Commands.Count, node)); _commands += path.Commands.Count;
        return Lease.Borrow(this, key);
    }
    private void EvictOldest()
    {
        var key = _lru.First!.Value; var entry = _entries[key];
        _entries.Remove(key); _lru.RemoveFirst(); _commands -= entry.Commands; entry.Retire();
    }
    private void Check()
    { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Geometry cache belongs to its drawing thread."); }
    public void Dispose() { Check(); while (_entries.Count != 0) EvictOldest(); }
}
